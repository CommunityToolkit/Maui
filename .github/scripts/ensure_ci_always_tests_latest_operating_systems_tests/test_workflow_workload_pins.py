from __future__ import annotations

import glob
import os
import re
import unittest
from typing import Dict, List, NamedTuple

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..'))
WORKFLOWS_FOLDER = os.environ.get('WORKFLOWS_FOLDER_UNDER_TEST', os.path.join(REPO_ROOT, '.github', 'workflows'))
EXPECTED_JOBS_THAT_INSTALL_WORKLOADS = {
    'dotnet-build.yml': ['build_sample', 'build_library'],
    'device-tests.yml': ['device_tests_android', 'device_tests_android_app', 'device_tests_android_runtime', 'device_tests_ios',
                         'device_tests_ios_app', 'device_tests_ios_runtime', 'device_tests_maccatalyst', 'device_tests_windows'],
    'benchmarks.yml': ['run_benchmarks'],
    'dotnet-format-daily.yml': ['dotnet-format'],
}
JOB_WITH_ITS_OWN_XCODE_MATRIX = 'device_tests_ios_runtime'
PIN_ACTION = 'uses: ./.github/actions/pin-dotnet-sdk-band'
SET_REFERENCE = re.compile(r'\$\{\{ env\.CommunityToolkit(Library|Sample)_WorkloadSet_Version \}\}', re.ASCII)
INSTALL_LINE = re.compile(r'dotnet workload install\b[^\n]*', re.ASCII)
JOB_HEADER = re.compile(r'^( {2,4})([A-Za-z0-9_-]+):\s*$', re.ASCII)


class Job(NamedTuple):
    job_id: str
    text: str


def all_workflow_paths() -> List[str]:
    return sorted(glob.glob(os.path.join(WORKFLOWS_FOLDER, '*.yml')) + glob.glob(os.path.join(WORKFLOWS_FOLDER, '*.yaml')))


def read_workflow(file_name: str) -> str:
    with open(os.path.join(WORKFLOWS_FOLDER, file_name), encoding='utf-8', newline='') as workflow_file:
        return workflow_file.read().replace('\r\n', '\n')


def split_into_jobs(workflow_text: str) -> List[Job]:
    lines = workflow_text.split('\n')
    jobs_line = lines.index('jobs:')
    header_indent = None
    starts = []
    for index in range(jobs_line + 1, len(lines)):
        match = JOB_HEADER.match(lines[index])
        if match is None:
            continue
        if header_indent is None:
            header_indent = len(match.group(1))
        if len(match.group(1)) == header_indent:
            starts.append((index, match.group(2)))
    return [Job(job_id, '\n'.join(lines[start:(starts[position + 1][0] if position + 1 < len(starts) else len(lines))]))
            for position, (start, job_id) in enumerate(starts)]


def jobs_that_install_workloads(file_name: str) -> Dict[str, str]:
    return {job.job_id: job.text for job in split_into_jobs(read_workflow(file_name)) if INSTALL_LINE.search(job.text)}


class WorkflowWorkloadPinTests(unittest.TestCase):
    """Every CI job that installs workloads installs the exact set that shared.env pins for its build, on that set's SDK band."""

    def test_no_workflow_updates_workloads_or_looks_up_the_newest_set(self) -> None:
        # Arrange
        offenders = []

        # Act
        for path in all_workflow_paths():
            with open(path, encoding='utf-8') as workflow_file:
                text = workflow_file.read()
            offenders += [os.path.basename(path) for phrase in ('dotnet workload update', 'workload search version') if phrase in text]

        # Assert
        self.assertEqual(offenders, [])

    def test_every_workload_install_pins_the_workload_set_of_its_build(self) -> None:
        # Act
        install_lines_of_file: Dict[str, List[str]] = {}
        for path in all_workflow_paths():
            file_name = os.path.basename(path)
            text = read_workflow(file_name)
            if 'dotnet workload install' in text:
                install_lines_of_file[file_name] = INSTALL_LINE.findall(text)

        # Assert
        for file_name, install_lines in install_lines_of_file.items():
            for install_line in install_lines:
                self.assertRegex(install_line, r'--version \$\{\{ env\.CommunityToolkit(Library|Sample)_WorkloadSet_Version \}\}$',
                                 '%s: %s' % (file_name, install_line))

    def test_the_files_that_install_workloads_are_the_known_ones(self) -> None:
        # Act
        file_names = [os.path.basename(path) for path in all_workflow_paths() if 'dotnet workload install' in read_workflow(os.path.basename(path))]

        # Assert
        self.assertEqual(sorted(file_names), sorted(EXPECTED_JOBS_THAT_INSTALL_WORKLOADS),
                         'Pin the workload set of a new workflow that installs workloads, then list it here.')

    def test_the_jobs_that_install_workloads_are_the_known_ones(self) -> None:
        for file_name, expected_job_ids in EXPECTED_JOBS_THAT_INSTALL_WORKLOADS.items():
            # Act
            job_ids = list(jobs_that_install_workloads(file_name))

            # Assert
            self.assertEqual(sorted(job_ids), sorted(expected_job_ids),
                             '%s: pin the workload set of a new job that installs workloads, then list it here.' % file_name)

    def test_every_job_pins_the_sdk_band_before_it_installs_the_sdk_with_the_set_of_its_build(self) -> None:
        for file_name in EXPECTED_JOBS_THAT_INSTALL_WORKLOADS:
            for job_id, text in jobs_that_install_workloads(file_name).items():
                where = '%s %s' % (file_name, job_id)
                # Act
                build = {match.group(1) for match in SET_REFERENCE.finditer('\n'.join(INSTALL_LINE.findall(text)))}
                pin_at = text.find(PIN_ACTION)
                setup_at = text.find('uses: actions/setup-dotnet@')

                # Assert
                self.assertEqual(len(build), 1, where)
                self.assertEqual(text.count(PIN_ACTION), 1, where)
                self.assertEqual(text.count('uses: actions/setup-dotnet@'), 1, where)
                self.assertLess(pin_at, setup_at, where)
                pin_step_start = [match.start() for match in re.finditer(r'\n\s*-\s+name:', text[:pin_at])][-1]
                pin_step = text[pin_step_start:setup_at]
                self.assertIn('id: sdk-band', pin_step, where)
                self.assertIn('workload-set: ${{ env.CommunityToolkit%s_WorkloadSet_Version }}' % next(iter(build)), pin_step, where)
                setup_step = text[setup_at:text.find('dotnet-quality', setup_at)]
                if build == {'Library'}:
                    self.assertIn('sdk-version: ${{ env.TOOLKIT_NET_VERSION }}', pin_step, where)
                    self.assertIn('dotnet-version: ${{ env.TOOLKIT_NET_VERSION }}', setup_step, where)
                else:
                    self.assertNotIn('sdk-version:', pin_step, where)
                    self.assertIn('dotnet-version: ${{ steps.sdk-band.outputs.sdk-band }}', setup_step, where)
                    self.assertIn('dotnet-quality: ${{ steps.sdk-band.outputs.dotnet-quality }}', text[setup_at:], where)

    def test_every_setup_xcode_uses_the_xcode_of_its_build(self) -> None:
        for file_name in EXPECTED_JOBS_THAT_INSTALL_WORKLOADS:
            for job_id, text in jobs_that_install_workloads(file_name).items():
                # Act
                set_reference = SET_REFERENCE.search(text)
                build = set_reference.group(1) if set_reference else None
                xcode_versions = re.findall(r'uses: maxim-lobanov/setup-xcode@[^\n]*\n\s+with:\n\s+xcode-version: ([^\n]+)', text)
                expected = '${{ matrix.xcode }}' if job_id == JOB_WITH_ITS_OWN_XCODE_MATRIX else \
                    '${{ env.CommunityToolkit%s_Xcode_Version }}' % build

                # Assert
                self.assertIsNotNone(set_reference, '%s %s' % (file_name, job_id))
                self.assertEqual(set(xcode_versions) - {expected}, set(), '%s %s' % (file_name, job_id))

    def test_the_daily_format_job_undoes_the_global_json_pin_before_it_creates_the_pull_request(self) -> None:
        # Arrange
        text = read_workflow('dotnet-format-daily.yml')

        # Act
        undo_at = text.find('git checkout -- global.json')

        # Assert
        self.assertGreater(undo_at, text.find('./eng/format.ps1'))
        self.assertLess(undo_at, text.find('peter-evans/create-pull-request@'))


if __name__ == '__main__':
    unittest.main()

from __future__ import annotations

import json
import os
import shutil
import subprocess
import tempfile
import unittest
from typing import Any, Dict, List, Optional

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..'))
ACTION_SCRIPT = os.path.join(REPO_ROOT, '.github', 'actions', 'pin-dotnet-sdk-band', 'pin-dotnet-sdk-band.ps1')
COMMITTED_GLOBAL_JSON = os.path.join(REPO_ROOT, 'global.json')
PWSH = shutil.which('pwsh')
RUNNING_IN_CI = os.environ.get('CI') == 'true'
CULTURES_WITH_LOCALE = [('tr-TR', 'tr_TR.UTF-8'), ('az-Latn-AZ', 'az_AZ.UTF-8'), ('de-DE', 'de_DE.UTF-8')]

RUN_ALL_CASES = r'''
param([string]$ScriptPath, [string]$CasesPath, [string]$Culture, [string]$GlobalJsonTemplate, [string]$WorkFolder)
[System.Globalization.CultureInfo]::CurrentCulture = [System.Globalization.CultureInfo]::GetCultureInfo($Culture)
[System.Globalization.CultureInfo]::CurrentUICulture = [System.Globalization.CultureInfo]::GetCultureInfo($Culture)
$results = @()
$index = 0
foreach ($case in (Get-Content -Raw -LiteralPath $CasesPath | ConvertFrom-Json)) {
    $index++
    $globalJsonPath = Join-Path $WorkFolder "global-$index.json"
    $outputPath = Join-Path $WorkFolder "output-$index.txt"
    Copy-Item -LiteralPath $GlobalJsonTemplate -Destination $globalJsonPath
    $failure = $null
    try { & $ScriptPath -WorkloadSet $case.workloadSet -SdkVersion $case.sdkVersion -GlobalJsonPath $globalJsonPath -OutputPath $outputPath }
    catch { $failure = $_.Exception.Message }
    $results += [pscustomobject]@{
        name = $case.name
        failure = $failure
        globalJson = (Get-Content -Raw -LiteralPath $globalJsonPath)
        output = $(if (Test-Path -LiteralPath $outputPath) { Get-Content -Raw -LiteralPath $outputPath } else { '' })
    }
}
ConvertTo-Json -InputObject @($results) -Depth 5
'''

ARABIC_INDIC_DIGITS_SET = '١١.٠.١٠٠'

CASES = [
    {'name': 'first_patch_of_band', 'workloadSet': '11.0.100', 'sdkVersion': ''},
    {'name': 'later_patch_with_revision', 'workloadSet': '11.0.101.1', 'sdkVersion': ''},
    {'name': 'second_band_with_revision', 'workloadSet': '11.0.200.3', 'sdkVersion': ''},
    {'name': 'preview_set', 'workloadSet': '12.0.100-preview.1.25555.1', 'sdkVersion': ''},
    {'name': 'release_candidate_set', 'workloadSet': '12.0.100-rc.1.25600.1', 'sdkVersion': ''},
    {'name': 'sdk_in_the_band_of_the_set', 'workloadSet': '11.0.101.1', 'sdkVersion': '11.0.100'},
    {'name': 'preview_sdk_in_the_band_of_a_preview_set', 'workloadSet': '12.0.100-preview.1.25555.1', 'sdkVersion': '12.0.100-preview.1.25551.1'},
    {'name': 'sdk_in_another_band', 'workloadSet': '11.0.101.1', 'sdkVersion': '11.0.200'},
    {'name': 'sdk_of_another_minor', 'workloadSet': '11.0.100', 'sdkVersion': '11.1.100'},
    {'name': 'four_digit_patch', 'workloadSet': '11.0.1010', 'sdkVersion': ''},
    {'name': 'no_patch', 'workloadSet': '11.0', 'sdkVersion': ''},
    {'name': 'unknown_suffix', 'workloadSet': '11.0.101-beta.1', 'sdkVersion': ''},
    {'name': 'arabic_indic_digits', 'workloadSet': ARABIC_INDIC_DIGITS_SET, 'sdkVersion': ''},
]


def run_all_cases_in_one_process(culture: str, locale_name: str, work_folder: str) -> Dict[str, Dict[str, Any]]:
    driver_path = os.path.join(work_folder, 'run-all-cases.ps1')
    cases_path = os.path.join(work_folder, 'cases.json')
    with open(driver_path, 'w', encoding='utf-8') as driver_file:
        driver_file.write(RUN_ALL_CASES)
    with open(cases_path, 'w', encoding='utf-8') as cases_file:
        json.dump(CASES, cases_file)
    environment = dict(os.environ, LANG=locale_name, LC_ALL=locale_name)
    completed = subprocess.run(
        [PWSH, '-NoProfile', '-NonInteractive', '-File', driver_path, ACTION_SCRIPT, cases_path, culture, COMMITTED_GLOBAL_JSON, work_folder],
        stdout=subprocess.PIPE, stderr=subprocess.PIPE, encoding='utf-8', env=environment)
    if completed.returncode != 0:
        raise AssertionError('pwsh failed under %s: %s' % (culture, completed.stderr))
    return {result['name']: result for result in json.loads(completed.stdout)}


class PinDotnetSdkBandTests(unittest.TestCase):
    """The action's script runs on the CI runners, so its results must not depend on the culture of the machine."""

    results_by_culture: Dict[str, Dict[str, Dict[str, Any]]] = {}
    work_folder: Optional[str] = None

    @classmethod
    def setUpClass(cls) -> None:
        if PWSH is None:
            if RUNNING_IN_CI:
                raise AssertionError('pwsh is on every CI runner, so a missing pwsh is a broken runner.')
            raise unittest.SkipTest('pwsh is not installed here; the CI runner has it.')
        cls.work_folder = tempfile.mkdtemp(prefix='pin-dotnet-sdk-band-')
        for culture, locale_name in CULTURES_WITH_LOCALE:
            culture_folder = os.path.join(cls.work_folder, culture)
            os.makedirs(culture_folder)
            cls.results_by_culture[culture] = run_all_cases_in_one_process(culture, locale_name, culture_folder)

    @classmethod
    def tearDownClass(cls) -> None:
        if cls.work_folder is not None:
            shutil.rmtree(cls.work_folder, ignore_errors=True)

    def each_culture(self) -> List[tuple]:
        return list(self.results_by_culture.items())

    def test_a_set_pins_the_first_sdk_of_its_band_and_reports_the_band(self) -> None:
        expectations = {
            'first_patch_of_band': ('11.0.100', '11.0.1xx', 'ga'),
            'later_patch_with_revision': ('11.0.100', '11.0.1xx', 'ga'),
            'second_band_with_revision': ('11.0.200', '11.0.2xx', 'ga'),
            'preview_set': ('12.0.100-preview.1', '12.0.1xx', 'preview'),
            'release_candidate_set': ('12.0.100-preview.1', '12.0.1xx', 'preview'),
            'sdk_in_the_band_of_the_set': ('11.0.100', '11.0.1xx', 'ga'),
            'preview_sdk_in_the_band_of_a_preview_set': ('12.0.100-preview.1', '12.0.1xx', 'preview'),
        }
        for culture, results in self.each_culture():
            for case_name, (sdk_version, sdk_band, dotnet_quality) in expectations.items():
                # Arrange
                result = results[case_name]

                # Act
                global_json = json.loads(result['globalJson'])

                # Assert
                where = '%s %s' % (culture, case_name)
                self.assertIsNone(result['failure'], where)
                self.assertEqual(global_json['sdk']['version'], sdk_version, where)
                self.assertEqual(global_json['sdk']['rollForward'], 'latestPatch', where)
                self.assertEqual(result['output'].split(), ['sdk-band=%s' % sdk_band, 'dotnet-quality=%s' % dotnet_quality], where)

    def test_the_other_settings_of_global_json_are_kept(self) -> None:
        # Arrange
        with open(COMMITTED_GLOBAL_JSON, encoding='utf-8') as committed_file:
            committed = json.load(committed_file)

        for culture, results in self.each_culture():
            # Act
            pinned = json.loads(results['later_patch_with_revision']['globalJson'])

            # Assert
            self.assertEqual(pinned['test'], committed['test'], culture)
            self.assertEqual(pinned['sdk']['allowPrerelease'], committed['sdk']['allowPrerelease'], culture)

    def test_a_set_that_is_not_a_workload_set_version_is_refused_and_changes_nothing(self) -> None:
        # Arrange
        with open(COMMITTED_GLOBAL_JSON, encoding='utf-8') as committed_file:
            committed = json.load(committed_file)

        for culture, results in self.each_culture():
            for case_name in ('four_digit_patch', 'no_patch', 'unknown_suffix', 'arabic_indic_digits'):
                # Arrange
                result = results[case_name]

                # Act
                failure = result['failure'] or ''

                # Assert
                where = '%s %s' % (culture, case_name)
                self.assertIn('is not a workload set version', failure, where)
                self.assertEqual(json.loads(result['globalJson']), committed, where)
                self.assertEqual(result['output'], '', where)

    def test_an_sdk_outside_the_band_of_the_set_is_refused_and_changes_nothing(self) -> None:
        # Arrange
        with open(COMMITTED_GLOBAL_JSON, encoding='utf-8') as committed_file:
            committed = json.load(committed_file)

        for culture, results in self.each_culture():
            for case_name in ('sdk_in_another_band', 'sdk_of_another_minor'):
                # Arrange
                result = results[case_name]

                # Act
                failure = result['failure'] or ''

                # Assert
                where = '%s %s' % (culture, case_name)
                self.assertIn('is not in the feature band of workload set', failure, where)
                self.assertEqual(json.loads(result['globalJson']), committed, where)
                self.assertEqual(result['output'], '', where)


if __name__ == '__main__':
    unittest.main()

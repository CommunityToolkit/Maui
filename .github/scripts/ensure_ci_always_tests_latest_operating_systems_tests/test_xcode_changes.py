from __future__ import annotations

import copy
import functools
import json
import tempfile
import unittest
from datetime import datetime, timedelta, timezone
from typing import Any, Dict, List, Optional

from ensure_ci_always_tests_latest_operating_systems import (issue_for_a_person, line_editor, macos_runner_image, older_ios_legs,
                                                              xcode_changes)
from ensure_ci_always_tests_latest_operating_systems.data_types import FamilyPlan, PinnedVersions
from ensure_ci_always_tests_latest_operating_systems.pinned_versions import read_pinned_versions_from_texts
from ensure_ci_always_tests_latest_operating_systems.required_xcode import DOTNET_RELEASES_INDEX, read_required_xcode
from ensure_ci_always_tests_latest_operating_systems.version_numbers import (is_dotted_number, major_minor, numeric_key,
                                                                              parse_workload_set_band)

from .helpers import FakeDownloader, fixture
from .test_macos_runner_image import make_applications_folder
from .test_required_xcode import downloads_for_band_11, pinned_with

NOW = datetime(2026, 11, 21, 12, 0, tzinfo=timezone.utc)
THE_NIGHT_OF_THE_RELEASE_CANDIDATE = datetime(2026, 12, 18, 2, 17, tzinfo=timezone.utc)
LIBRARY_SET_KEY = 'CommunityToolkitLibrary_WorkloadSet_Version'
SAMPLE_SET_KEY = 'CommunityToolkitSample_WorkloadSet_Version'
LIBRARY_XCODE_KEY = 'CommunityToolkitLibrary_Xcode_Version'
SAMPLE_XCODE_KEY = 'CommunityToolkitSample_Xcode_Version'


def repo_text(name: str) -> str:
    return fixture('repo/' + name).decode('utf-8')


def pinned_versions(apple_label: str = 'xcode-27', xcode: str = '27.2', library_set: str = '11.0.100',
                    sample_set: str = '11.0.101.1', library_xcode: Optional[str] = None) -> PinnedVersions:
    device_tests = repo_text('device-tests.yml').replace('runs-on: xcode-27', 'runs-on: ' + apple_label)
    dotnet_build = repo_text('dotnet-build.yml').replace('xcode-27', apple_label)
    shared_env = (repo_text('shared.env').replace('_Xcode_Version=27.2', '_Xcode_Version=' + xcode)
                  .replace(LIBRARY_SET_KEY + '=11.0.100', LIBRARY_SET_KEY + '=' + library_set)
                  .replace(SAMPLE_SET_KEY + '=11.0.101.1', SAMPLE_SET_KEY + '=' + sample_set)
                  .replace(LIBRARY_XCODE_KEY + '=' + xcode, LIBRARY_XCODE_KEY + '=' + (library_xcode or xcode)))
    return read_pinned_versions_from_texts(device_tests, dotnet_build, shared_env)


def listing(name: str) -> Dict[str, Any]:
    return json.loads(fixture('macos-runner-image/' + name + '.json').decode('utf-8'))


def app(folder: str, version: str, license_type: Optional[str] = 'Release', symlinks: Optional[List[str]] = None) -> Dict[str, Any]:
    return {'folder': folder, 'version': version, 'build': '0', 'license_type': license_type, 'symlinks': symlinks or []}


def rollout_state(label: str, message: str = 'Deployed') -> Dict[str, Any]:
    return {'deployed_build': label, 'message': message,
            'deploying_to': message[len('Deploying to '):] if message.startswith('Deploying to ') else None}


def readme_row(name: str, labels: List[str], key: str) -> Dict[str, Any]:
    return {'name': name, 'arch': 'arm64', 'labels': labels, 'badges': [], 'rollout_state_key': key}


def runner_images(with_xcode_28: bool = False, states: Optional[Dict[str, Any]] = None) -> Dict[str, Any]:
    rows = [readme_row('Xcode 27', ['xcode-27'], 'xcode-27-arm64'),
            readme_row('macOS 26 Arm64', ['macos-26'], 'macos-26-arm64'),
            readme_row('macOS 15 Arm64', ['macos-15'], 'macos-15-arm64')]
    rollout_states = {
        'xcode-27-arm64': rollout_state('20261104.0337', 'Deploying to 20261119.0378'),
        'macos-26-arm64': rollout_state('20261117.0516'),
        'macos-15-arm64': rollout_state('20261118.0550'),
    }
    if with_xcode_28:
        rows.insert(0, readme_row('Xcode 28', ['xcode-28'], 'xcode-28-arm64'))
        rollout_states['xcode-28-arm64'] = rollout_state('20270601.0100')
    rollout_states.update(states or {})
    return {'status': 'ok', 'rows': rows, 'rollout_states': rollout_states, 'rollout_states_error': None}


def xcode_28_listing() -> Dict[str, Any]:
    return {'status': 'ok', 'label': 'xcode-28', 'image': {'name': 'xcode-28-arm64', 'version': '20270601.0100.1'},
            'xcode_apps': [app('Xcode_28.app', '28.0', symlinks=['Xcode.app'])],
            'runtimes': [{'platform': 'iOS', 'version': '28.0', 'name': 'iOS 28.0', 'identifier': 'x', 'available': True}],
            'dotnet_sdks': ['11.0.100']}


def listings(**overrides: Any) -> Dict[str, Any]:
    result = {'xcode-27': listing('xcode-27-20261104'), 'macos-26': listing('macos-26'), 'macos-15': listing('macos-15')}
    result.update(overrides)
    return result


@functools.lru_cache(maxsize=None)
def _read_real_workload_sets() -> str:
    downloader = FakeDownloader(dict(downloads_for_band_11(), **{DOTNET_RELEASES_INDEX: fixture('xcode/releases-index.json')}))
    result = read_required_xcode(downloader, pinned_with('11.0.100', '11.0.x'))
    return json.dumps(result['bands']['11.0.100']['sets'])


def real_workload_sets() -> List[Dict[str, Any]]:
    """The five sets of band 11.0.100 that the reader finds in the saved NuGet answers of the night of 2026-12-17."""
    return json.loads(_read_real_workload_sets())


def workload_set(version: str, xcode: str, published: str = '2026-11-01T00:00:00+00:00', maccatalyst_xcode: Optional[str] = None,
                 listed: bool = True) -> Dict[str, Any]:
    ios = {'manifest': 'manifest', 'band': parse_workload_set_band(version), 'xcode': xcode}
    return {'set_version': version, 'set_package_version': version, 'published': published, 'listed': listed, 'status': 'ok',
            'ios': ios, 'maccatalyst': dict(ios, xcode=maccatalyst_xcode or xcode)}


def sort_key_of_set(version: str) -> Any:
    return numeric_key(version) if is_dotted_number(version) else (0,)


def required_xcode(sets: Optional[List[Dict[str, Any]]] = None) -> Dict[str, Any]:
    """What the reader gives the planner: the sets of each band, newest first. Without arguments, the real sets of 12/17."""
    bands: Dict[str, Any] = {}
    for entry in sorted(sets if sets is not None else real_workload_sets(), key=lambda entry: sort_key_of_set(entry['set_version']),
                        reverse=True):
        band = parse_workload_set_band(entry['set_version'])
        bands.setdefault(band, {'status': 'ok', 'band': band, 'sets': []})['sets'].append(entry)
    return {'status': 'ok', 'bands': bands}


def required_xcode_with(*extra_sets: Dict[str, Any]) -> Dict[str, Any]:
    return required_xcode(real_workload_sets() + list(extra_sets))


def required_xcode_with_a_set_for_xcode_28() -> Dict[str, Any]:
    return required_xcode_with(workload_set('11.0.102', '28.0'))


def ready_images(build: str) -> Dict[str, Any]:
    return runner_images(states={'xcode-27-arm64': rollout_state(build)})


def release_candidate_night_listings() -> Dict[str, Any]:
    return listings(**{'xcode-27': listing('xcode-27-20261216')})


def branch_rules() -> Dict[str, Any]:
    rules = json.loads(fixture('github/rules-branches-main.json').decode('utf-8'))
    checks = []
    for rule in rules:
        if rule['type'] == 'required_status_checks':
            checks = [check['context'] for check in rule['parameters']['required_status_checks']]
    return {'status': 'ok', 'base': 'main', 'required_checks': checks, 'require_last_push_approval': True,
            'required_approving_review_count': 1}


def with_ga_xcode(source: Dict[str, Any], version: str) -> Dict[str, Any]:
    changed = copy.deepcopy(source)
    folder = 'Xcode_%s.app' % version
    changed['xcode_apps'].append(app(folder, version, symlinks=['Xcode_%s.0.app' % version]))
    return changed


def plan(pinned: Optional[PinnedVersions] = None, required: Optional[Dict[str, Any]] = None,
         the_listings: Optional[Dict[str, Any]] = None, images: Optional[Dict[str, Any]] = None,
         rules: Optional[Dict[str, Any]] = None, now: datetime = NOW) -> FamilyPlan:
    return xcode_changes.plan_xcode_changes(
        pinned or pinned_versions(), required or required_xcode(), the_listings or listings(),
        images or runner_images(), rules or branch_rules(), now)


def change_pairs(family_plan: FamilyPlan) -> List[Any]:
    return [(change.pin, change.old, change.new) for change in family_plan.safe_changes]


class GaRuleTests(unittest.TestCase):
    def test_only_the_runtime_of_a_beta_xcode_is_left_out_of_the_real_listings(self) -> None:
        def ios_versions(name: str) -> List[str]:
            return [r['version'] for r in listing(name)['runtimes'] if r['platform'] == 'iOS']
        for name in ('macos-15', 'macos-26', 'xcode-27-20261104'):
            self.assertEqual(xcode_changes.list_ga_ios_runtime_versions(listing(name)), ios_versions(name), name)
        self.assertEqual(xcode_changes.list_ga_ios_runtime_versions(listing('xcode-27-20261119')), ['27.0', '27.1', '27.2'])

    def test_ga_versions_of_the_real_apps_folder(self) -> None:
        with tempfile.TemporaryDirectory() as applications:
            make_applications_folder(applications)
            apps = macos_runner_image.list_xcode_apps(applications)
        self.assertEqual(xcode_changes.ga_xcode_versions({'xcode_apps': apps}), {'27.0', '27.1', '27.2'})

    def test_a_ga_named_folder_without_a_license_file_is_not_ga(self) -> None:
        listing_without_license = {'xcode_apps': [app('Xcode_27.3.app', '27.3', license_type=None)]}
        self.assertEqual(xcode_changes.ga_xcode_versions(listing_without_license), set())

    def test_a_beta_license_type_is_not_ga_in_any_case(self) -> None:
        for license_type in ('Beta', 'beta', 'Developer Beta'):
            with self.subTest(license_type=license_type):
                self.assertEqual(xcode_changes.ga_xcode_versions(
                    {'xcode_apps': [app('Xcode_27.3.app', '27.3', license_type=license_type)]}), set())

    def test_beta_and_release_candidate_folder_names_are_not_ga_even_with_a_release_license(self) -> None:
        apps = [app('Xcode_27.3_beta.app', '27.3', 'Release'), app('Xcode_27.2_Release_Candidate.app', '27.2', 'GM'),
                app('Xcode_27.2_beta_2.app', '27.2', 'Release'), app('Xcode.app', '27.1', 'Release')]
        self.assertEqual(xcode_changes.ga_xcode_versions({'xcode_apps': apps}), set())

    def test_the_version_comes_from_the_plist_not_the_folder_name(self) -> None:
        self.assertEqual(xcode_changes.ga_xcode_versions({'xcode_apps': [
            app('Xcode_26.4.1.app', '26.4.1'), app('Xcode_27.app', '27.0')]}), {'26.4', '27.0'})

    def test_the_real_readme_fixtures(self) -> None:
        self.assertEqual(xcode_changes.ga_xcode_versions(listing('xcode-27-20261104')), {'27.0', '27.1', '27.2'})
        self.assertEqual(xcode_changes.ga_xcode_versions(listing('xcode-27-20261119')), {'27.0', '27.1', '27.2'})
        self.assertIn('26.6', xcode_changes.ga_xcode_versions(listing('macos-26')))
        self.assertIn('16.4', xcode_changes.ga_xcode_versions(listing('macos-15')))


class RolloutReadyTests(unittest.TestCase):
    def test_the_deployed_build_is_ready_while_a_newer_build_is_deploying(self) -> None:
        ready, reason = xcode_changes.rollout_ready(listing('xcode-27-20261104'), runner_images()['rollout_states'])
        self.assertTrue(ready, reason)

    def test_a_listing_on_the_build_that_is_still_deploying_is_not_ready(self) -> None:
        ready, reason = xcode_changes.rollout_ready(listing('xcode-27-20261119'), runner_images()['rollout_states'])
        self.assertFalse(ready)
        self.assertIn('20261119.0378', reason)

    def test_a_listing_on_an_older_build_is_not_ready(self) -> None:
        states = {'xcode-27-arm64': rollout_state('20261119.0378')}
        self.assertFalse(xcode_changes.rollout_ready(listing('xcode-27-20261104'), states)[0])

    def test_the_listing_on_the_new_build_is_ready_once_it_is_deployed(self) -> None:
        states = {'xcode-27-arm64': rollout_state('20261119.0378')}
        self.assertTrue(xcode_changes.rollout_ready(listing('xcode-27-20261119'), states)[0])

    def test_a_missing_state_is_not_ready(self) -> None:
        ready, reason = xcode_changes.rollout_ready(listing('xcode-27-20261104'), {'xcode-27-arm64': None})
        self.assertFalse(ready)
        self.assertIn('unknown', reason)

    def test_the_state_may_be_given_as_json(self) -> None:
        states = {'macos-26-arm64': {'deployed_build': '20261117.0516', 'message': 'Deployed', 'deploying_to': None}}
        self.assertTrue(xcode_changes.rollout_ready(listing('macos-26'), states)[0])


RC_NIGHT_BUILD = '20261216.0451'
SAMPLE_SET_LINE = 27
LIBRARY_SET_LINE = 22


def sample_pair_change(old: str, new: str) -> Any:
    return ('env:' + SAMPLE_SET_KEY, old, new)


def library_pair_change(old: str, new: str) -> Any:
    return ('env:' + LIBRARY_SET_KEY, old, new)


class TodayTests(unittest.TestCase):
    def test_today_needs_no_change_and_reports_nothing(self) -> None:
        # Act
        result = plan()

        # Assert
        self.assertEqual(result.safe_changes, [])
        self.assertEqual(result.changes_for_a_person, [])
        self.assertEqual(result.things_to_check, [])
        self.assertEqual(result.source_problems, [])
        self.assertEqual(result.deferred, [])

    def test_today_needs_nothing_even_when_the_rollout_state_is_unknown(self) -> None:
        # Act
        result = plan(images=runner_images(states={'xcode-27-arm64': None}))

        # Assert
        self.assertEqual(result.things_to_check, [])
        self.assertEqual(result.deferred, [])


class TheNightOfTheReleaseCandidateTests(unittest.TestCase):
    """CommunityToolkit/Maui#3569: the newest workload set needed Xcode 27.3, which xcode-27 had only as a release candidate."""

    def plan_the_night(self, the_listings: Optional[Dict[str, Any]] = None, **extra: Any) -> FamilyPlan:
        return plan(required=extra.pop('required', None), the_listings=the_listings or release_candidate_night_listings(),
                    images=ready_images(RC_NIGHT_BUILD), now=THE_NIGHT_OF_THE_RELEASE_CANDIDATE, **extra)

    def test_nothing_changes_and_no_item_is_raised_while_the_xcode_is_only_a_release_candidate(self) -> None:
        # Act
        result = self.plan_the_night()

        # Assert
        self.assertEqual(result.safe_changes, [])
        self.assertEqual(result.changes_for_a_person, [])
        self.assertEqual(result.things_to_check, [])
        self.assertEqual(result.source_problems, [])
        self.assertEqual(result.deferred, [])

    def test_the_run_summary_names_the_newer_set_and_the_release_candidate_folder(self) -> None:
        # Act
        result = self.plan_the_night()

        # Assert
        self.assertEqual(result.notes, [
            "The sample stays on workload set `11.0.101.1` with Xcode 27.2. The newer set `11.0.101.2` needs Xcode 27.3, which "
            "`xcode-27` doesn't have as a GA release. Seen only as a beta or release candidate: "
            "`Xcode_27.3_Release_Candidate.app` on `xcode-27`. The sample moves to it when a GA Xcode 27.3 is on the image."])

    def test_the_sample_moves_to_the_new_set_with_its_xcode_once_a_ga_folder_is_on_the_image(self) -> None:
        # Arrange
        with_a_ga_folder = with_ga_xcode(listing('xcode-27-20261216'), '27.3')

        # Act
        result = self.plan_the_night(listings(**{'xcode-27': with_a_ga_folder}))

        # Assert
        self.assertEqual(change_pairs(result), [
            sample_pair_change('11.0.101.1 with Xcode 27.2', '11.0.101.2 with Xcode 27.3')])
        change = result.safe_changes[0]
        self.assertEqual((change.family, change.kind, change.file, change.line, change.inserted_lines),
                         ('xcode', 'set-workload-set-and-xcode', '.github/workflows/shared.env', SAMPLE_SET_LINE, []))
        self.assertEqual(change.description, 'Use workload set 11.0.101.2 with Xcode 27.3 for the sample build')
        self.assertEqual(change.source, 'workload-sets:11.0.101.2+macos-runner-image:xcode-27@20261216.0451.1')
        self.assertEqual((result.things_to_check, result.deferred), ([], []))

    def test_the_library_keeps_its_set_while_the_xcode_of_that_set_is_ga(self) -> None:
        # Arrange
        with_a_ga_folder = with_ga_xcode(listing('xcode-27-20261216'), '27.3')

        # Act
        result = self.plan_the_night(listings(**{'xcode-27': with_a_ga_folder}))

        # Assert
        self.assertNotIn('env:' + LIBRARY_SET_KEY, [change.pin for change in result.safe_changes])

    def test_the_image_preinstalling_a_newer_sdk_band_leaves_the_library_on_its_band(self) -> None:
        # Arrange
        with_a_newer_sdk_band = listing('xcode-27-20261216')
        with_a_newer_sdk_band['dotnet_sdks'].append('11.0.203')
        required = required_xcode_with(workload_set('11.0.200', '27.3'))

        # Act
        result = self.plan_the_night(listings(**{'xcode-27': with_a_newer_sdk_band}), required=required)

        # Assert
        self.assertEqual(result.safe_changes, [])
        self.assertFalse([note for note in result.notes if '11.0.200' in note and 'band' in note], result.notes)


class SetChangeTests(unittest.TestCase):
    def test_a_set_that_keeps_its_xcode_moves_while_the_image_rolls_out(self) -> None:
        # Arrange
        rolling_out = listing('xcode-27-20261119')

        # Act
        result = plan(pinned=pinned_versions(sample_set='11.0.101'), the_listings=listings(**{'xcode-27': rolling_out}))

        # Assert
        self.assertEqual(change_pairs(result), [sample_pair_change('11.0.101 with Xcode 27.2', '11.0.101.1 with Xcode 27.2')])
        self.assertEqual(result.deferred, [])

    def test_a_set_that_keeps_its_xcode_still_goes_through_when_nothing_else_waits(self) -> None:
        # Act
        result = plan(pinned=pinned_versions(sample_set='11.0.101'))

        # Assert
        self.assertEqual(change_pairs(result), [sample_pair_change('11.0.101 with Xcode 27.2', '11.0.101.1 with Xcode 27.2')])
        self.assertEqual(result.deferred, [])

    def test_a_set_that_keeps_its_xcode_is_planned_beside_the_deferred_xcode_move_of_the_other_build(self) -> None:
        # Arrange
        library_with_an_xcode_that_its_set_does_not_need = pinned_versions(sample_set='11.0.101', library_xcode='27.1')
        rolling_out = listing('xcode-27-20261119')

        # Act
        result = plan(pinned=library_with_an_xcode_that_its_set_does_not_need,
                      the_listings=listings(**{'xcode-27': rolling_out}))

        # Assert
        self.assertEqual(change_pairs(result), [sample_pair_change('11.0.101 with Xcode 27.2', '11.0.101.1 with Xcode 27.2')])
        self.assertEqual(len(result.deferred), 1)
        self.assertIn('rollout of `xcode-27-arm64` in progress', result.deferred[0])

    def test_an_xcode_move_waits_while_the_image_rolls_out(self) -> None:
        # Arrange
        rolling_out_with_a_ga_xcode = with_ga_xcode(listing('xcode-27-20261119'), '27.3')

        # Act
        result = plan(the_listings=listings(**{'xcode-27': rolling_out_with_a_ga_xcode}))

        # Assert
        self.assertEqual(result.safe_changes, [])
        self.assertEqual(len(result.deferred), 1)
        self.assertIn('rollout of `xcode-27-arm64` in progress', result.deferred[0])
        self.assertEqual(result.things_to_check, [])

    def test_an_xcode_move_goes_through_when_the_listing_is_on_the_deployed_build(self) -> None:
        # Arrange
        with_a_ga_xcode = with_ga_xcode(listing('xcode-27-20261104'), '27.3')

        # Act
        result = plan(the_listings=listings(**{'xcode-27': with_a_ga_xcode}))

        # Assert
        self.assertEqual(change_pairs(result), [sample_pair_change('11.0.101.1 with Xcode 27.2', '11.0.101.2 with Xcode 27.3')])
        self.assertEqual(result.deferred, [])

    def test_an_unknown_rollout_state_defers_and_says_so(self) -> None:
        # Arrange
        with_a_ga_xcode = with_ga_xcode(listing('xcode-27-20261104'), '27.3')

        # Act
        result = plan(the_listings=listings(**{'xcode-27': with_a_ga_xcode}),
                      images=runner_images(states={'xcode-27-arm64': None}))

        # Assert
        self.assertEqual(result.safe_changes, [])
        self.assertEqual([thing.key for thing in result.things_to_check], ['rollout-state-unknown:xcode-27-arm64'])
        self.assertTrue(result.deferred)

    def test_a_duplicated_apple_label_defers_the_xcode_change_with_a_note(self) -> None:
        # Arrange
        with_a_ga_xcode = with_ga_xcode(listing('xcode-27-20261104'), '27.3')
        images = dict(runner_images(), duplicate_labels=['xcode-27'])

        # Act
        result = plan(the_listings=listings(**{'xcode-27': with_a_ga_xcode}), images=images)

        # Assert
        self.assertEqual(result.safe_changes, [])
        self.assertEqual(len(result.deferred), 1)
        self.assertIn('lists `xcode-27` twice', result.deferred[0])
        self.assertTrue(any('lists `xcode-27` twice' in note for note in result.notes), result.notes)

    def test_a_duplicated_apple_label_whose_first_row_is_another_image_names_no_unknown_rollout_state(self) -> None:
        # Arrange
        with_a_ga_xcode = with_ga_xcode(listing('xcode-27-20261104'), '27.3')
        rows_without_the_xcode_image = [row for row in runner_images()['rows'] if 'xcode-27' not in row['labels']]
        images = dict(runner_images(states={'xcode-27-arm64': None}), rows=rows_without_the_xcode_image,
                      duplicate_labels=['xcode-27'])

        # Act
        result = plan(the_listings=listings(**{'xcode-27': with_a_ga_xcode}), images=images)

        # Assert
        self.assertEqual([thing.key for thing in result.things_to_check], [])
        self.assertEqual(len(result.deferred), 1)
        self.assertIn('lists `xcode-27` twice', result.deferred[0])

    def test_a_duplicated_label_that_is_not_involved_defers_nothing(self) -> None:
        # Arrange
        with_a_ga_xcode = with_ga_xcode(listing('xcode-27-20261104'), '27.3')
        images = dict(runner_images(), duplicate_labels=['macos-15'])

        # Act
        result = plan(the_listings=listings(**{'xcode-27': with_a_ga_xcode}), images=images)

        # Assert
        self.assertEqual(len(result.safe_changes), 1)
        self.assertEqual(result.deferred, [])

    def test_an_xcode_that_is_only_a_beta_never_draws_a_set_to_it(self) -> None:
        # Arrange
        states = {'xcode-27-arm64': rollout_state('20261119.0378')}

        # Act
        result = plan(the_listings=listings(**{'xcode-27': listing('xcode-27-20261119')}), images=runner_images(states=states))

        # Assert
        self.assertEqual(result.safe_changes, [])
        self.assertEqual(result.things_to_check, [])
        self.assertIn('`Xcode_27.3_beta.app` on `xcode-27`', result.notes[0])

    def test_a_set_whose_ios_and_mac_catalyst_xcodes_differ_is_skipped_with_a_note(self) -> None:
        # Arrange
        required = required_xcode_with(workload_set('11.0.101.3', '27.3', maccatalyst_xcode='27.2'))

        # Act
        result = plan(required=required)

        # Assert
        self.assertEqual(result.safe_changes, [])
        self.assertEqual(result.things_to_check, [])
        self.assertTrue(any('`11.0.101.3` needs Xcode 27.3 for iOS but 27.2 for Mac Catalyst' in note for note in result.notes),
                        result.notes)

    def test_a_set_the_reader_could_not_read_is_skipped_with_a_note(self) -> None:
        # Arrange
        unreadable = dict(workload_set('11.0.101.3', '27.3'), status='error', ios=None, maccatalyst=None, published='not a date')

        # Act
        result = plan(required=required_xcode_with(unreadable))

        # Assert
        self.assertEqual(result.safe_changes, [])
        self.assertTrue(any('`11.0.101.3` could not be read' in note for note in result.notes), result.notes)

    def test_a_hand_edited_library_xcode_is_repaired_to_the_xcode_of_its_set(self) -> None:
        # Arrange
        library_with_another_xcode = pinned_versions(library_xcode='27.1')

        # Act
        result = plan(pinned=library_with_another_xcode)

        # Assert
        self.assertEqual(change_pairs(result), [library_pair_change('11.0.100 with Xcode 27.1', '11.0.100 with Xcode 27.2')])
        self.assertEqual(result.safe_changes[0].line, LIBRARY_SET_LINE)

    def test_the_sample_follows_the_newest_set_into_a_newer_sdk_band_and_the_library_stays(self) -> None:
        # Arrange
        required = required_xcode_with(workload_set('11.0.200', '27.2'))

        # Act
        result = plan(required=required)

        # Assert
        self.assertEqual(change_pairs(result), [sample_pair_change('11.0.101.1 with Xcode 27.2', '11.0.200 with Xcode 27.2')])

    def test_a_build_whose_pin_is_a_preview_set_is_left_alone_with_a_note(self) -> None:
        # Arrange
        preview_pin = '11.0.100-rc.2.26513.4'
        the_pinned = pinned_versions(sample_set=preview_pin)
        required = required_xcode_with(dict(workload_set(preview_pin, '27.3'), status='error', ios=None, maccatalyst=None))

        # Act
        result = plan(pinned=the_pinned, required=required)

        # Assert
        self.assertEqual((result.safe_changes, result.things_to_check, result.deferred), ([], [], []))
        self.assertEqual(result.notes, [
            'The sample workload set `11.0.100-rc.2.26513.4` is not a GA workload set version, so the bot leaves it to a person.'])

    def test_a_pin_that_is_not_among_the_sets_the_bot_read_is_left_alone_with_a_note(self) -> None:
        # Act
        result = plan(pinned=pinned_versions(sample_set='11.0.150'))

        # Assert
        self.assertEqual((result.safe_changes, result.things_to_check), ([], []))
        self.assertEqual(result.notes, [
            'The sample workload set `11.0.150` is not among the workload sets the bot read, so the bot leaves it alone.'])

    def test_an_unreadable_pinned_set_is_left_alone_with_a_note(self) -> None:
        # Arrange
        sets = [entry for entry in real_workload_sets() if entry['set_version'] != '11.0.101.1']
        sets.append(dict(workload_set('11.0.101.1', '27.2'), status='error', ios=None, maccatalyst=None))

        # Act
        result = plan(required=required_xcode(sets))

        # Assert
        self.assertEqual((result.safe_changes, result.things_to_check), ([], []))
        self.assertEqual(result.notes, ['The sample workload set `11.0.101.1` could not be read, so the bot leaves it alone.'])


class MissingXcodeTests(unittest.TestCase):
    def without_xcode_27_2(self, with_27_3_as_a_ga_folder: bool = False) -> Dict[str, Any]:
        the_listing = listing('xcode-27-20261216')
        the_listing['xcode_apps'] = [a for a in the_listing['xcode_apps'] if a['version'] != '27.2']
        return with_ga_xcode(the_listing, '27.3') if with_27_3_as_a_ga_folder else the_listing

    def plan_without_xcode_27_2(self, required: Optional[Dict[str, Any]] = None, with_27_3_as_a_ga_folder: bool = False) -> FamilyPlan:
        return plan(required=required, the_listings=listings(**{'xcode-27': self.without_xcode_27_2(with_27_3_as_a_ga_folder)}),
                    images=ready_images(RC_NIGHT_BUILD), now=THE_NIGHT_OF_THE_RELEASE_CANDIDATE)

    def test_the_library_rises_to_the_lowest_usable_set_and_the_sample_to_the_newest(self) -> None:
        # Arrange
        required = required_xcode_with(workload_set('11.0.101.3', '27.3'))

        # Act
        result = self.plan_without_xcode_27_2(required, with_27_3_as_a_ga_folder=True)

        # Assert
        self.assertEqual(change_pairs(result), [
            library_pair_change('11.0.100 with Xcode 27.2', '11.0.101.2 with Xcode 27.3'),
            sample_pair_change('11.0.101.1 with Xcode 27.2', '11.0.101.3 with Xcode 27.3')])
        self.assertEqual((result.things_to_check, result.deferred), ([], []))

    def test_no_usable_set_is_one_item_for_both_builds_with_the_gone_xcode_in_its_key(self) -> None:
        # Act
        result = self.plan_without_xcode_27_2()

        # Assert
        self.assertEqual(result.safe_changes, [])
        self.assertEqual([thing.key for thing in result.things_to_check], ['xcode-missing-on-image:xcode-27:27.2'])
        self.assertEqual(
            "CI can't build for iOS on `xcode-27`: Xcode 27.2, which the library and the sample pin, is gone from the image, and "
            'no workload set they could use needs an Xcode the image has as a GA release (library: band 11.0.100 from `11.0.100` up; '
            'sample: from `11.0.101.1` up). `macos-15` has GA 16.0, 16.1, 16.2, 16.3, 16.4, 26.0, 26.1, 26.2, 26.3; '
            '`macos-26` has GA 26.0, 26.1, 26.2, 26.3, 26.4, 26.5, 26.6; `xcode-27` has GA 27.0, 27.1. Seen only as a beta or release '
            'candidate: `Xcode_27.3_Release_Candidate.app` on `xcode-27`. The bot moves the pins as soon as one fits. '
            'Until then the Apple jobs fail at Set Xcode Version.', result.things_to_check[0].text)

    def test_a_build_that_still_has_its_xcode_is_not_in_the_item(self) -> None:
        # Arrange
        library_on_an_xcode_that_the_image_has = pinned_versions(library_xcode='27.1', library_set='11.0.100')

        # Act
        result = plan(pinned=library_on_an_xcode_that_the_image_has,
                      required=required_xcode([workload_set('11.0.100', '27.1'), workload_set('11.0.101.1', '27.2')]),
                      the_listings=listings(**{'xcode-27': self.without_xcode_27_2()}), images=ready_images(RC_NIGHT_BUILD))

        # Assert
        self.assertEqual([thing.key for thing in result.things_to_check], ['xcode-missing-on-image:xcode-27:27.2'])
        self.assertNotIn('the library and', result.things_to_check[0].text)
        self.assertIn('Xcode 27.2, which the sample pins,', result.things_to_check[0].text)


class NewestSetWithAnOlderXcodeTests(unittest.TestCase):
    def run_with_publication(self, hours_ago: int) -> FamilyPlan:
        published = (NOW - timedelta(hours=hours_ago)).strftime('%Y-%m-%dT%H:%M:%S.0000000Z')
        sets = [workload_set('11.0.101.2', '27.1', published=published), workload_set('11.0.101.1', '27.2'),
                workload_set('11.0.100', '27.2')]
        return plan(required=required_xcode(sets))

    def test_a_set_published_three_hours_ago_is_skipped_with_a_note(self) -> None:
        # Act
        result = self.run_with_publication(3)

        # Assert
        self.assertEqual((result.safe_changes, result.deferred, result.things_to_check), ([], [], []))
        self.assertTrue(any('published less than 24 hours ago' in note for note in result.notes), result.notes)

    def test_a_set_published_thirty_hours_ago_is_followed(self) -> None:
        # Act
        result = self.run_with_publication(30)

        # Assert
        self.assertEqual(change_pairs(result), [sample_pair_change('11.0.101.1 with Xcode 27.2', '11.0.101.2 with Xcode 27.1')])
        self.assertEqual(result.deferred, [])


class LabelSwitchTests(unittest.TestCase):
    def switch_listings(self) -> Dict[str, Any]:
        old_image = listing('xcode-27-20261104')
        old_image['runtimes'].append({'platform': 'iOS', 'version': '27.3', 'name': 'iOS 27.3', 'identifier': 'x',
                                      'available': True})
        return listings(**{'xcode-27': old_image, 'xcode-28': xcode_28_listing()})

    def test_the_major_switch_is_one_change_for_a_person(self) -> None:
        result = plan(required=required_xcode_with_a_set_for_xcode_28(), the_listings=self.switch_listings(),
                      images=runner_images(with_xcode_28=True))
        self.assertEqual(result.safe_changes, [])
        self.assertEqual(result.things_to_check, [])
        self.assertEqual(len(result.changes_for_a_person), 1)
        change = result.changes_for_a_person[0]
        self.assertEqual(change.key, 'xcode-label:xcode-27:xcode-28')
        self.assertEqual(change.title, 'Move the Apple jobs from `xcode-27` to `xcode-28`')
        self.assertEqual(change.patch_file, 'patches/xcode-label_xcode-27_xcode-28.patch')
        kinds = sorted(c.kind for c in change.changes)
        self.assertEqual(kinds, ['insert-ios-leg'] + ['replace-runner-label'] * 5 + ['set-workload-set-and-xcode'] * 2)

    def test_the_move_to_a_new_label_is_never_dismissed_by_a_close_and_does_not_turn_the_run_red(self) -> None:
        # Act
        result = plan(required=required_xcode_with_a_set_for_xcode_28(), the_listings=self.switch_listings(),
                      images=runner_images(with_xcode_28=True))

        # Assert
        key = result.changes_for_a_person[0].key
        self.assertTrue(key.startswith(issue_for_a_person.KEY_PREFIXES_A_CLOSE_NEVER_DISMISSES), key)
        self.assertFalse(key.startswith(issue_for_a_person.KEY_PREFIXES_THAT_TURN_THE_RUN_RED), key)

    def test_a_duplicated_target_label_defers_the_switch(self) -> None:
        images = dict(runner_images(with_xcode_28=True), duplicate_labels=['xcode-28'])
        result = plan(required=required_xcode_with_a_set_for_xcode_28(), the_listings=self.switch_listings(), images=images)
        self.assertEqual((result.safe_changes, result.changes_for_a_person), ([], []))
        self.assertTrue(any('lists `xcode-28` twice' in reason for reason in result.deferred), result.deferred)

    def test_the_patch_edits_hold_the_values_the_new_label_needs(self) -> None:
        result = plan(required=required_xcode_with_a_set_for_xcode_28(), the_listings=self.switch_listings(),
                      images=runner_images(with_xcode_28=True))
        changes = result.changes_for_a_person[0].changes
        env_changes = [(c.pin, c.old, c.new, c.line) for c in changes if c.kind == 'set-workload-set-and-xcode']
        self.assertEqual(env_changes, [
            ('env:' + LIBRARY_SET_KEY, '11.0.100 with Xcode 27.2', '11.0.102 with Xcode 28.0', LIBRARY_SET_LINE),
            ('env:' + SAMPLE_SET_KEY, '11.0.101.1 with Xcode 27.2', '11.0.102 with Xcode 28.0', SAMPLE_SET_LINE)])
        label_changes = [(c.file.split('/')[-1], c.line, c.old, c.new) for c in changes if c.kind == 'replace-runner-label']
        self.assertEqual(sorted(label_changes), sorted([
            ('device-tests.yml', 551, 'xcode-27', 'xcode-28'), ('device-tests.yml', 673, 'xcode-27', 'xcode-28'),
            ('device-tests.yml', 905, 'xcode-27', 'xcode-28'), ('dotnet-build.yml', 57, 'xcode-27', 'xcode-28'),
            ('dotnet-build.yml', 101, 'xcode-27', 'xcode-28')]))
        self.assertEqual(sorted(c.pin for c in changes if c.kind == 'replace-runner-label'), sorted([
            'apple-label:.github/workflows/device-tests.yml:device_tests_ios',
            'apple-label:.github/workflows/device-tests.yml:device_tests_ios_app',
            'apple-label:.github/workflows/device-tests.yml:device_tests_maccatalyst',
            'apple-label:.github/workflows/dotnet-build.yml:build_sample',
            'apple-label:.github/workflows/dotnet-build.yml:build_library']))

    def test_the_old_ios_major_keeps_a_leg_on_the_old_label(self) -> None:
        result = plan(required=required_xcode_with_a_set_for_xcode_28(), the_listings=self.switch_listings(),
                      images=runner_images(with_xcode_28=True))
        leg = [c for c in result.changes_for_a_person[0].changes if c.kind == 'insert-ios-leg'][0]
        self.assertEqual((leg.file, leg.line, leg.new, leg.pin), ('.github/workflows/device-tests.yml', 776, '27.3', 'ios-leg:27'))
        self.assertEqual(leg.inserted_lines, [
            "                    -   ios-version: '27.3'",
            '                        runner: xcode-27',
            "                        xcode: '27.2'"])

    def make_listings_with_old_image(self, versions: List[str], xcode_apps: List[Dict[str, Any]],
                                     runtime_names: Optional[Dict[str, str]] = None) -> Dict[str, Any]:
        old_image = listing('xcode-27-20261104')
        old_image['xcode_apps'] = xcode_apps
        old_image['runtimes'] = [{'platform': 'iOS', 'version': version, 'name': (runtime_names or {}).get(version, 'iOS ' + version),
                                  'identifier': 'com.apple.CoreSimulator.SimRuntime.iOS-' + major_minor(version).replace('.', '-'), 'available': True}
                                 for version in versions]
        return listings(**{'xcode-27': old_image, 'xcode-28': xcode_28_listing()})

    def plan_old_ios_leg(self, the_listings: Dict[str, Any]) -> Optional[Any]:
        build = '.'.join(the_listings['xcode-27']['image']['version'].split('.')[:2])
        images = runner_images(with_xcode_28=True, states={'xcode-27-arm64': rollout_state(build)})
        result = plan(required=required_xcode_with_a_set_for_xcode_28(), the_listings=the_listings, images=images)
        legs = [c for c in result.changes_for_a_person[0].changes if c.kind == 'insert-ios-leg']
        self.assertLessEqual(len(legs), 1)
        self.last_notes = result.notes
        self.last_why = result.changes_for_a_person[0].why
        return legs[0] if legs else None

    def test_the_leg_keeps_the_three_part_version_of_the_newest_runtime(self) -> None:
        apps = [app('Xcode_27.4.1.app', '27.4.1'), app('Xcode_27.2.app', '27.2'), app('Xcode_27.app', '27.0')]
        leg = self.plan_old_ios_leg(self.make_listings_with_old_image(['27.0', '27.2', '27.4.1'], apps, {'27.4.1': 'iOS 27.4'}))
        self.assertEqual((leg.new, leg.pin), ('27.4.1', 'ios-leg:27'))
        self.assertEqual(leg.inserted_lines[0], "                    -   ios-version: '27.4.1'")
        self.assertEqual(leg.inserted_lines[2], "                        xcode: '27.4'")

    def test_a_leg_for_a_major_the_target_label_runs_itself_is_not_added(self) -> None:
        old_image = self.make_listings_with_old_image(['27.0', '27.2'], [app('Xcode_27.2.app', '27.2')])['xcode-27']
        no_leg_of_its_major = pinned_versions(apple_label='xcode-27')
        no_leg_of_its_major.ios_legs = []
        notes: List[str] = []
        self.assertIsNone(xcode_changes._plan_old_ios_major_leg(no_leg_of_its_major, 'xcode-27', old_image, '27.2', 27, notes))
        self.assertIsNotNone(xcode_changes._plan_old_ios_major_leg(no_leg_of_its_major, 'xcode-27', old_image, '27.2', 28, notes))

    def test_a_runtime_of_a_beta_xcode_is_not_chosen(self) -> None:
        leg = self.plan_old_ios_leg(self.make_switch_listings_of_real_beta_image())
        self.assertEqual(leg.new, '27.2')

    def make_switch_listings_of_real_beta_image(self) -> Dict[str, Any]:
        return listings(**{'xcode-27': listing('xcode-27-20261119'), 'xcode-28': xcode_28_listing()})

    def test_a_next_major_beta_runtime_leaves_the_old_major_at_27(self) -> None:
        apps = [app('Xcode_27.2.app', '27.2'), app('Xcode_28_beta.app', '28.0', license_type='Beta')]
        leg = self.plan_old_ios_leg(self.make_listings_with_old_image(['27.2', '28.0'], apps))
        self.assertEqual((leg.new, leg.pin), ('27.2', 'ios-leg:27'))

    def test_a_stray_next_major_runtime_without_an_xcode_app_is_not_chosen(self) -> None:
        old_image = self.make_listings_with_old_image(['27.2', '28.0'], [app('Xcode_27.2.app', '27.2')])
        self.assertEqual(xcode_changes.list_ga_ios_runtime_versions(old_image['xcode-27']), ['27.2'])
        leg = self.plan_old_ios_leg(old_image)
        self.assertEqual((leg.new, leg.pin), ('27.2', 'ios-leg:27'))

    def test_a_runtime_above_the_major_of_every_ga_xcode_is_a_betas_even_when_a_beta_xcode_has_that_major(self) -> None:
        apps = [app('Xcode_27.2.app', '27.2'), app('Xcode_28_beta.app', '28.0', license_type='Beta')]
        old_image = self.make_listings_with_old_image(['27.2', '28.1'], apps)
        self.assertEqual(xcode_changes.list_ga_ios_runtime_versions(old_image['xcode-27']), ['27.2'])

    def test_a_release_candidate_runtime_of_a_point_release_is_not_chosen_next_to_the_ga_xcode_of_its_minor(self) -> None:
        apps = [app('Xcode_27.4.app', '27.4'), app('Xcode_27.4.1_Release_Candidate.app', '27.4.1', license_type='GM')]
        self.assertEqual(self.plan_old_ios_leg(self.make_listings_with_old_image(['27.4', '27.4.1'], apps)).new, '27.4')

    def test_a_ga_point_release_xcode_keeps_its_three_part_runtime(self) -> None:
        apps = [app('Xcode_26.4.1.app', '26.4.1'), app('Xcode_26.4.app', '26.4')]
        old_image = self.make_listings_with_old_image(['26.4', '26.4.1'], apps)
        self.assertEqual(xcode_changes.list_ga_ios_runtime_versions(old_image['xcode-27']), ['26.4', '26.4.1'])

    def test_the_label_switch_adds_no_leg_for_a_major_the_new_label_runs_itself(self) -> None:
        fork_listings = listings()
        fork_listings['macos-26']['xcode_apps'].append(app('Xcode_27.app', '27.0'))
        fork_listings['macos-26']['runtimes'].append({'platform': 'iOS', 'version': '27.0', 'name': 'iOS 27.0',
                                                      'identifier': 'com.apple.CoreSimulator.SimRuntime.iOS-27-0', 'available': True})
        result = plan(pinned=pinned_versions(apple_label='macos-26'), the_listings=fork_listings, images=runner_images())
        kinds = sorted(change.kind for change in result.changes_for_a_person[0].changes)
        self.assertEqual(kinds, ['replace-runner-label'] * 5)

    def test_a_beta_license_on_a_ga_named_folder_leaves_its_runtime_out(self) -> None:
        apps = [app('Xcode_27.4.app', '27.4'), app('Xcode_27.5.app', '27.5', license_type='Beta')]
        self.assertEqual(self.plan_old_ios_leg(self.make_listings_with_old_image(['27.4', '27.5'], apps)).new, '27.4')

    def test_a_ga_point_release_runtime_stays_next_to_its_own_release_candidate(self) -> None:
        apps = [app('Xcode_27.4.1.app', '27.4.1'), app('Xcode_27.4.1_Release_Candidate.app', '27.4.1', license_type='GM')]
        self.assertEqual(self.plan_old_ios_leg(self.make_listings_with_old_image(['27.2', '27.4.1'], apps)).new, '27.4.1')

    def test_a_target_that_also_has_an_older_ga_xcode_runs_only_its_newest_major(self) -> None:
        target_listing = xcode_28_listing()
        target_listing['xcode_apps'].append(app('Xcode_27.4.app', '27.4'))
        the_listings = self.make_listings_with_old_image(['27.4'], [app('Xcode_27.4.app', '27.4')])
        the_listings['xcode-28'] = target_listing
        self.assertEqual(self.plan_old_ios_leg(the_listings).new, '27.4')

    def test_the_old_major_is_the_newest_of_several_majors_below_the_target_in_any_listing_order(self) -> None:
        apps = [app('Xcode_27.2.app', '27.2'), app('Xcode_16.4.app', '16.4')]
        for versions in (['18.6', '27.2'], ['27.2', '18.6']):
            with self.subTest(versions=versions):
                self.assertEqual(self.plan_old_ios_leg(self.make_listings_with_old_image(versions, apps)).new, '27.2')

    def make_listings_shaped_like_the_local_mac(self, *extra_runtimes: Dict[str, Any]) -> Dict[str, Any]:
        apps = [app('Xcode_27.2.app', '27.2'), app('Xcode_27.1.app', '27.1'), app('Xcode_27.app', '27.0')]
        the_listings = self.make_listings_with_old_image(['27.0', '27.1', '27.2'], apps)
        for runtime, lists_one_screen in zip(the_listings['xcode-27']['runtimes'], (True, False, False)):
            runtime['lists_iphone_with_one_screen'] = lists_one_screen
        the_listings['xcode-27']['runtimes'].extend(extra_runtimes)
        return the_listings

    def test_the_old_major_leg_skips_runtimes_that_list_only_iphone_duo(self) -> None:
        leg = self.plan_old_ios_leg(self.make_listings_shaped_like_the_local_mac())
        self.assertEqual(leg.new, '27.0')

    def test_a_generic_runtime_next_to_the_device_specific_one_of_the_same_version_keeps_that_version(self) -> None:
        generic = {'platform': 'iOS', 'version': '27.2', 'name': 'iOS 27.2', 'available': True, 'lists_iphone_with_one_screen': True,
                   'identifier': 'com.apple.CoreSimulator.SimRuntime.iOS-27-2'}
        self.assertEqual(self.plan_old_ios_leg(self.make_listings_shaped_like_the_local_mac(generic)).new, '27.2')

    def test_the_listing_order_of_the_device_specific_and_the_generic_runtime_does_not_matter(self) -> None:
        generic = {'platform': 'iOS', 'version': '27.2', 'name': 'iOS 27.2', 'available': True, 'lists_iphone_with_one_screen': True,
                   'identifier': 'com.apple.CoreSimulator.SimRuntime.iOS-27-2'}
        the_listings = self.make_listings_shaped_like_the_local_mac(generic)
        the_listings['xcode-27']['runtimes'].reverse()
        self.assertEqual(self.plan_old_ios_leg(the_listings).new, '27.2')

    def test_runtimes_that_are_not_known_to_lack_a_one_screen_iphone_stay(self) -> None:
        the_listings = self.make_listings_shaped_like_the_local_mac()
        for runtime in the_listings['xcode-27']['runtimes']:
            runtime['lists_iphone_with_one_screen'] = None
        self.assertEqual(self.plan_old_ios_leg(the_listings).new, '27.2')
        for runtime in the_listings['xcode-27']['runtimes']:
            del runtime['lists_iphone_with_one_screen']
        self.assertEqual(self.plan_old_ios_leg(the_listings).new, '27.2')

    def test_no_leg_and_a_note_when_no_older_runtime_can_run_the_tests(self) -> None:
        the_listings = self.make_listings_shaped_like_the_local_mac()
        the_listings['xcode-27']['runtimes'][0]['lists_iphone_with_one_screen'] = False
        self.assertIsNone(self.plan_old_ios_leg(the_listings))
        self.assertEqual([note for note in self.last_notes if 'no iOS 27 leg was added' in note],
                         ['`xcode-27` lists no GA iOS 27 simulator runtime that has an iPhone with one built-in screen, '
                          'which the status bar tests need, so no iOS 27 leg was added for it.'])
        self.assertTrue(self.last_why.endswith(' so no iOS 27 leg was added for it.'), self.last_why)

    def make_listings_with_a_good_lower_major_and_only_duo_runtimes_in_the_newest_older_major(self) -> Dict[str, Any]:
        apps = [app('Xcode_27.2.app', '27.2'), app('Xcode_27.app', '27.0'), app('Xcode_16.4.app', '16.4')]
        the_listings = self.make_listings_with_old_image(['18.6', '27.0', '27.2'], apps)
        for runtime, lists_one_screen in zip(the_listings['xcode-27']['runtimes'], (True, False, False)):
            runtime['lists_iphone_with_one_screen'] = lists_one_screen
        return the_listings

    def test_the_newest_older_major_with_only_duo_runtimes_gets_a_note_and_no_leg_even_when_a_lower_major_is_fine(self) -> None:
        the_listings = self.make_listings_with_a_good_lower_major_and_only_duo_runtimes_in_the_newest_older_major()
        self.assertIsNone(self.plan_old_ios_leg(the_listings))
        self.assertEqual([note for note in self.last_notes if 'no iOS 27 leg was added' in note],
                         ['`xcode-27` lists no GA iOS 27 simulator runtime that has an iPhone with one built-in screen, '
                          'which the status bar tests need, so no iOS 27 leg was added for it.'])
        self.assertTrue(self.last_why.endswith(' so no iOS 27 leg was added for it.'), self.last_why)

    def test_the_newest_older_major_with_only_duo_runtimes_gets_no_note_when_an_ios_leg_covers_it(self) -> None:
        the_listings = self.make_listings_with_a_good_lower_major_and_only_duo_runtimes_in_the_newest_older_major()
        pinned = read_pinned_versions_from_texts(repo_text('device-tests.yml').replace("ios-version: '26.5'", "ios-version: '27.2'"),
                                                 repo_text('dotnet-build.yml'), repo_text('shared.env'))
        notes: List[str] = []
        self.assertIsNone(xcode_changes._plan_old_ios_major_leg(pinned, 'xcode-27', the_listings['xcode-27'], '27.2', 28, notes))
        self.assertEqual(notes, [])

    def test_a_target_that_runs_the_only_major_with_a_good_runtime_adds_no_note_about_screens(self) -> None:
        the_listings = self.make_listings_shaped_like_the_local_mac()
        the_listings['xcode-27']['runtimes'][0]['lists_iphone_with_one_screen'] = False
        notes: List[str] = []
        xcode_changes._plan_old_ios_major_leg(pinned_versions(), 'xcode-27', the_listings['xcode-27'], '27.2', 27, notes)
        self.assertEqual(notes, [])

    def test_a_ga_point_release_vouches_for_its_two_part_runtime_next_to_a_release_candidate_of_that_minor(self) -> None:
        apps = [app('Xcode_27.1.1.app', '27.1.1'), app('Xcode_27.1_Release_Candidate.app', '27.1', license_type='GM')]
        self.assertEqual(self.plan_old_ios_leg(self.make_listings_with_old_image(['27.0', '27.1'], apps)).new, '27.1')

    def test_the_newest_runtime_is_chosen_whatever_order_the_image_lists_them_in(self) -> None:
        apps = [app('Xcode_27.4.1.app', '27.4.1'), app('Xcode_27.app', '27.0')]
        self.assertEqual(self.plan_old_ios_leg(self.make_listings_with_old_image(['27.4.1', '27.0'], apps)).new, '27.4.1')

    def test_a_leg_named_by_identifier_does_not_stop_the_label_switch_from_adding_a_numbered_leg(self) -> None:
        identifier = 'com.apple.CoreSimulator.SimRuntime.iOS-26-5'
        device_tests = repo_text('device-tests.yml').replace("ios-version: '26.5'", "ios-version: '%s'" % identifier, 1)
        pinned = read_pinned_versions_from_texts(device_tests, repo_text('dotnet-build.yml'), repo_text('shared.env'))
        self.assertEqual(pinned.ios_legs[0].ios_version, identifier)
        result = plan(pinned=pinned, required=required_xcode_with_a_set_for_xcode_28(), the_listings=self.switch_listings(),
                      images=runner_images(with_xcode_28=True))
        self.assertEqual([c.new for c in result.changes_for_a_person[0].changes if c.kind == 'insert-ios-leg'], ['27.3'])

    def test_an_image_with_no_ga_xcode_app_cuts_no_runtime_by_major(self) -> None:
        the_listings = self.make_listings_with_old_image(['27.2', '28.1'], [app('Xcode_28_beta.app', '28.0', license_type='Beta')])
        self.assertEqual(xcode_changes.list_ga_ios_runtime_versions(the_listings['xcode-27']), ['27.2', '28.1'])

    def test_a_target_that_runs_every_listed_major_adds_no_leg_and_no_note(self) -> None:
        the_listings = self.make_listings_with_old_image(['27.2'], [app('Xcode_27.2.app', '27.2')])
        notes: List[str] = []
        leg = xcode_changes._plan_old_ios_major_leg(pinned_versions(), 'xcode-27', the_listings['xcode-27'], '27.2', 27, notes)
        self.assertEqual((leg, notes), (None, []))

    def test_a_last_minor_runtime_without_an_xcode_of_its_number_stays(self) -> None:
        leg = self.plan_old_ios_leg(self.make_listings_with_old_image(['27.5', '27.6'], [app('Xcode_27.5.app', '27.5')]))
        self.assertEqual(leg.new, '27.6')

    def test_runtimes_are_compared_by_number_not_by_text(self) -> None:
        leg = self.plan_old_ios_leg(self.make_listings_with_old_image(['27.9', '27.10'], [app('Xcode_27.10.app', '27.10')]))
        self.assertEqual(leg.new, '27.10')

    def test_a_beta_xcode_does_not_take_the_three_part_runtime_of_its_number_along(self) -> None:
        apps = [app('Xcode_27.2.app', '27.2'), app('Xcode_27.5_beta.app', '27.5', license_type='Beta')]
        self.assertEqual(self.plan_old_ios_leg(self.make_listings_with_old_image(['27.2', '27.5.1'], apps)).new, '27.2')

    def test_a_runtime_of_a_ga_named_xcode_whose_license_could_not_be_read_stays(self) -> None:
        apps = [app('Xcode_27.2.app', '27.2'), app('Xcode_27.4.app', '27.4', license_type=None)]
        self.assertEqual(self.plan_old_ios_leg(self.make_listings_with_old_image(['27.2', '27.4'], apps)).new, '27.4')

    def test_a_runtime_whose_number_a_ga_and_a_beta_app_share_stays(self) -> None:
        apps = [app('Xcode_27.3.app', '27.3'), app('Xcode_27.3_beta.app', '27.3', license_type='Beta')]
        self.assertEqual(self.plan_old_ios_leg(self.make_listings_with_old_image(['27.2', '27.3'], apps)).new, '27.3')

    def test_an_unavailable_runtime_is_not_chosen(self) -> None:
        the_listings = self.make_listings_with_old_image(['27.2', '27.4'], [app('Xcode_27.2.app', '27.2')])
        the_listings['xcode-27']['runtimes'][1]['available'] = False
        self.assertEqual(self.plan_old_ios_leg(the_listings).new, '27.2')

    def test_no_ga_runtime_adds_no_leg_and_says_so(self) -> None:
        apps = [app('Xcode_27.2.app', '27.2'), app('Xcode_27.3_beta.app', '27.3', license_type='Beta')]
        leg = self.plan_old_ios_leg(self.make_listings_with_old_image(['27.3'], apps))
        self.assertIsNone(leg)
        self.assertIn('`xcode-27` lists no GA iOS simulator runtime, so no iOS leg was added for it.', self.last_notes)
        self.assertIn('`xcode-27` lists no GA iOS simulator runtime, so no iOS leg was added for it.', self.last_why)

    def test_the_leg_version_is_the_version_field_of_a_listed_runtime(self) -> None:
        # ios.ps1 -Runtime matches a runtime's version field exactly (or an identifier suffix or name), never a shortened version.
        for the_listings in (self.make_listings_with_old_image(['27.2', '27.4.1'], [app('Xcode_27.4.1.app', '27.4.1')], {'27.4.1': 'iOS 27.4'}),
                             self.make_switch_listings_of_real_beta_image(), self.switch_listings()):
            leg = self.plan_old_ios_leg(the_listings)
            self.assertIn(leg.new, [r['version'] for r in the_listings['xcode-27']['runtimes'] if r['platform'] == 'iOS'])

    def test_the_planned_leg_is_read_back_and_checked_against_the_same_image(self) -> None:
        old_image = self.make_listings_with_old_image(['27.2', '27.4.1'], [app('Xcode_27.4.1.app', '27.4.1')], {'27.4.1': 'iOS 27.4'})
        leg = self.plan_old_ios_leg(old_image)
        patched = line_editor.apply_changes(repo_text('device-tests.yml'), [leg])
        reread = read_pinned_versions_from_texts(patched, repo_text('dotnet-build.yml'), repo_text('shared.env'))
        new_leg = reread.ios_legs[0]
        self.assertEqual((new_leg.ios_version, new_leg.runner, new_leg.xcode, new_leg.install_runtime), ('27.4.1', 'xcode-27', '27.4', False))
        self.assertEqual(old_image['xcode-27']['runtimes'][1]['identifier'], 'com.apple.CoreSimulator.SimRuntime.iOS-27-4')
        checked = older_ios_legs.check_older_ios_legs(reread, {'xcode-27': old_image['xcode-27'], 'macos-26': listing('macos-26'),
                                                               'macos-15': listing('macos-15')})
        self.assertEqual(checked.things_to_check, [])
        self.assertEqual(checked.source_problems, [])

    def test_the_planned_27_2_leg_on_the_real_beta_image_has_nothing_to_check_nightly(self) -> None:
        the_listings = self.make_switch_listings_of_real_beta_image()
        leg = self.plan_old_ios_leg(the_listings)
        patched = line_editor.apply_changes(repo_text('device-tests.yml'), [leg])
        reread = read_pinned_versions_from_texts(patched, repo_text('dotnet-build.yml'), repo_text('shared.env'))
        checked = older_ios_legs.check_older_ios_legs(reread, {'xcode-27': the_listings['xcode-27'], 'macos-26': listing('macos-26'),
                                                               'macos-15': listing('macos-15')})
        self.assertEqual((reread.ios_legs[0].ios_version, checked.things_to_check), ('27.2', []))

    def test_the_old_runtimes_stay_when_only_a_beta_app_has_the_new_major(self) -> None:
        apps = [app('Xcode_26_beta.app', '26.0', license_type='Beta'), app('Xcode_16.4.app', '16.4')]
        the_listings = self.make_listings_with_old_image(['18.4', '18.5', '26.0'], apps)
        self.assertEqual(xcode_changes.list_ga_ios_runtime_versions(the_listings['xcode-27']), ['18.4', '18.5'])

    def test_the_steps_name_both_required_checks_and_their_new_names(self) -> None:
        result = plan(required=required_xcode_with_a_set_for_xcode_28(), the_listings=self.switch_listings(),
                      images=runner_images(with_xcode_28=True))
        steps = '\n'.join(result.changes_for_a_person[0].steps)
        self.assertIn('`Build Library (xcode-27)` with `Build Library (xcode-28)`', steps)
        self.assertIn('`Build Sample App using Latest .NET SDK (xcode-27)` with '
                      '`Build Sample App using Latest .NET SDK (xcode-28)`', steps)
        self.assertNotIn('iOS 26.5', steps)
        self.assertIn('git apply -3', steps)
        self.assertIn('Another maintainer approves', steps)
        self.assertEqual(
            "Workload set `11.0.102` needs Xcode 28.0, which only `xcode-28` has as a GA release. The bot doesn't make this "
            'change itself: required checks are named after the label. The patch also moves the library to workload set '
            '`11.0.102` with Xcode 28.0.', result.changes_for_a_person[0].why)

    def test_the_why_names_the_library_set_when_it_differs_from_the_samples(self) -> None:
        # Arrange
        required = required_xcode_with(workload_set('11.0.102', '28.0'), workload_set('11.0.103', '28.0'))

        # Act
        result = plan(required=required, the_listings=self.switch_listings(), images=runner_images(with_xcode_28=True))

        # Assert
        self.assertEqual(
            "Workload set `11.0.103` needs Xcode 28.0, which only `xcode-28` has as a GA release. The bot doesn't make this "
            'change itself: required checks are named after the label. The patch also moves the library to workload set '
            '`11.0.102` with Xcode 28.0.', result.changes_for_a_person[0].why)

    def test_a_set_for_the_new_label_whose_ios_and_mac_catalyst_xcodes_differ_draws_no_move(self) -> None:
        # Arrange
        required = required_xcode_with(workload_set('11.0.102', '28.0', maccatalyst_xcode='27.2'))

        # Act
        result = plan(required=required, the_listings=self.switch_listings(), images=runner_images(with_xcode_28=True))

        # Assert
        self.assertEqual((result.changes_for_a_person, result.safe_changes, result.things_to_check), ([], [], []))

    def test_a_new_label_that_only_a_newer_sdk_band_has_an_xcode_for_cannot_host_both_builds(self) -> None:
        # Arrange
        required = required_xcode_with(workload_set('11.0.200', '28.0'))

        # Act
        result = plan(required=required, the_listings=self.switch_listings(), images=runner_images(with_xcode_28=True))

        # Assert
        self.assertEqual((result.changes_for_a_person, result.safe_changes), ([], []))
        self.assertEqual([thing.key for thing in result.things_to_check], ['xcode-label-cannot-host-both:xcode-27:xcode-28'])
        self.assertEqual(
            "The Apple jobs can't move to `xcode-28`, where the sample could use workload set `11.0.200`: no workload set of the "
            "library's band 11.0.100 from `11.0.100` up needs an Xcode that `xcode-28` has as a GA release, and one label drives "
            'both builds.', result.things_to_check[0].text)

    def test_an_unknown_rollout_state_of_the_new_label_is_a_thing_to_check(self) -> None:
        images = runner_images(with_xcode_28=True, states={'xcode-28-arm64': None})
        result = plan(required=required_xcode_with_a_set_for_xcode_28(), the_listings=self.switch_listings(), images=images)
        self.assertEqual(result.changes_for_a_person, [])
        self.assertEqual([thing.key for thing in result.things_to_check], ['rollout-state-unknown:xcode-28-arm64'])
        self.assertTrue(any('the move to it waits' in reason for reason in result.deferred))

    def test_unreadable_branch_rules_still_give_steps(self) -> None:
        result = plan(required=required_xcode_with_a_set_for_xcode_28(), the_listings=self.switch_listings(),
                      images=runner_images(with_xcode_28=True),
                      rules={'status': 'error', 'error': 'x', 'required_checks': []})
        steps = '\n'.join(result.changes_for_a_person[0].steps)
        self.assertIn('could not read the `main` ruleset', steps)

    def test_the_current_labels_changes_stay_in_the_pull_request_beside_the_label_move(self) -> None:
        # Arrange
        old_image_with_a_newer_ga_xcode = with_ga_xcode(self.switch_listings()['xcode-27'], '27.3')

        # Act
        result = plan(the_listings=dict(self.switch_listings(), **{'xcode-27': old_image_with_a_newer_ga_xcode}),
                      required=required_xcode_with_a_set_for_xcode_28(), images=runner_images(with_xcode_28=True))

        # Assert
        self.assertEqual(change_pairs(result), [sample_pair_change('11.0.101.1 with Xcode 27.2', '11.0.101.2 with Xcode 27.3')])
        self.assertEqual([change.new for change in result.changes_for_a_person[0].changes if change.kind == 'set-workload-set-and-xcode'],
                         ['11.0.102 with Xcode 28.0', '11.0.102 with Xcode 28.0'])

    def test_the_move_keeps_the_library_on_its_set_when_the_new_label_has_its_xcode_too(self) -> None:
        # Arrange
        new_image_with_both_xcodes = dict(xcode_28_listing(), xcode_apps=[app('Xcode_28.app', '28.0'), app('Xcode_27.2.app', '27.2')])

        # Act
        result = plan(required=required_xcode_with_a_set_for_xcode_28(),
                      the_listings=dict(self.switch_listings(), **{'xcode-28': new_image_with_both_xcodes}),
                      images=runner_images(with_xcode_28=True))

        # Assert
        pins = [change.pin for change in result.changes_for_a_person[0].changes if change.kind == 'set-workload-set-and-xcode']
        self.assertEqual(pins, ['env:' + SAMPLE_SET_KEY])

    def test_a_label_missing_from_the_readme_gets_no_move_and_no_item_and_the_run_summary_names_the_set(self) -> None:
        # Act
        result = plan(required=required_xcode_with_a_set_for_xcode_28(), the_listings=self.switch_listings(),
                      images=runner_images(with_xcode_28=False))

        # Assert
        self.assertEqual((result.changes_for_a_person, result.things_to_check), ([], []))
        self.assertTrue(any('`11.0.102` needs Xcode 28.0' in note for note in result.notes), result.notes)
        self.assertTrue(any('once the Apple label moves to `xcode-28`' in note for note in result.notes), result.notes)

    def test_a_new_label_that_has_the_xcode_only_as_a_release_candidate_gets_no_move_and_no_item(self) -> None:
        # Arrange
        new_image_with_a_candidate = dict(xcode_28_listing(), xcode_apps=[app('Xcode_28_Release_Candidate.app', '28.0', 'GM', ['Xcode_28.app'])])

        # Act
        result = plan(required=required_xcode_with_a_set_for_xcode_28(),
                      the_listings=dict(self.switch_listings(), **{'xcode-28': new_image_with_a_candidate}),
                      images=runner_images(with_xcode_28=True))

        # Assert
        self.assertEqual((result.changes_for_a_person, result.things_to_check, result.safe_changes), ([], [], []))

    def test_a_target_label_that_was_not_listed_gets_no_move_and_no_item(self) -> None:
        # Act
        result = plan(required=required_xcode_with_a_set_for_xcode_28(), the_listings=listings(),
                      images=runner_images(with_xcode_28=True))

        # Assert
        self.assertEqual((result.changes_for_a_person, result.things_to_check), ([], []))

    def test_the_move_waits_while_the_new_label_is_still_rolling_out(self) -> None:
        images = runner_images(with_xcode_28=True, states={'xcode-28-arm64': rollout_state('20270501.0001', 'Deploying to 20270601.0100')})
        result = plan(required=required_xcode_with_a_set_for_xcode_28(), the_listings=self.switch_listings(), images=images)
        self.assertEqual(result.changes_for_a_person, [])
        self.assertTrue(any('xcode-28-arm64' in reason for reason in result.deferred))

    def test_the_fork_moves_from_macos_26_to_xcode_27_without_an_ios_leg(self) -> None:
        fork_listings = listings()
        fork_images = runner_images()
        result = plan(pinned=pinned_versions(apple_label='macos-26'), the_listings=fork_listings, images=fork_images)
        self.assertEqual(result.safe_changes, [])
        self.assertEqual(len(result.changes_for_a_person), 1)
        change = result.changes_for_a_person[0]
        self.assertEqual(change.key, 'xcode-label:macos-26:xcode-27')
        self.assertEqual(sorted(c.kind for c in change.changes), ['replace-runner-label'] * 5)
        self.assertEqual({(c.old, c.new) for c in change.changes}, {('macos-26', 'xcode-27')})
        self.assertEqual(result.things_to_check, [])


class SourceProblemTests(unittest.TestCase):
    def test_a_workload_set_error_is_a_source_problem_and_nothing_else(self) -> None:
        result = plan(required={'status': 'error', 'error': 'nuget is down'})
        self.assertEqual([(p.key, p.family, p.message) for p in result.source_problems],
                         [('source:workload-sets', 'xcode', 'nuget is down')])
        self.assertEqual(result.safe_changes, [])

    def test_a_missing_apple_listing_is_a_source_problem(self) -> None:
        without = listings()
        del without['xcode-27']
        result = plan(the_listings=without)
        self.assertEqual([p.key for p in result.source_problems], ['source:macos-runner-image:xcode-27'])

    def test_a_failed_apple_listing_quotes_its_error(self) -> None:
        result = plan(the_listings=listings(**{'xcode-27': {'status': 'error', 'error': 'no image information'}}))
        self.assertEqual(result.source_problems[0].message, 'no image information')

    def test_every_rollout_state_failing_is_a_source_problem(self) -> None:
        images = dict(runner_images(), rollout_states_error='gist is down')
        result = plan(images=images)
        self.assertEqual([p.key for p in result.source_problems], ['source:runner-rollout-states'])

    def test_a_readme_problem_with_no_change_needed_stays_quiet(self) -> None:
        images = {'status': 'error', 'error': 'bad readme', 'rows': [], 'rollout_states': {}, 'rollout_states_error': None}
        result = plan(images=images)
        self.assertEqual((result.source_problems, result.things_to_check, result.safe_changes), ([], [], []))

    def test_a_readme_problem_gives_no_label_move_and_no_item(self) -> None:
        # Arrange
        images = {'status': 'error', 'error': 'bad readme', 'rows': [], 'rollout_states': {}, 'rollout_states_error': None}

        # Act
        result = plan(required=required_xcode_with_a_set_for_xcode_28(),
                      the_listings=listings(**{'xcode-28': xcode_28_listing()}), images=images)

        # Assert
        self.assertEqual((result.changes_for_a_person, result.things_to_check), ([], []))

    def test_an_unreadable_readme_defers_a_needed_change_without_blaming_a_rollout_state(self) -> None:
        images = {'status': 'error', 'error': 'bad readme', 'rows': [], 'rollout_states': {}, 'rollout_states_error': None}
        result = plan(the_listings=listings(**{'xcode-27': with_ga_xcode(listing('xcode-27-20261104'), '27.3')}), images=images)
        self.assertEqual(result.deferred, ['the runner images README could not be read; Xcode change waits'])
        self.assertIn('The runner images README could not be read; Xcode change waits.', result.notes)
        self.assertEqual(result.things_to_check, [])


if __name__ == '__main__':
    unittest.main()

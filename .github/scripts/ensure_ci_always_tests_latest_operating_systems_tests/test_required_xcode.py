from __future__ import annotations

import gzip
import json
import unittest
from types import SimpleNamespace

from ensure_ci_always_tests_latest_operating_systems import required_xcode
from ensure_ci_always_tests_latest_operating_systems.errors import NotFoundError, WorkloadSetError
from ensure_ci_always_tests_latest_operating_systems.required_xcode import (
    NUGET_PACKAGES, NUGET_REGISTRATION, DOTNET_RELEASES_INDEX, latest_sdk_of_channel, manifest_reference,
    list_listed_ga_versions, read_recommended_xcode, read_registration, read_required_xcode, read_workload_set, resolve_band)

from .helpers import FakeDownloader, fixture, nupkg

SET_11 = 'microsoft.net.workloads.11.0.100'
SET_10 = 'microsoft.net.workloads.10.0.200'


def package_url(package_id, version):
    return '%s/%s/%s/%s.%s.nupkg' % (NUGET_PACKAGES, package_id, version, package_id, version)


def set_package(fixture_name):
    return nupkg({'data/microsoft.net.workloads.workloadset.json': fixture('xcode/' + fixture_name)})


def dependencies_package(fixture_name):
    return nupkg({'data/WorkloadDependencies.json': fixture('xcode/' + fixture_name)})


SET_PACKAGE_VERSIONS = ('11.100.0', '11.100.1', '11.101.0', '11.101.1', '11.101.2')
IOS_MANIFEST = 'microsoft.net.sdk.ios.manifest-11.0.100'
MAC_CATALYST_MANIFEST = 'microsoft.net.sdk.maccatalyst.manifest-11.0.100'


def downloads_for_band_11():
    mapping = {
        '%s/%s/index.json' % (NUGET_PACKAGES, SET_11): fixture('xcode/idx-microsoft.net.workloads.11.0.100.json'),
        '%s/%s/index.json' % (NUGET_REGISTRATION, SET_11):
            gzip.compress(fixture('xcode/reg-microsoft.net.workloads.11.0.100.json')),
    }
    for package_version in SET_PACKAGE_VERSIONS:
        mapping[package_url(SET_11, package_version)] = set_package('workloadset-%s.json' % package_version)
    for manifest_version in ('27.2.11039', '27.2.11078', '27.3.11109'):
        mapping[package_url(IOS_MANIFEST, manifest_version)] = dependencies_package('deps-ios-%s.json' % manifest_version)
        mapping[package_url(MAC_CATALYST_MANIFEST, manifest_version)] = dependencies_package(
            'deps-maccatalyst-%s.json' % manifest_version)
    return mapping


def pinned_with(toolkit_net_version, latest_net_version, library_set='11.0.100', sample_set='11.0.101.1'):
    values = {'TOOLKIT_NET_VERSION': toolkit_net_version, 'LATEST_NET_VERSION': latest_net_version,
              'CommunityToolkitLibrary_WorkloadSet_Version': library_set, 'CommunityToolkitSample_WorkloadSet_Version': sample_set}
    return SimpleNamespace(shared_env={
        name: SimpleNamespace(value=value, line=number) for number, (name, value) in enumerate(values.items(), start=1)})


def downloads_of_set_packages(downloader):
    return [url for url in downloader.urls_requested() if '/microsoft.net.workloads.' in url and url.endswith('.nupkg')]


def registration_item(version, listed=True, published='2026-01-01T00:00:00+00:00'):
    entry = {'version': version, 'published': published}
    if listed is not None:
        entry['listed'] = listed
    return {'catalogEntry': entry}


def index_of(*versions):
    return json.dumps({'versions': list(versions)}).encode('utf-8')


class LatestSdkOfChannelTests(unittest.TestCase):
    def test_reads_the_latest_sdk_of_the_channel(self):
        self.assertEqual('11.0.100', latest_sdk_of_channel(fixture('xcode/releases-index.json'), '11.0'))
        self.assertEqual('10.0.404', latest_sdk_of_channel(fixture('xcode/releases-index.json'), '10.0'))

    def test_a_preview_latest_sdk_is_an_error(self):
        index = json.loads(fixture('xcode/releases-index.json'))
        index['releases-index'][0]['latest-sdk'] = '11.0.100-preview.7.26401.1'
        with self.assertRaises(WorkloadSetError):
            latest_sdk_of_channel(json.dumps(index).encode('utf-8'), '11.0')

    def test_an_unknown_channel_is_an_error(self):
        with self.assertRaises(WorkloadSetError):
            latest_sdk_of_channel(fixture('xcode/releases-index.json'), '99.0')

    def test_a_byte_order_mark_before_the_json_is_read(self):
        data = b'\xef\xbb\xbf' + fixture('xcode/releases-index.json')
        self.assertEqual('11.0.100', latest_sdk_of_channel(data, '11.0'))


class NewestListedGaTests(unittest.TestCase):
    def test_the_newest_listed_ga_set_of_the_fixture_comes_first_with_its_publish_date(self):
        # Arrange
        pages = read_registration(FakeDownloader(downloads_for_band_11()), SET_11)

        # Act
        version, published = list_listed_ga_versions(fixture('xcode/idx-microsoft.net.workloads.11.0.100.json'), pages)[0]

        # Assert
        self.assertEqual('11.101.2', version)
        self.assertEqual('2026-12-17T18:46:23.733+00:00', published)

    def test_every_listed_version_of_the_fixture_comes_back_newest_first_with_its_publish_date(self):
        # Arrange
        pages = read_registration(FakeDownloader(downloads_for_band_11()), SET_11)

        # Act
        listed = list_listed_ga_versions(fixture('xcode/idx-microsoft.net.workloads.11.0.100.json'), pages)

        # Assert
        self.assertEqual(['11.101.2', '11.101.1', '11.101.0', '11.100.1', '11.100.0'], [version for version, _ in listed])
        self.assertEqual('2026-12-08T21:26:49.577+00:00', listed[1][1])

    def test_an_unlisted_version_is_left_out_of_the_listed_versions(self):
        # Arrange
        pages = [{'items': [registration_item('11.100.2', listed=False), registration_item('11.100.1')]}]

        # Act
        listed = list_listed_ga_versions(index_of('11.100.1', '11.100.2'), pages)

        # Assert
        self.assertEqual(['11.100.1'], [version for version, _ in listed])

    def test_an_unordered_index_with_a_prerelease_and_an_unlisted_version_lists_the_newest_listed_ga_first(self):
        # Arrange
        pages = [{'items': [registration_item('11.100.2', listed=False), registration_item('11.100.1'),
                            registration_item('11.100.0'), registration_item('11.101.0-preview.1'),
                            registration_item('11.99.9')]}]
        index = index_of('11.100.1', '11.101.0-preview.1', '11.100.2', '11.99.9', '11.100.0')

        # Act
        newest_version = list_listed_ga_versions(index, pages)[0][0]

        # Assert
        self.assertEqual('11.100.1', newest_version)

    def test_numeric_order_beats_text_order(self):
        pages = [{'items': [registration_item('10.9.0'), registration_item('10.10.0')]}]
        self.assertEqual('10.10.0', list_listed_ga_versions(index_of('10.10.0', '10.9.0'), pages)[0][0])

    def test_a_missing_listed_property_counts_as_listed(self):
        pages = [{'items': [registration_item('11.100.0', listed=None)]}]
        self.assertEqual('11.100.0', list_listed_ga_versions(index_of('11.100.0'), pages)[0][0])

    def test_no_listed_ga_version_is_an_error(self):
        pages = [{'items': [registration_item('11.100.0', listed=False)]}]
        with self.assertRaises(WorkloadSetError):
            list_listed_ga_versions(index_of('11.100.0', '11.101.0-rc.1'), pages)


class ReadRegistrationTests(unittest.TestCase):
    def test_pages_without_inline_items_are_fetched_from_their_id(self):
        root_url = '%s/%s/index.json' % (NUGET_REGISTRATION, SET_11)
        page_url = '%s/%s/page/1.json' % (NUGET_REGISTRATION, SET_11)
        root = {'items': [{'@id': page_url, 'count': 1}]}
        page = {'items': [registration_item('11.100.1')]}
        downloader = FakeDownloader({root_url: json.dumps(root), page_url: gzip.compress(json.dumps(page).encode('utf-8'))})
        pages = read_registration(downloader, SET_11)
        self.assertEqual([page], pages)
        self.assertEqual([root_url, page_url], downloader.urls_requested())

    def test_a_gzip_body_that_the_downloader_left_compressed_is_decompressed(self):
        pages = read_registration(FakeDownloader(downloads_for_band_11()), SET_11)
        self.assertEqual(1, len(pages))
        self.assertEqual(5, len(pages[0]['items']))


class ManifestReferenceTests(unittest.TestCase):
    def test_a_set_of_band_10_0_200_references_band_10_0_100_manifests(self):
        workload_set = read_workload_set(set_package('workloadset-10.204.1.json'))
        version, band = manifest_reference(workload_set, 'Microsoft.NET.Sdk.iOS')
        self.assertEqual('10.0.100', band)
        self.assertTrue(version[0].isdigit())

    def test_the_manifest_band_is_the_part_after_the_slash(self):
        workload_set = read_workload_set(set_package('workloadset-11.100.1.json'))
        self.assertEqual(('27.2.11039', '11.0.100'), manifest_reference(workload_set, 'Microsoft.NET.Sdk.iOS'))

    def test_a_missing_entry_is_an_error(self):
        with self.assertRaises(WorkloadSetError):
            manifest_reference({}, 'Microsoft.NET.Sdk.iOS')

    def test_a_broken_workload_set_package_is_an_error(self):
        with self.assertRaises(WorkloadSetError):
            read_workload_set(nupkg({'data/other.json': '{}'}))
        with self.assertRaises(WorkloadSetError):
            read_workload_set(b'not a zip')


class ReadRecommendedXcodeTests(unittest.TestCase):
    def test_xcode_27_2_for_ios_and_mac_catalyst(self):
        self.assertEqual('27.2', read_recommended_xcode(dependencies_package('deps-ios-27.2.11039.json'), 'Microsoft.NET.Sdk.iOS'))
        self.assertEqual('27.2', read_recommended_xcode(
            dependencies_package('deps-maccatalyst-27.2.11039.json'), 'Microsoft.NET.Sdk.MacCatalyst'))

    def test_the_opt_in_pack_case_recommends_26_6(self):
        self.assertEqual('26.6', read_recommended_xcode(dependencies_package('deps-ios-26.5.10315.json'), 'Microsoft.NET.Sdk.iOS'))

    def test_a_byte_order_mark_before_the_json_is_read(self):
        data = b'\xef\xbb\xbf' + fixture('xcode/deps-ios-27.2.11039.json')
        package = nupkg({'data/WorkloadDependencies.json': data})
        self.assertEqual('27.2', read_recommended_xcode(package, 'Microsoft.NET.Sdk.iOS'))

    def test_a_missing_xcode_key_is_a_workload_set_error(self):
        dependencies = json.loads(fixture('xcode/deps-ios-27.2.11039.json'))
        del dependencies['microsoft.net.sdk.ios']['xcode']
        package = nupkg({'data/WorkloadDependencies.json': json.dumps(dependencies)})
        with self.assertRaises(WorkloadSetError):
            read_recommended_xcode(package, 'Microsoft.NET.Sdk.iOS')

    def test_a_three_part_recommendation_is_cut_to_major_minor(self):
        package = nupkg({'data/WorkloadDependencies.json': json.dumps(
            {'microsoft.net.sdk.ios': {'xcode': {'recommendedVersion': '26.4.1'}}})})
        self.assertEqual('26.4', read_recommended_xcode(package, 'Microsoft.NET.Sdk.iOS'))


class ResolveBandTests(unittest.TestCase):
    def test_band_11_0_100_resolves_its_newest_set_11_0_101_2_and_xcode_27_3_at_the_top_level(self):
        # Act
        result = resolve_band(FakeDownloader(downloads_for_band_11()), '11.0.100')

        # Assert
        self.assertEqual('ok', result['status'])
        self.assertEqual('11.0.100', result['band'])
        self.assertEqual('11.101.2', result['set_package_version'])
        self.assertEqual('11.0.101.2', result['set_version'])
        self.assertEqual('2026-12-17T18:46:23.733000+00:00', result['published'])
        self.assertEqual({'manifest': '27.3.11109', 'band': '11.0.100', 'xcode': '27.3'}, result['ios'])
        self.assertEqual({'manifest': '27.3.11109', 'band': '11.0.100', 'xcode': '27.3'}, result['maccatalyst'])

    def test_sets_lists_the_five_sets_of_the_band_newest_first_with_their_xcodes(self):
        # Act
        result = resolve_band(FakeDownloader(downloads_for_band_11()), '11.0.100')

        # Assert
        sets = result['sets']
        self.assertEqual(['11.0.101.2', '11.0.101.1', '11.0.101', '11.0.100.1', '11.0.100'], [entry['set_version'] for entry in sets])
        self.assertEqual(['27.3', '27.2', '27.2', '27.2', '27.2'], [entry['ios']['xcode'] for entry in sets])
        self.assertEqual(['27.3', '27.2', '27.2', '27.2', '27.2'], [entry['maccatalyst']['xcode'] for entry in sets])
        self.assertEqual({'ok'}, {entry['status'] for entry in sets})
        self.assertEqual({True}, {entry['listed'] for entry in sets})
        self.assertEqual('11.101.1', sets[1]['set_package_version'])
        self.assertEqual('2026-12-08T21:26:49.577000+00:00', sets[1]['published'])
        self.assertEqual('27.2.11078', sets[1]['ios']['manifest'])

    def test_the_top_level_fields_are_the_newest_set_of_sets(self):
        # Act
        result = resolve_band(FakeDownloader(downloads_for_band_11()), '11.0.100')

        # Assert
        newest = result['sets'][0]
        for field in ('set_version', 'set_package_version', 'published', 'ios', 'maccatalyst', 'status'):
            self.assertEqual(newest[field], result[field])

    def test_every_manifest_package_is_downloaded_once_although_three_sets_share_one(self):
        # Arrange
        downloader = FakeDownloader(downloads_for_band_11())

        # Act
        resolve_band(downloader, '11.0.100')

        # Assert
        requested = downloader.urls_requested()
        self.assertEqual(len(requested), len(set(requested)))
        self.assertEqual(5, len(downloads_of_set_packages(downloader)))
        self.assertEqual(6, len([url for url in requested if '.manifest-' in url]))

    def test_a_set_below_the_library_pin_is_not_downloaded(self):
        # Arrange
        downloader = FakeDownloader(downloads_for_band_11())

        # Act
        result = resolve_band(downloader, '11.0.100', library_pin_floor=(11, 0, 101))

        # Assert
        self.assertEqual(['11.0.101.2', '11.0.101.1', '11.0.101'], [entry['set_version'] for entry in result['sets']])
        self.assertEqual([package_url(SET_11, version) for version in ('11.101.2', '11.101.1', '11.101.0')],
                         [url for url in downloads_of_set_packages(downloader)])

    def test_the_library_pin_itself_is_read_with_the_sets_above_it(self):
        # Act
        result = resolve_band(FakeDownloader(downloads_for_band_11()), '11.0.100', library_pin_floor=(11, 0, 100, 1))

        # Assert
        self.assertEqual(['11.0.101.2', '11.0.101.1', '11.0.101', '11.0.100.1'], [entry['set_version'] for entry in result['sets']])

    def test_an_unlisted_pinned_set_below_the_floor_is_read_and_marked_unlisted(self):
        # Arrange
        mapping = downloads_for_band_11()
        registration = json.loads(fixture('xcode/reg-microsoft.net.workloads.11.0.100.json'))
        for item in registration['items'][0]['items']:
            if item['catalogEntry']['version'] == '11.101.0':
                item['catalogEntry']['listed'] = False
        mapping['%s/%s/index.json' % (NUGET_REGISTRATION, SET_11)] = gzip.compress(json.dumps(registration).encode('utf-8'))

        # Act
        result = resolve_band(FakeDownloader(mapping), '11.0.100', library_pin_floor=(11, 0, 101, 1), pinned_set_versions=['11.0.101'])

        # Assert
        self.assertEqual(['11.0.101.2', '11.0.101.1', '11.0.101'], [entry['set_version'] for entry in result['sets']])
        pinned = result['sets'][2]
        self.assertFalse(pinned['listed'])
        self.assertEqual('ok', pinned['status'])
        self.assertEqual('2026-12-08T20:18:17.960000+00:00', pinned['published'])

    def test_an_unlisted_set_that_is_not_pinned_is_left_out(self):
        # Arrange
        mapping = downloads_for_band_11()
        registration = json.loads(fixture('xcode/reg-microsoft.net.workloads.11.0.100.json'))
        for item in registration['items'][0]['items']:
            if item['catalogEntry']['version'] == '11.101.0':
                item['catalogEntry']['listed'] = False
        mapping['%s/%s/index.json' % (NUGET_REGISTRATION, SET_11)] = gzip.compress(json.dumps(registration).encode('utf-8'))

        # Act
        result = resolve_band(FakeDownloader(mapping), '11.0.100')

        # Assert
        self.assertNotIn('11.0.101', [entry['set_version'] for entry in result['sets']])

    def test_a_pinned_set_without_a_package_becomes_an_error_entry(self):
        # Act
        result = resolve_band(FakeDownloader(downloads_for_band_11()), '11.0.100', library_pin_floor=(11, 0, 101, 1),
                              pinned_set_versions=['11.0.150'])

        # Assert
        missing = result['sets'][-1]
        self.assertEqual('11.0.150', missing['set_version'])
        self.assertEqual('error', missing['status'])
        self.assertIn('11.0.150', missing['error'])
        self.assertEqual('ok', result['status'])

    def test_an_unreadable_older_set_becomes_an_error_entry_and_the_other_sets_are_still_read(self):
        # Arrange
        mapping = downloads_for_band_11()
        mapping[package_url(SET_11, '11.101.1')] = b'not a zip'

        # Act
        result = resolve_band(FakeDownloader(mapping), '11.0.100')

        # Assert
        by_version = {entry['set_version']: entry for entry in result['sets']}
        self.assertEqual('error', by_version['11.0.101.1']['status'])
        self.assertIn('11.101.1', by_version['11.0.101.1']['set_package_version'])
        self.assertTrue(by_version['11.0.101.1']['error'])
        self.assertIsNone(by_version['11.0.101.1']['ios'])
        self.assertEqual({'ok'}, {by_version[version]['status'] for version in ('11.0.101.2', '11.0.101', '11.0.100.1', '11.0.100')})
        self.assertEqual('ok', result['status'])

    def test_an_older_set_whose_manifest_package_is_missing_becomes_an_error_entry(self):
        # Arrange
        mapping = downloads_for_band_11()
        url = package_url(IOS_MANIFEST, '27.2.11078')
        mapping[url] = NotFoundError(url)

        # Act
        result = resolve_band(FakeDownloader(mapping), '11.0.100')

        # Assert
        self.assertEqual('error', result['sets'][1]['status'])
        self.assertEqual('ok', result['sets'][0]['status'])

    def test_an_unreadable_newest_set_still_raises(self):
        # Arrange
        mapping = downloads_for_band_11()
        mapping[package_url(SET_11, '11.101.2')] = b'not a zip'

        # Act & Assert
        with self.assertRaises(WorkloadSetError):
            resolve_band(FakeDownloader(mapping), '11.0.100')

    def test_a_missing_manifest_package_of_the_newest_set_still_raises(self):
        # Arrange
        mapping = downloads_for_band_11()
        url = package_url(MAC_CATALYST_MANIFEST, '27.3.11109')
        mapping[url] = NotFoundError(url)

        # Act & Assert
        with self.assertRaises(NotFoundError):
            resolve_band(FakeDownloader(mapping), '11.0.100')

    def test_band_10_0_200_resolves_manifests_of_band_10_0_100(self):
        index = index_of('10.204.1')
        registration = {'items': [{'items': [registration_item('10.204.1')]}]}
        mapping = {
            '%s/%s/index.json' % (NUGET_PACKAGES, SET_10): index,
            '%s/%s/index.json' % (NUGET_REGISTRATION, SET_10): json.dumps(registration),
            package_url(SET_10, '10.204.1'): set_package('workloadset-10.204.1.json'),
        }
        workload_set = json.loads(fixture('xcode/workloadset-10.204.1.json'))
        for platform in ('ios', 'maccatalyst'):
            key = 'Microsoft.NET.Sdk.iOS' if platform == 'ios' else 'Microsoft.NET.Sdk.MacCatalyst'
            version, band = workload_set[key].split('/')
            self.assertEqual('10.0.100', band)
            dependencies = json.loads(fixture('xcode/deps-ios-26.5.10315.json'))
            dependencies['microsoft.net.sdk.' + platform] = dependencies.pop('microsoft.net.sdk.ios')
            mapping[package_url('microsoft.net.sdk.%s.manifest-10.0.100' % platform, version)] = nupkg(
                {'data/WorkloadDependencies.json': json.dumps(dependencies)})
        result = resolve_band(FakeDownloader(mapping), '10.0.200')
        self.assertEqual('10.0.100', result['ios']['band'])
        self.assertEqual('26.6', result['ios']['xcode'])
        self.assertEqual('10.0.204.1', result['set_version'])

    def test_a_404_set_package_is_missing_not_an_error(self):
        url = '%s/microsoft.net.workloads.11.0.200/index.json' % NUGET_PACKAGES
        result = resolve_band(FakeDownloader({url: NotFoundError(url)}), '11.0.200')
        self.assertEqual('missing', result['status'])


class ReadRequiredXcodeTests(unittest.TestCase):
    def downloads_with_releases_index(self):
        mapping = downloads_for_band_11()
        mapping[DOTNET_RELEASES_INDEX] = fixture('xcode/releases-index.json')
        return mapping

    def test_library_and_sample_band_11_0_100_need_xcode_27_3_for_the_newest_set(self):
        # Act
        result = read_required_xcode(FakeDownloader(self.downloads_with_releases_index()), pinned_with('11.0.100', '11.0.x'))

        # Assert
        self.assertEqual('ok', result['status'])
        self.assertEqual('11.0.100', result['library_pinned_band'])
        self.assertEqual('11.0.100', result['sample_band'])
        self.assertEqual('11.0.100', result['latest_sdk'])
        self.assertEqual(['11.0.100'], list(result['bands']))
        self.assertEqual('27.3', result['bands']['11.0.100']['ios']['xcode'])
        self.assertEqual('27.3', result['bands']['11.0.100']['maccatalyst']['xcode'])
        self.assertEqual(5, len(result['bands']['11.0.100']['sets']))
        json.dumps(result)

    def test_a_library_pin_above_the_oldest_sets_keeps_the_sets_below_it_unread(self):
        # Arrange
        downloader = FakeDownloader(self.downloads_with_releases_index())

        # Act
        result = read_required_xcode(downloader, pinned_with('11.0.100', '11.0.x', library_set='11.0.101', sample_set='11.0.101.1'))

        # Assert
        self.assertEqual(['11.0.101.2', '11.0.101.1', '11.0.101'], [entry['set_version'] for entry in result['bands']['11.0.100']['sets']])
        self.assertEqual(3, len(downloads_of_set_packages(downloader)))

    def test_a_sample_pin_below_the_library_pin_is_still_read(self):
        # Arrange
        mapping = self.downloads_with_releases_index()

        # Act
        result = read_required_xcode(FakeDownloader(mapping), pinned_with('11.0.100', '11.0.x', library_set='11.0.101.1', sample_set='11.0.100'))

        # Assert
        self.assertEqual(['11.0.101.2', '11.0.101.1', '11.0.100'], [entry['set_version'] for entry in result['bands']['11.0.100']['sets']])

    def test_a_pinned_preview_set_has_no_package_in_the_ga_band_and_becomes_an_error_entry(self):
        # Arrange
        preview_pin = '11.0.100-rc.2.26513.4'
        downloader = FakeDownloader(self.downloads_with_releases_index())

        # Act
        result = read_required_xcode(downloader, pinned_with('11.0.100', '11.0.x', library_set='11.0.101.1', sample_set=preview_pin))

        # Assert
        sets = result['bands']['11.0.100']['sets']
        self.assertEqual('ok', result['status'])
        self.assertEqual(preview_pin, sets[-1]['set_version'])
        self.assertEqual('error', sets[-1]['status'])
        self.assertIn('microsoft.net.workloads.11.0.100', sets[-1]['error'])

    def test_a_missing_set_key_in_shared_env_is_an_error(self):
        # Arrange
        pinned = pinned_with('11.0.100', '11.0.x')
        del pinned.shared_env['CommunityToolkitSample_WorkloadSet_Version']

        # Act & Assert
        with self.assertRaises(WorkloadSetError):
            read_required_xcode(FakeDownloader(self.downloads_with_releases_index()), pinned)

    def test_a_pinned_set_version_that_is_not_a_workload_set_is_an_error(self):
        # Act & Assert
        with self.assertRaises(WorkloadSetError):
            read_required_xcode(FakeDownloader(self.downloads_with_releases_index()),
                                pinned_with('11.0.100', '11.0.x', sample_set='11.0.1xx'))

    def test_a_full_latest_version_needs_no_releases_index(self):
        result = read_required_xcode(FakeDownloader(downloads_for_band_11()), pinned_with('11.0.103', '11.0.100'))
        self.assertIsNone(result['latest_sdk'])
        self.assertEqual('11.0.100', result['sample_band'])

    def test_every_band_between_the_library_and_the_sample_is_resolved(self):
        mapping = self.downloads_with_releases_index()
        url = '%s/microsoft.net.workloads.11.0.100/index.json' % NUGET_PACKAGES
        index = json.loads(fixture('xcode/releases-index.json'))
        index['releases-index'][0]['latest-sdk'] = '11.0.201'
        mapping[DOTNET_RELEASES_INDEX] = json.dumps(index)
        missing_url = '%s/microsoft.net.workloads.11.0.200/index.json' % NUGET_PACKAGES
        mapping[missing_url] = NotFoundError(missing_url)
        downloader = FakeDownloader(mapping)
        result = read_required_xcode(downloader, pinned_with('11.0.100', '11.0.x'))
        self.assertEqual(['11.0.100', '11.0.200'], list(result['bands']))
        self.assertEqual('missing', result['bands']['11.0.200']['status'])
        self.assertIn(url, downloader.urls_requested())

    def test_a_manifest_package_shared_by_two_bands_is_downloaded_once(self):
        # Arrange
        mapping = self.downloads_with_releases_index()
        index = json.loads(fixture('xcode/releases-index.json'))
        index['releases-index'][0]['latest-sdk'] = '11.0.201'
        mapping[DOTNET_RELEASES_INDEX] = json.dumps(index)
        set_200 = 'microsoft.net.workloads.11.0.200'
        registration = {'items': [{'items': [registration_item('11.200.0')]}]}
        mapping['%s/%s/index.json' % (NUGET_PACKAGES, set_200)] = index_of('11.200.0')
        mapping['%s/%s/index.json' % (NUGET_REGISTRATION, set_200)] = json.dumps(registration)
        mapping[package_url(set_200, '11.200.0')] = set_package('workloadset-11.101.2.json')
        downloader = FakeDownloader(mapping)

        # Act
        result = read_required_xcode(downloader, pinned_with('11.0.100', '11.0.x'))

        # Assert
        requested = downloader.urls_requested()
        self.assertEqual('ok', result['bands']['11.0.200']['status'])
        self.assertEqual(len(requested), len(set(requested)))

    def test_a_sample_band_below_the_library_band_still_resolves_both(self):
        from ensure_ci_always_tests_latest_operating_systems.required_xcode import _bands_from_to
        self.assertEqual(['11.0.100', '11.0.200'], _bands_from_to('11.0.200', '11.0.100'))
        self.assertEqual(['11.0.100', '11.0.200', '11.0.300'], _bands_from_to('11.0.100', '11.0.300'))
        self.assertEqual(['11.0.100'], _bands_from_to('11.0.100', '11.0.100'))

    def test_a_missing_library_band_is_an_error(self):
        url = '%s/microsoft.net.workloads.11.0.100/index.json' % NUGET_PACKAGES
        mapping = self.downloads_with_releases_index()
        mapping[url] = NotFoundError(url)
        with self.assertRaises(WorkloadSetError):
            read_required_xcode(FakeDownloader(mapping), pinned_with('11.0.100', '11.0.x'))

    def test_a_preview_latest_sdk_is_an_error(self):
        index = json.loads(fixture('xcode/releases-index.json'))
        index['releases-index'][0]['latest-sdk'] = '11.0.100-rc.1.1'
        mapping = self.downloads_with_releases_index()
        mapping[DOTNET_RELEASES_INDEX] = json.dumps(index)
        with self.assertRaises(WorkloadSetError):
            read_required_xcode(FakeDownloader(mapping), pinned_with('11.0.100', '11.0.x'))

    def test_the_constants_name_the_documented_hosts(self):
        self.assertTrue(required_xcode.NUGET_PACKAGES.startswith('https://api.nuget.org/'))


if __name__ == '__main__':
    unittest.main()

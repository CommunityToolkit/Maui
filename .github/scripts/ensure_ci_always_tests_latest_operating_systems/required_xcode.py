"""Which Xcode the iOS and Mac Catalyst workloads of each .NET SDK feature band need, read from NuGet."""
from __future__ import annotations

import gzip
import io
import json
import re
import zipfile
from typing import Any, Dict, Iterable, List, Optional, Tuple

from .errors import NotFoundError, UnreadableSourceError, WorkloadSetError
from .pinned_versions import LIBRARY_BUILD, SAMPLE_BUILD
from .version_numbers import (
    channel_of, feature_band, major_minor, numeric_key, parse_utc, parse_workload_set_band, workload_set_version)

NUGET_PACKAGES = 'https://api.nuget.org/v3-flatcontainer'
NUGET_REGISTRATION = 'https://api.nuget.org/v3/registration5-gz-semver2'
DOTNET_RELEASES_INDEX = 'https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json'

WORKLOAD_SET_MEMBER = 'data/microsoft.net.workloads.workloadset.json'
WORKLOAD_DEPENDENCIES_MEMBER = 'data/WorkloadDependencies.json'
IOS_KEY = 'Microsoft.NET.Sdk.iOS'
MAC_CATALYST_KEY = 'Microsoft.NET.Sdk.MacCatalyst'

_GZIP_MAGIC = b'\x1f\x8b'
_BAND = re.compile(r'(\d+)\.(\d+)\.(\d+)', re.ASCII)


def parse_json_bytes(data: bytes, what: str) -> Any:
    """utf-8-sig because NuGet packages sometimes start their JSON with a byte order mark."""
    try:
        return json.loads(data.decode('utf-8-sig'))
    except (UnicodeDecodeError, ValueError) as error:
        raise WorkloadSetError('%s is not valid JSON: %s' % (what, error))


def _gunzip_when_compressed(data: bytes, what: str) -> bytes:
    if not data.startswith(_GZIP_MAGIC):
        return data
    try:
        return gzip.decompress(data)
    except (OSError, EOFError) as error:
        raise WorkloadSetError('%s has a broken gzip body: %s' % (what, error))


def latest_sdk_of_channel(releases_index: bytes, channel: str) -> str:
    index = parse_json_bytes(releases_index, 'the .NET releases index')
    entries = index.get('releases-index') if isinstance(index, dict) else None
    if not isinstance(entries, list):
        raise WorkloadSetError('the .NET releases index has no "releases-index" list')
    for entry in entries:
        if isinstance(entry, dict) and entry.get('channel-version') == channel:
            latest_sdk = entry.get('latest-sdk')
            if not isinstance(latest_sdk, str) or not latest_sdk:
                raise WorkloadSetError('the .NET releases index has no latest-sdk for channel %s' % channel)
            if '-' in latest_sdk:
                raise WorkloadSetError(
                    'latest-sdk %s of channel %s is a preview, but the workflows install GA SDKs only' % (latest_sdk, channel))
            return latest_sdk
    raise WorkloadSetError('the .NET releases index has no channel %s' % channel)


def _read_index_versions(index_json: bytes) -> List[str]:
    index = parse_json_bytes(index_json, 'the package version index')
    versions = index.get('versions') if isinstance(index, dict) else None
    if not isinstance(versions, list):
        raise WorkloadSetError('the package version index has no "versions" list')
    return [version for version in versions if isinstance(version, str)]


def _read_registration_entries(registration_pages: List[Dict[str, Any]]) -> Dict[str, Dict[str, Any]]:
    entries: Dict[str, Dict[str, Any]] = {}
    for page in registration_pages:
        for item in page.get('items') or []:
            entry = item.get('catalogEntry') if isinstance(item, dict) else None
            if isinstance(entry, dict) and isinstance(entry.get('version'), str):
                entries[entry['version'].lower()] = entry
    return entries


def list_listed_ga_versions(index_json: bytes, registration_pages: List[Dict[str, Any]]) -> List[Tuple[str, str]]:
    """Every listed GA version with its publish date, newest first; the flat container's order is undocumented and includes unlisted ones."""
    entries = _read_registration_entries(registration_pages)
    candidates = []
    for version in _read_index_versions(index_json):
        entry = entries.get(version.lower())
        if '-' in version or entry is None or entry.get('listed') is False:
            continue
        try:
            candidates.append((numeric_key(version), version, entry.get('published') or ''))
        except ValueError:
            continue
    if not candidates:
        raise WorkloadSetError('no listed GA version found in the package version index')
    candidates.sort(reverse=True)
    return [(version, published) for _, version, published in candidates]


def newest_listed_ga(index_json: bytes, registration_pages: List[Dict[str, Any]]) -> Tuple[str, str]:
    return list_listed_ga_versions(index_json, registration_pages)[0]


def read_registration(downloader: Any, package_id: str) -> List[Dict[str, Any]]:
    root_url = '%s/%s/index.json' % (NUGET_REGISTRATION, package_id)
    root = parse_json_bytes(_gunzip_when_compressed(downloader.get(root_url), root_url), root_url)
    pages = []
    for page in (root.get('items') if isinstance(root, dict) else None) or []:
        if 'items' not in page:
            page_url = page.get('@id')
            if not isinstance(page_url, str):
                raise WorkloadSetError('a registration page of %s has neither items nor an @id' % package_id)
            page = parse_json_bytes(_gunzip_when_compressed(downloader.get(page_url), page_url), page_url)
        pages.append(page)
    return pages


def _read_zip_member(nupkg: bytes, member: str) -> bytes:
    try:
        with zipfile.ZipFile(io.BytesIO(nupkg)) as archive:
            return archive.read(member)
    except (zipfile.BadZipFile, KeyError) as error:
        raise WorkloadSetError('the package has no readable %s: %s' % (member, error))


def read_workload_set(nupkg: bytes) -> Dict[str, Any]:
    workload_set = parse_json_bytes(_read_zip_member(nupkg, WORKLOAD_SET_MEMBER), 'the workload set')
    if not isinstance(workload_set, dict):
        raise WorkloadSetError('the workload set is not a JSON object')
    return workload_set


def manifest_reference(set_json: Dict[str, Any], platform_key: str) -> Tuple[str, str]:
    """The manifest band is the part after the slash: sets of bands 10.0.200-400 reference band-10.0.100 manifests."""
    value = set_json.get(platform_key)
    if not isinstance(value, str) or value.count('/') != 1:
        raise WorkloadSetError('the workload set has no "<version>/<band>" entry for %s' % platform_key)
    version, band = value.split('/')
    if not version or not band:
        raise WorkloadSetError('the workload set entry for %s is malformed: %s' % (platform_key, value))
    return version, band


def read_recommended_xcode(nupkg: bytes, platform_key: str) -> str:
    dependencies = parse_json_bytes(_read_zip_member(nupkg, WORKLOAD_DEPENDENCIES_MEMBER), 'WorkloadDependencies.json')
    section = dependencies.get(platform_key.lower()) if isinstance(dependencies, dict) else None
    xcode = section.get('xcode') if isinstance(section, dict) else None
    recommended = xcode.get('recommendedVersion') if isinstance(xcode, dict) else None
    if not isinstance(recommended, str):
        raise WorkloadSetError('WorkloadDependencies.json has no xcode recommendedVersion for %s' % platform_key.lower())
    try:
        return major_minor(recommended)
    except ValueError:
        raise WorkloadSetError('the recommended Xcode %r of %s is not a version' % (recommended, platform_key.lower()))


def _set_package_id(band: str) -> str:
    return 'microsoft.net.workloads.%s' % band.lower()


def _download_manifest_package(downloader: Any, manifest_packages: Dict[str, bytes], package_id: str, version: str) -> bytes:
    url = '%s/%s/%s/%s.%s.nupkg' % (NUGET_PACKAGES, package_id, version.lower(), package_id, version.lower())
    if url not in manifest_packages:
        manifest_packages[url] = downloader.get(url)
    return manifest_packages[url]


def _resolve_manifest(downloader: Any, manifest_packages: Dict[str, bytes], set_json: Dict[str, Any], platform_key: str) -> Dict[str, str]:
    manifest_version, manifest_band = manifest_reference(set_json, platform_key)
    package_id = 'microsoft.net.sdk.%s.manifest-%s' % (platform_key.split('.')[-1].lower(), manifest_band.lower())
    nupkg = _download_manifest_package(downloader, manifest_packages, package_id, manifest_version)
    return {'manifest': manifest_version, 'band': manifest_band, 'xcode': read_recommended_xcode(nupkg, platform_key)}


def _set_order_key(package_version: str) -> Tuple[Tuple[int, ...], int]:
    """A preview sorts below the GA set of the same numbers."""
    core = package_version.split('-', 1)[0]
    return numeric_key(core), 0 if '-' in package_version else 1


def _is_at_or_above(package_version: str, floor: Tuple[int, ...]) -> bool:
    """A version that can't be converted counts as above, so reading it reports the problem instead of hiding the set."""
    try:
        return numeric_key(workload_set_version(package_version)) >= floor
    except ValueError:
        return True


def _read_set(downloader: Any, manifest_packages: Dict[str, bytes], band: str, package_version: str,
              published: str, is_listed: bool) -> Dict[str, Any]:
    package_id = _set_package_id(band)
    set_nupkg = downloader.get('%s/%s/%s/%s.%s.nupkg' % (
        NUGET_PACKAGES, package_id, package_version.lower(), package_id, package_version.lower()))
    set_json = read_workload_set(set_nupkg)
    try:
        set_version = workload_set_version(package_version)
        published_utc = parse_utc(published).isoformat() if published else ''
    except ValueError as error:
        raise WorkloadSetError('the workload set package %s has an unreadable version or date: %s' % (package_version, error))
    return {
        'set_version': set_version,
        'set_package_version': package_version,
        'published': published_utc,
        'listed': is_listed,
        'status': 'ok',
        'ios': _resolve_manifest(downloader, manifest_packages, set_json, IOS_KEY),
        'maccatalyst': _resolve_manifest(downloader, manifest_packages, set_json, MAC_CATALYST_KEY),
    }


def _describe_unreadable_set(package_version: str, published: str, is_listed: bool, error: Exception) -> Dict[str, Any]:
    try:
        set_version = workload_set_version(package_version)
    except ValueError:
        set_version = package_version
    return {
        'set_version': set_version, 'set_package_version': package_version, 'published': published, 'listed': is_listed,
        'status': 'error', 'error': str(error), 'ios': None, 'maccatalyst': None,
    }


def _find_package_of_set_version(package_versions: Iterable[str], pinned_set_version: str) -> Optional[str]:
    """Found by converting the package versions. Only GA sets are in a band's own package, so a preview pin finds nothing here."""
    for package_version in package_versions:
        try:
            if workload_set_version(package_version) == pinned_set_version:
                return package_version
        except ValueError:
            continue
    return None


def resolve_band(downloader: Any, band: str, library_pin_floor: Tuple[int, ...] = (),
                 pinned_set_versions: Iterable[str] = (), manifest_packages: Optional[Dict[str, bytes]] = None) -> Dict[str, Any]:
    """Reads every listed GA set at or above the floor, the pinned sets even when unlisted, and always the newest listed set."""
    manifest_packages = {} if manifest_packages is None else manifest_packages
    package_id = _set_package_id(band)
    index_url = '%s/%s/index.json' % (NUGET_PACKAGES, package_id)
    try:
        index_json = downloader.get(index_url)
    except NotFoundError:
        return {'status': 'missing', 'band': band, 'sets': []}
    registration = read_registration(downloader, package_id)
    listed_ga = list_listed_ga_versions(index_json, registration)
    newest_package_version = listed_ga[0][0]
    entries = _read_registration_entries(registration)
    published_by_package: Dict[str, str] = {}
    for package_version, published in listed_ga:
        if package_version == newest_package_version or _is_at_or_above(package_version, library_pin_floor):
            published_by_package[package_version] = published
    pinned_sets_without_package: List[str] = []
    index_versions = _read_index_versions(index_json)
    for pinned_set_version in pinned_set_versions:
        package_version = _find_package_of_set_version(index_versions, pinned_set_version)
        if package_version is None:
            pinned_sets_without_package.append(pinned_set_version)
        elif package_version not in published_by_package:
            entry = entries.get(package_version.lower()) or {}
            published_by_package[package_version] = entry.get('published') or ''
    listed_versions = {version for version, _ in listed_ga}
    sets: List[Dict[str, Any]] = []
    for package_version in sorted(published_by_package, key=_set_order_key, reverse=True):
        published = published_by_package[package_version]
        try:
            sets.append(_read_set(
                downloader, manifest_packages, band, package_version, published, package_version in listed_versions))
        except UnreadableSourceError as error:
            if package_version == newest_package_version:
                raise
            sets.append(_describe_unreadable_set(
                package_version, published, package_version in listed_versions, error))
    for pinned_set_version in pinned_sets_without_package:
        sets.append({
            'set_version': pinned_set_version, 'set_package_version': '', 'published': '', 'listed': False, 'status': 'error',
            'error': 'the pinned workload set %s has no package in %s' % (pinned_set_version, package_id),
            'ios': None, 'maccatalyst': None})
    newest = next(entry for entry in sets if entry['set_package_version'] == newest_package_version)
    return dict(newest, band=band, sets=sets)


def _band_of_net_version(version: str, what: str) -> str:
    try:
        return feature_band(version)
    except ValueError:
        raise WorkloadSetError('%s %r is not a .NET SDK version' % (what, version))


def _bands_from_to(library_pinned_band: str, sample_band: str) -> List[str]:
    library = _BAND.fullmatch(library_pinned_band)
    sample = _BAND.fullmatch(sample_band)
    if library is None or sample is None or library.group(1, 2) != sample.group(1, 2):
        return [library_pinned_band] if library_pinned_band == sample_band else [library_pinned_band, sample_band]
    prefix = '%s.%s' % library.group(1, 2)
    lower, higher = sorted((int(library.group(3)), int(sample.group(3))))
    patches = sorted(set(range(lower, higher + 1, 100)) | {lower, higher})
    return ['%s.%d' % (prefix, patch) for patch in patches]


def _optional_env_value(pinned: Any, name: str) -> Optional[str]:
    entry = pinned.shared_env.get(name)
    return entry.value if entry is not None else None


def _required_env_value(pinned: Any, name: str) -> str:
    value = _optional_env_value(pinned, name)
    if value is None:
        raise WorkloadSetError('shared.env needs %s' % name)
    return value


def _parse_pinned_set_band(pinned_set_version: str) -> str:
    try:
        return parse_workload_set_band(pinned_set_version)
    except ValueError as error:
        raise WorkloadSetError(str(error))


def read_required_xcode(downloader: Any, pinned: Any) -> Dict[str, Any]:
    toolkit_net_version = _optional_env_value(pinned, 'TOOLKIT_NET_VERSION')
    latest_net_version = _optional_env_value(pinned, 'LATEST_NET_VERSION')
    if toolkit_net_version is None or latest_net_version is None:
        raise WorkloadSetError('shared.env needs TOOLKIT_NET_VERSION and LATEST_NET_VERSION')
    library_pinned_band = _band_of_net_version(toolkit_net_version, 'TOOLKIT_NET_VERSION')
    channel = channel_of(latest_net_version)
    latest_sdk: Optional[str] = None
    if channel is not None:
        latest_sdk = latest_sdk_of_channel(downloader.get(DOTNET_RELEASES_INDEX), channel)
        sample_band = _band_of_net_version(latest_sdk, 'latest-sdk')
    else:
        sample_band = _band_of_net_version(latest_net_version, 'LATEST_NET_VERSION')
    library_pinned_set = _required_env_value(pinned, LIBRARY_BUILD.workload_set_key)
    sample_pinned_set = _required_env_value(pinned, SAMPLE_BUILD.workload_set_key)
    band_of_pinned_set = {version: _parse_pinned_set_band(version) for version in (library_pinned_set, sample_pinned_set)}
    library_pin_floor = _set_order_key(library_pinned_set)[0]
    manifest_packages: Dict[str, bytes] = {}
    bands: Dict[str, Any] = {}
    for band in _bands_from_to(library_pinned_band, sample_band):
        result = resolve_band(
            downloader, band, library_pin_floor, sorted(version for version, pin_band in band_of_pinned_set.items() if pin_band == band),
            manifest_packages)
        if result['status'] == 'missing' and band == library_pinned_band:
            raise WorkloadSetError('there is no workload set package for the library band %s' % band)
        bands[band] = result
    return {
        'status': 'ok',
        'toolkit_net_version': toolkit_net_version,
        'latest_net_version': latest_net_version,
        'latest_sdk': latest_sdk,
        'library_pinned_band': library_pinned_band,
        'sample_band': sample_band,
        'bands': bands,
    }

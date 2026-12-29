"""Plans the Xcode edits: shared.env values the bot may change itself, and the move to a new xcode-NN label a person must make."""
from __future__ import annotations

import re
from datetime import datetime
from typing import Any, Dict, List, Mapping, Optional, Set, Tuple

from .data_types import (ChangeForAPerson, FamilyPlan, PinnedVersions, RolloutState, SafeChange, SourceProblem,
                         ThingToCheck)
from .ios_runtimes import can_a_runtime_found_by_ios_script_run_the_tests
from .markdown_text import markdown_code
from .pinned_versions import BUILDS, DEVICE_TESTS_FILE, LIBRARY_BUILD, SAMPLE_BUILD, SHARED_ENV_FILE, BuildPins
from .version_numbers import (format_workload_set_with_xcode, is_dotted_number, major, major_minor, numeric_key, parse_utc,
                              parse_workload_set_band)
from .workload_set_choice import (LEFT_ALONE, LEFT_ALONE_PIN_IS_NOT_A_GA_SET, LEFT_ALONE_PIN_IS_NOT_IN_THE_SETS,
                                  LEFT_ALONE_PIN_IS_UNREADABLE, NO_USABLE_SET, SKIP_IOS_AND_MACCATALYST_DIFFER,
                                  SKIP_NEWER_SET_WITH_OLDER_XCODE, SKIP_UNREADABLE, SKIP_XCODE_NOT_GA, SetChoice, SkippedSet,
                                  WorkloadSet, choose_library_set, choose_sample_set)

FAMILY = 'xcode'
GA_XCODE_APP_NAME = re.compile(r'^Xcode_[0-9]+(\.[0-9]+){0,2}\.app$', re.ASCII)
FIRST_IOS_MAJOR_NUMBERED_LIKE_ITS_XCODE = 26
REASONS_WORTH_A_NOTE = (SKIP_XCODE_NOT_GA, SKIP_IOS_AND_MACCATALYST_DIFFER, SKIP_UNREADABLE, SKIP_NEWER_SET_WITH_OLDER_XCODE)
APPLE_LABEL_PATTERN = re.compile(r'^(xcode|macos)-[0-9]+$', re.ASCII)


def _is_ga_xcode_app(app: Mapping[str, Any]) -> bool:
    """Stricter than setup-xcode, which also takes an RC folder: a real GA folder name, and a license type that is present and not a beta."""
    license_type = app.get('license_type')
    return bool(GA_XCODE_APP_NAME.match(app.get('folder') or '') and license_type and 'beta' not in str(license_type).lower())


def ga_xcode_versions(listing: Mapping[str, Any]) -> Set[str]:
    return {major_minor(app['version']) for app in listing.get('xcode_apps', []) if _is_ga_xcode_app(app) and app.get('version')}


def _as_rollout_state(value: Any) -> Optional[RolloutState]:
    if value is None or isinstance(value, RolloutState):
        return value
    return RolloutState.from_json(value)


def _image_build(listing: Mapping[str, Any]) -> str:
    version = (listing.get('image') or {}).get('version') or ''
    return '.'.join(version.split('.')[:2])


def _rollout_readiness(listing: Mapping[str, Any], rollout_states: Mapping[str, Any]) -> Tuple[str, str]:
    image_name = (listing.get('image') or {}).get('name') or ''
    state = _as_rollout_state((rollout_states or {}).get(image_name))
    if state is None:
        return 'unknown', 'the rollout state of %s is unknown' % image_name
    build = _image_build(listing)
    if state.deployed_build == build:
        return 'ready', '%s is fully deployed on build %s' % (image_name, build)
    return 'not-ready', 'rollout of %s in progress: the listing is on build %s, the deployed build is %s' % (
        image_name, build, state.deployed_build)


def rollout_ready(listing: Mapping[str, Any], rollout_states: Mapping[str, Any]) -> Tuple[bool, str]:
    """A listing on a build that is still deploying counts as ready when it is the deployed build: that build runs wherever
    the new one hasn't replaced it, and a newer build of the same image keeps the GA Xcodes."""
    status, reason = _rollout_readiness(listing, rollout_states)
    return status == 'ready', reason


def _readme_rows(runner_images: Optional[Mapping[str, Any]]) -> Optional[List[Dict[str, Any]]]:
    if not runner_images or runner_images.get('status') not in (None, 'ok'):
        return None
    rows = runner_images.get('rows')
    if rows is None:
        return None
    return [row if isinstance(row, dict) else row.to_json() for row in rows]


def _ambiguous_rollout_reason(label: str) -> str:
    return 'the runner images README lists %s twice, so its rollout state is ambiguous; Xcode change waits' % markdown_code(label)


def _readme_lists_label(rows: Optional[List[Dict[str, Any]]], label: str) -> bool:
    return any(label in row.get('labels', []) for row in rows or [])


def _usable_listing(listings: Mapping[str, Any], label: str) -> Optional[Mapping[str, Any]]:
    listing = listings.get(label)
    if listing is None or listing.get('status') != 'ok':
        return None
    return listing


def _missing_listing_problem(listings: Mapping[str, Any], label: str) -> SourceProblem:
    listing = listings.get(label)
    detail = (listing or {}).get('error') or 'no software list was read for %s' % label
    return SourceProblem(key='source:macos-runner-image:%s' % label, source='macos-runner-image:%s' % label,
                         message=detail, family=FAMILY)


def _ga_versions_on_each_image(listings: Mapping[str, Any]) -> str:
    parts = []
    for label in sorted(listings):
        listing = listings[label]
        if listing.get('status') != 'ok':
            continue
        versions = sorted(ga_xcode_versions(listing), key=numeric_key)
        parts.append('%s has GA %s' % (markdown_code(label), ', '.join(versions) if versions else 'none'))
    return '; '.join(parts)


def _prerelease_apps_of(listings: Mapping[str, Any], wanted: str) -> List[str]:
    found = []
    for label in sorted(listings):
        listing = listings[label]
        if listing.get('status') != 'ok':
            continue
        for app in listing.get('xcode_apps', []):
            if not app.get('version') or major_minor(app['version']) != wanted:
                continue
            if not _is_ga_xcode_app(app):
                found.append('%s on %s' % (markdown_code(app['folder']), markdown_code(label)))
    return found


def _apple_label_changes(pinned: PinnedVersions, old_label: str, new_label: str, source: str) -> List[SafeChange]:
    changes = []
    for file, line, job_id in pinned.apple_label.occurrences:
        changes.append(SafeChange(
            family=FAMILY, kind='replace-runner-label', file=file, line=line, old=old_label, new=new_label,
            inserted_lines=[], pin='apple-label:%s:%s' % (file, job_id),
            description='Run the Apple job `%s` of %s on `%s`' % (job_id, file, new_label), source=source))
    return changes


def _is_pre_release_xcode_app(app: Mapping[str, Any]) -> bool:
    return not GA_XCODE_APP_NAME.match(app.get('folder') or '') or 'beta' in str(app.get('license_type') or '').lower()


def list_ga_ios_runtime_versions_that_can_run_the_tests(listing: Mapping[str, Any]) -> List[str]:
    """A leg names its runtime by version, so a caller that names one needs the versions that ios.ps1 can run the tests on."""
    return [version for version in list_ga_ios_runtime_versions(listing)
            if can_a_runtime_found_by_ios_script_run_the_tests(listing, version)]


def list_ga_ios_runtime_versions(listing: Mapping[str, Any]) -> List[str]:
    """Full versions, as listed, of the available iOS runtimes that are not a beta's.

    From iOS 26 on a runtime has its Xcode's number, so a number only a pre-release Xcode has, or a major above every GA Xcode's,
    marks a beta's runtime. Runtimes with no Xcode of their number stay: Xcode 16.4 installs iOS 18.6.
    """
    ga_apps = [app for app in listing.get('xcode_apps', []) if _is_ga_xcode_app(app) and app.get('version')]
    ga_numbers = {major_minor(app['version']) for app in ga_apps}
    newest_ga_xcode_major = max((major(app['version']) for app in ga_apps), default=None)
    ga_full_versions = {app['version'] for app in ga_apps}
    pre_release_apps = [app for app in listing.get('xcode_apps', []) if _is_pre_release_xcode_app(app) and app.get('version')]
    pre_release_numbers = {major_minor(app['version']) for app in pre_release_apps} - ga_numbers
    # A GA Xcode x.y does not vouch for the runtime of a pre-release x.y.z next to it.
    pre_release_full_versions = {app['version'] for app in pre_release_apps if len(app['version'].split('.')) > 2} - ga_full_versions

    def is_beta_runtime(version: str) -> bool:
        is_above_every_ga_xcode = (newest_ga_xcode_major is not None and major(version) >= FIRST_IOS_MAJOR_NUMBERED_LIKE_ITS_XCODE
                                   and major(version) > newest_ga_xcode_major)
        return (is_above_every_ga_xcode or major_minor(version) in pre_release_numbers
                or version in pre_release_full_versions)

    return [runtime['version'] for runtime in listing.get('runtimes', [])
            if runtime.get('platform') == 'iOS' and runtime.get('available') and runtime.get('version')
            and not is_beta_runtime(runtime['version'])]


def _plan_old_ios_major_leg(pinned: PinnedVersions, old_label: str, listing: Mapping[str, Any], highest_ga_xcode: str,
                            major_the_target_runs: int, notes: List[str]) -> Optional[SafeChange]:
    """The old label keeps its newest iOS major covered by an iOS leg, because the main Apple jobs leave it.

    A major the target label runs itself needs no leg, so only majors below it count.
    """
    from . import line_editor

    ios_versions = list_ga_ios_runtime_versions(listing)
    if not ios_versions:
        notes.append('%s lists no GA iOS simulator runtime, so no iOS leg was added for it.' % markdown_code(old_label))
        return None
    ios_versions = [version for version in ios_versions if major(version) < major_the_target_runs]
    if not ios_versions:
        return None
    old_major = max(major(version) for version in ios_versions)
    # A leg named by identifier or name has no major to compare, so it never counts as covering the old major;
    # the patch then adds a numbered leg beside it.
    if any(is_dotted_number(leg.ios_version) and major(leg.ios_version) == old_major for leg in pinned.ios_legs):
        return None
    runnable_versions = set(list_ga_ios_runtime_versions_that_can_run_the_tests(listing))
    runnable_versions_of_old_major = [version for version in ios_versions if major(version) == old_major and version in runnable_versions]
    if not runnable_versions_of_old_major:
        notes.append('%s lists no GA iOS %d simulator runtime that has an iPhone with one built-in screen, which the status bar '
                     'tests need, so no iOS %d leg was added for it.' % (markdown_code(old_label), old_major, old_major))
        return None
    # Exactly as listed: ios.ps1 matches the version string, so '26.4.1' must not become '26.4'.
    newest_of_old_major = max(runnable_versions_of_old_major, key=numeric_key)
    lines = line_editor.ios_leg_lines(pinned.ios_dash_prefix, newest_of_old_major, old_label, highest_ga_xcode)
    return SafeChange(
        family=FAMILY, kind='insert-ios-leg', file=DEVICE_TESTS_FILE, line=pinned.ios_include_line, old=None,
        new=newest_of_old_major, inserted_lines=lines, pin='ios-leg:%d' % old_major,
        description='Keep an iOS %s leg on `%s`, whose runtime stays installed there' % (newest_of_old_major, old_label),
        source='macos-runner-image:%s' % old_label)


# The label boundary includes "-" so that xcode-27 never matches inside xcode-27-arm64.
def _checks_to_rename(required_checks: List[str], old_label: str, new_label: str) -> List[Tuple[str, str]]:
    bounded = re.compile(r'(?<![\w.-])%s(?![\w.-])' % re.escape(old_label))
    return [(check, bounded.sub(new_label, check)) for check in required_checks if bounded.search(check)]


def _label_switch_steps(old_label: str, new_label: str, renames: List[Tuple[str, str]], rules_readable: bool) -> List[str]:
    patch_name = 'xcode-label.patch'
    if renames:
        replacements = ', and '.join('%s with %s' % (markdown_code(old), markdown_code(new)) for old, new in renames)
        rename_step = ('Right before merging, a repo admin replaces these required checks in the `main` ruleset: %s. '
                       'Until the change is on `main`, other pull requests report only the old names.' % replacements)
    elif rules_readable:
        rename_step = ('No required check is named after %s, so the `main` ruleset needs no change.'
                       % markdown_code(old_label))
    else:
        rename_step = ('The bot could not read the `main` ruleset. Right before merging, a repo admin replaces every '
                       'required check named after %s with the same name for %s.'
                       % (markdown_code(old_label), markdown_code(new_label)))
    return [
        'Save the patch below as `%s`. On a new branch from `main`, run `git apply %s` (if `main` moved, '
        '`git apply -3 %s`), then commit, push and open a pull request.' % (patch_name, patch_name, patch_name),
        "Wait for its CI. The checks named after %s won't report, so GitHub lists them as expected."
        % markdown_code(old_label),
        rename_step,
        "Another maintainer approves the pull request (its author can't), and it merges.",
    ]


def _convert_to_workload_set(band: str, entry: Mapping[str, Any], now: datetime) -> WorkloadSet:
    is_read = entry.get('status') == 'ok'
    return WorkloadSet(
        version=entry['set_version'], band=band,
        # An unreadable entry has no usable publish date, and the choice skips it before it looks at the date.
        published=parse_utc(entry['published']) if is_read else now,
        is_listed=bool(entry.get('listed')),
        ios_xcode=(entry.get('ios') or {}).get('xcode'), maccatalyst_xcode=(entry.get('maccatalyst') or {}).get('xcode'))


def _read_workload_sets(required_xcode: Mapping[str, Any], now: datetime) -> List[WorkloadSet]:
    return [_convert_to_workload_set(band, entry, now)
            for band, result in (required_xcode.get('bands') or {}).items() for entry in result.get('sets') or []]


def _create_pair_change(pinned: PinnedVersions, build: BuildPins, target: WorkloadSet, source_label: str,
                 source_listing: Mapping[str, Any]) -> Optional[SafeChange]:
    """None when the build already holds this set with this Xcode."""
    set_value = pinned.shared_env[build.workload_set_key]
    xcode_value = pinned.shared_env[build.xcode_key]
    if (set_value.value, xcode_value.value) == (target.version, target.xcode):
        return None
    return SafeChange(
        family=FAMILY, kind='set-workload-set-and-xcode', file=SHARED_ENV_FILE, line=set_value.line,
        old=format_workload_set_with_xcode(set_value.value, xcode_value.value), new=format_workload_set_with_xcode(target.version, target.xcode), inserted_lines=[],
        pin='env:%s' % build.workload_set_key,
        description='Use workload set %s with Xcode %s for the %s build' % (target.version, target.xcode, build.name),
        source='workload-sets:%s+macos-runner-image:%s@%s' % (
            target.version, source_label, (source_listing.get('image') or {}).get('version') or 'unknown'))


def _why_an_xcode_change_waits(apple_label: str, apple_image_name: str, duplicated_labels: Set[str], apple_rollout: str,
                               readme_rows: Optional[List[Dict[str, Any]]]) -> Optional[str]:
    if apple_label in duplicated_labels:
        return _ambiguous_rollout_reason(apple_label)
    if apple_rollout == 'ready':
        return None
    if apple_rollout == 'unknown':
        if readme_rows is None:
            return 'the runner images README could not be read; Xcode change waits'
        return 'the rollout state of %s is unknown; Xcode change waits' % markdown_code(apple_image_name)
    return 'rollout of %s in progress; Xcode change waits' % markdown_code(apple_image_name)


def _describe_the_skipped_set(build: BuildPins, skipped: SkippedSet, pinned_xcode: str, listings: Mapping[str, Any],
                                  apple_label: str) -> str:
    workload_set = skipped.workload_set
    name = markdown_code(workload_set.version)
    if skipped.reason == SKIP_XCODE_NOT_GA:
        xcode = workload_set.xcode
        if major(xcode) > _read_label_number(apple_label):
            return ("The newer set %s needs Xcode %s, which %s doesn't have. The %s can only take it once the Apple label moves to %s."
                    % (name, xcode, markdown_code(apple_label), build.name, markdown_code('xcode-%d' % major(xcode))))
        return ("The newer set %s needs Xcode %s, which %s doesn't have as a GA release.%s The %s moves to it when a GA Xcode %s is on the image."
                % (name, xcode, markdown_code(apple_label), _prerelease_suffix(listings, xcode), build.name, xcode))
    if skipped.reason == SKIP_IOS_AND_MACCATALYST_DIFFER:
        return ('The newer set %s needs Xcode %s for iOS but %s for Mac Catalyst, and one value drives both, so the bot skips it.'
                % (name, workload_set.ios_xcode, workload_set.maccatalyst_xcode))
    if skipped.reason == SKIP_UNREADABLE:
        return 'The newer set %s could not be read, so the bot skips it.' % name
    return ('The newer set %s needs Xcode %s, older than the pinned %s, and was published less than 24 hours ago; '
            'the bot waits in case it is replaced.' % (name, workload_set.xcode, pinned_xcode))


def _describe_the_choice(build: BuildPins, choice: SetChoice, pinned: PinnedVersions, listings: Mapping[str, Any],
                           apple_label: str) -> Optional[str]:
    pinned_set = pinned.shared_env[build.workload_set_key].value
    pinned_xcode = pinned.shared_env[build.xcode_key].value
    if choice.chosen is None:
        return None
    is_staying = choice.chosen.version == pinned_set and choice.chosen.xcode == pinned_xcode
    sentences = ['The %s stays on workload set %s with Xcode %s.' % (build.name, markdown_code(pinned_set), pinned_xcode)] if is_staying else []
    for skipped in choice.skipped:
        if skipped.reason in REASONS_WORTH_A_NOTE and numeric_key(skipped.workload_set.version) > numeric_key(choice.chosen.version):
            sentences.append(_describe_the_skipped_set(build, skipped, pinned_xcode, listings, apple_label))
    return ' '.join(sentences) if len(sentences) > (1 if is_staying else 0) else None


def _describe_a_build_left_alone(build: BuildPins, choice: SetChoice, pinned_set: str) -> str:
    reasons = {
        LEFT_ALONE_PIN_IS_NOT_A_GA_SET: 'is not a GA workload set version, so the bot leaves it to a person',
        LEFT_ALONE_PIN_IS_NOT_IN_THE_SETS: 'is not among the workload sets the bot read, so the bot leaves it alone',
        LEFT_ALONE_PIN_IS_UNREADABLE: 'could not be read, so the bot leaves it alone',
    }
    return 'The %s workload set %s %s.' % (build.name, markdown_code(pinned_set), reasons[choice.left_alone_reason])


def _describe_the_scope_of_a_missing_build(build: BuildPins, pinned_set: str) -> str:
    if build is LIBRARY_BUILD:
        return 'library: band %s from %s up' % (parse_workload_set_band(pinned_set), markdown_code(pinned_set))
    return '%s: from %s up' % (build.name, markdown_code(pinned_set))


def _report_builds_without_a_usable_set(missing: List[Tuple[BuildPins, str, str, SetChoice]], apple_label: str,
                                            listings: Mapping[str, Any]) -> List[ThingToCheck]:
    things = []
    for xcode in sorted({xcode for _, _, xcode, _ in missing}, key=numeric_key):
        builds = [(build, pinned_set, choice) for build, pinned_set, pinned_xcode, choice in missing if pinned_xcode == xcode]
        needed_xcodes = sorted({skipped.workload_set.xcode for _, _, choice in builds for skipped in choice.skipped
                                if skipped.reason == SKIP_XCODE_NOT_GA}, key=numeric_key)
        things.append(ThingToCheck(
            key='xcode-missing-on-image:%s:%s' % (apple_label, xcode),
            text="CI can't build for iOS on %s: Xcode %s, which the %s pin%s, is gone from the image, and no workload set they could "
                 'use needs an Xcode the image has as a GA release (%s). %s.%s The bot moves the pins as soon as one fits. '
                 'Until then the Apple jobs fail at Set Xcode Version.' % (
                     markdown_code(apple_label), xcode, ' and the '.join(build.name for build, _, _ in builds),
                     's' if len(builds) == 1 else '',
                     '; '.join(_describe_the_scope_of_a_missing_build(build, pinned_set) for build, pinned_set, _ in builds),
                     _ga_versions_on_each_image(listings), ''.join(_prerelease_suffix(listings, needed) for needed in needed_xcodes))))
    return things


def plan_xcode_changes(pinned: PinnedVersions, required_xcode: Mapping[str, Any], listings: Mapping[str, Any],
                       runner_images: Optional[Mapping[str, Any]], branch_rules: Optional[Mapping[str, Any]],
                       now: datetime) -> FamilyPlan:
    plan = FamilyPlan(family=FAMILY)
    apple_label = pinned.apple_label.label

    if not required_xcode or required_xcode.get('status') != 'ok':
        message = (required_xcode or {}).get('error') or 'the workload sets were not read'
        plan.source_problems.append(
            SourceProblem(key='source:workload-sets', source='workload-sets', message=message, family=FAMILY))
        return plan
    if runner_images and runner_images.get('rollout_states_error'):
        plan.source_problems.append(SourceProblem(
            key='source:runner-rollout-states', source='runner-rollout-states',
            message=str(runner_images['rollout_states_error']), family=FAMILY))
        return plan
    apple_listing = _usable_listing(listings, apple_label)
    if apple_listing is None:
        plan.source_problems.append(_missing_listing_problem(listings, apple_label))
        return plan

    rollout_states = (runner_images or {}).get('rollout_states') or {}
    readme_rows = _readme_rows(runner_images)
    apple_ga = ga_xcode_versions(apple_listing)
    apple_rollout, _ = _rollout_readiness(apple_listing, rollout_states)
    apple_image_name = (apple_listing.get('image') or {}).get('name') or apple_label
    duplicated_labels = set((runner_images or {}).get('duplicate_labels') or [])

    workload_sets = _read_workload_sets(required_xcode, now)
    choose_set_for = {LIBRARY_BUILD: choose_library_set, SAMPLE_BUILD: choose_sample_set}
    choices = {build: choose_set_for[build](workload_sets, pinned.shared_env[build.workload_set_key].value, apple_ga, now)
               for build in BUILDS}

    waiting_reasons: List[str] = []
    missing: List[Tuple[BuildPins, str, str, SetChoice]] = []
    changes: List[SafeChange] = []
    for build in BUILDS:
        choice = choices[build]
        pinned_set = pinned.shared_env[build.workload_set_key].value
        pinned_xcode = pinned.shared_env[build.xcode_key].value
        if choice.kind == LEFT_ALONE:
            plan.notes.append(_describe_a_build_left_alone(build, choice, pinned_set))
        elif choice.kind == NO_USABLE_SET:
            missing.append((build, pinned_set, pinned_xcode, choice))
        else:
            note = _describe_the_choice(build, choice, pinned, listings, apple_label)
            if note is not None:
                plan.notes.append(note)
            change = _create_pair_change(pinned, build, choice.chosen, apple_label, apple_listing)
            if change is None:
                continue
            reason = (_why_an_xcode_change_waits(apple_label, apple_image_name, duplicated_labels, apple_rollout, readme_rows)
                      if choice.chosen.xcode != pinned_xcode else None)
            if reason is None:
                changes.append(change)
            else:
                waiting_reasons.append(reason)

    for reason in sorted(set(waiting_reasons), key=waiting_reasons.index):
        plan.deferred.append(reason)
        plan.notes.append(reason[0].upper() + reason[1:] + '.')
    if (apple_rollout == 'unknown' and waiting_reasons and readme_rows is not None
            and apple_label not in duplicated_labels):
        _add_thing_once(plan, _rollout_state_unknown_thing(apple_image_name))

    is_moving_to_a_new_label = _plan_label_move_for_a_person(
        plan, pinned, workload_sets, choices[SAMPLE_BUILD], listings, readme_rows, duplicated_labels, rollout_states, branch_rules, now)
    if not is_moving_to_a_new_label:
        for thing in _report_builds_without_a_usable_set(missing, apple_label, listings):
            _add_thing_once(plan, thing)
    plan.safe_changes.extend(changes)
    return plan


def _add_once(texts: List[str], text: str) -> None:
    if text not in texts:
        texts.append(text)


def _add_thing_once(plan: FamilyPlan, thing: ThingToCheck) -> None:
    """The same item can come from two places, and an issue item key may appear only once."""
    if thing.key not in [existing.key for existing in plan.things_to_check]:
        plan.things_to_check.append(thing)


def _rollout_state_unknown_thing(image_name: str) -> ThingToCheck:
    return ThingToCheck(
        key='rollout-state-unknown:%s' % image_name,
        text='The rollout state of %s could not be read, so Xcode changes wait until it can.' % markdown_code(image_name))


def _prerelease_suffix(listings: Mapping[str, Any], required: str) -> str:
    prerelease = _prerelease_apps_of(listings, required)
    return ' Seen only as a beta or release candidate: %s.' % ', '.join(prerelease) if prerelease else ''


def _read_label_number(label: str) -> int:
    return int(label.rsplit('-', 1)[1])


def _plan_label_move_for_a_person(plan: FamilyPlan, pinned: PinnedVersions, workload_sets: List[WorkloadSet],
                                  sample_choice_here: SetChoice, listings: Mapping[str, Any],
                                  readme_rows: Optional[List[Dict[str, Any]]], duplicated_labels: Set[str],
                                  rollout_states: Mapping[str, Any], branch_rules: Optional[Mapping[str, Any]],
                                  now: datetime) -> bool:
    apple_label = pinned.apple_label.label
    usable_sets = [workload_set for workload_set in workload_sets
                   if workload_set.is_listed and workload_set.xcode is not None and is_dotted_number(workload_set.version)]
    if not usable_sets:
        return False
    newest_xcode = max(usable_sets, key=lambda workload_set: numeric_key(workload_set.version)).xcode
    target = 'xcode-%d' % major(newest_xcode)
    if not APPLE_LABEL_PATTERN.fullmatch(apple_label) or _read_label_number(target) <= _read_label_number(apple_label):
        return False
    if target in duplicated_labels:
        reason = _ambiguous_rollout_reason(target)
        _add_once(plan.deferred, reason)
        _add_once(plan.notes, reason[0].upper() + reason[1:] + '.')
        return False
    target_listing = _usable_listing(listings, target)
    if not _readme_lists_label(readme_rows, target) or target_listing is None:
        return False
    target_ga = ga_xcode_versions(target_listing)

    sample_pinned_set = pinned.shared_env[SAMPLE_BUILD.workload_set_key].value
    sample_choice = choose_sample_set(workload_sets, sample_pinned_set, target_ga, now)
    if sample_choice.chosen is None:
        return False
    if sample_choice_here.chosen is not None and numeric_key(sample_choice.chosen.version) <= numeric_key(sample_choice_here.chosen.version):
        return False

    library_pinned_set = pinned.shared_env[LIBRARY_BUILD.workload_set_key].value
    library_choice = choose_library_set(workload_sets, library_pinned_set, target_ga, now)
    if library_choice.chosen is None:
        plan.things_to_check.append(ThingToCheck(
            key='xcode-label-cannot-host-both:%s:%s' % (apple_label, target),
            text="The Apple jobs can't move to %s, where the sample could use workload set %s: no workload set of the library's "
                 'band %s from %s up needs an Xcode that %s has as a GA release, and one label drives both builds.' % (
                     markdown_code(target), markdown_code(sample_choice.chosen.version), parse_workload_set_band(library_pinned_set),
                     markdown_code(library_pinned_set), markdown_code(target))))
        return False
    target_rollout, _ = _rollout_readiness(target_listing, rollout_states)
    if target_rollout != 'ready':
        image_name = (target_listing.get('image') or {}).get('name') or target
        reason = 'rollout of %s in progress; the move to it waits' % markdown_code(image_name)
        if target_rollout == 'unknown':
            reason = 'the rollout state of %s is unknown; the move to it waits' % markdown_code(image_name)
            _add_thing_once(plan, _rollout_state_unknown_thing(image_name))
        plan.deferred.append(reason)
        plan.notes.append(reason[0].upper() + reason[1:] + '.')
        return False

    source = 'workload-sets+macos-runner-image:%s' % target
    changes = [change for change in (
        _create_pair_change(pinned, LIBRARY_BUILD, library_choice.chosen, target, target_listing),
        _create_pair_change(pinned, SAMPLE_BUILD, sample_choice.chosen, target, target_listing)) if change is not None]
    changes.extend(_apple_label_changes(pinned, apple_label, target, source))
    apple_listing = listings[apple_label]
    highest_ga = max(ga_xcode_versions(apple_listing), key=numeric_key, default=None)
    old_ios_leg_notes: List[str] = []
    if highest_ga is not None:
        major_the_target_runs = max(major(version) for version in target_ga)
        leg = _plan_old_ios_major_leg(pinned, apple_label, apple_listing, highest_ga, major_the_target_runs, old_ios_leg_notes)
        if leg is not None:
            changes.append(leg)
    plan.notes.extend(old_ios_leg_notes)

    rules = branch_rules or {}
    rules_readable = rules.get('status') in (None, 'ok') and rules.get('required_checks') is not None
    renames = _checks_to_rename(rules.get('required_checks') or [], apple_label, target) if rules_readable else []
    library_moves = any(change.pin == 'env:%s' % LIBRARY_BUILD.workload_set_key for change in changes)
    key = 'xcode-label:%s:%s' % (apple_label, target)
    plan.changes_for_a_person.append(ChangeForAPerson(
        key=key,
        title='Move the Apple jobs from %s to %s' % (markdown_code(apple_label), markdown_code(target)),
        # The person applies this patch from the issue, so a leg it leaves out must be said there, not only in the run summary.
        why="Workload set %s needs Xcode %s, which only %s has as a GA release. The bot doesn't make this change itself: "
            'required checks are named after the label.%s%s' % (
                markdown_code(sample_choice.chosen.version), sample_choice.chosen.xcode, markdown_code(target),
                (' The patch also moves the library to workload set %s with Xcode %s.'
                 % (markdown_code(library_choice.chosen.version), library_choice.chosen.xcode)) if library_moves else '',
                ''.join(' ' + note for note in old_ios_leg_notes)),
        steps=_label_switch_steps(apple_label, target, renames, rules_readable),
        changes=changes,
        patch_file='patches/%s.patch' % key.replace(':', '_')))
    return True

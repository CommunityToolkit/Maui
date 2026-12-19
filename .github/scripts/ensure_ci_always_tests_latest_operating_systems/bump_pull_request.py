"""Reads the bot's own pull requests, so a night's plan knows what is open, what a person touched and what was rejected."""
from __future__ import annotations

import re
from typing import Any, Dict, List, Optional, Tuple

from . import android_levels, markers, runner_labels, xcode_changes
from .data_types import PULL_REQUEST_CHANGE_KINDS, AndroidLeg, PinnedVersions, SafeChange, ThingToCheck
from .errors import GitHubApiError
from .line_editor import android_leg_lines
from .markdown_text import markdown_code
from .pinned_versions import BUILDS, is_a_newer_label_of_the_same_family
from .version_numbers import parse_android_level, parse_workload_set_with_xcode

SOURCE_KEY = 'source:bump-pull-request'
CHECKS_FAILED_KEY_PREFIX = 'pull-request-checks-failed:'
_ANDROID_FILE = markers.PIN_FILES[1]
_SHARED_ENV_FILE = markers.PIN_FILES[0]
_CARRIED_SOURCE = 'carried-forward-from-the-open-pull-request'
_ANDROID_LEVEL_KINDS = ('replace-api-level', 'insert-android-leg')
_ANDROID_REMOVAL_KIND = 'remove-android-leg'
_WORKLOAD_SET_AND_XCODE_KINDS = ('set-workload-set-and-xcode',)

_READ_CHECKS_QUERY = """
query ReadBumpPullRequestChecks($owner: String!, $name: String!, $number: Int!) {
  repository(owner: $owner, name: $name) {
    pullRequest(number: $number) {
      commits(last: 1) {
        nodes { commit { oid statusCheckRollup { state } } }
      }
    }
  }
}
"""


def read_bump_pull_request_state(github: Any, base: str, bot_branch: str) -> Dict[str, Any]:
    """On any API failure the state is an error and the caller leaves the pull request alone: nothing is known about it."""
    try:
        return _read_state(github, base, bot_branch)
    except GitHubApiError as error:
        return _error_state('could not read the bump pull requests: %s' % error)


def _error_state(message: str) -> Dict[str, Any]:
    return {'status': 'error', 'error': message, 'open': None, 'rejected': [], 'things_to_check': []}


def _read_state(github: Any, base: str, bot_branch: str) -> Dict[str, Any]:
    owner = github.repo.split('/')[0]
    head_filter = '%s:%s' % (owner, bot_branch)
    open_pulls = github.paginate('/repos/%s/pulls' % github.repo,
                                 {'state': 'open', 'head': head_filter, 'base': base, 'per_page': 100})
    if len(open_pulls) > 1:
        numbers = sorted(pull['number'] for pull in open_pulls)
        if len(numbers) == 2:
            return _error_state('two open bump PRs: #%d and #%d; close one' % (numbers[0], numbers[1]))
        return _error_state('several open bump PRs (%s); close all but one' % ', '.join('#%d' % n for n in numbers))
    closed_pulls = github.paginate('/repos/%s/pulls' % github.repo,
                                   {'state': 'closed', 'head': head_filter, 'base': base, 'per_page': 100})
    open_state: Optional[Dict[str, Any]] = None
    things_to_check: List[ThingToCheck] = []
    if open_pulls:
        open_state, things_to_check = _read_open_pull_request(github, open_pulls[0])
    return {'status': 'ok', 'open': open_state,
            'rejected': _find_rejected_changes(open_pulls, closed_pulls),
            'things_to_check': [thing.to_json() for thing in things_to_check]}


def _read_open_pull_request(github: Any, pull: Dict[str, Any]) -> Tuple[Dict[str, Any], List[ThingToCheck]]:
    number = pull['number']
    author = (pull.get('user') or {}).get('login')
    head_sha = pull['head']['sha']
    commits = github.paginate('/repos/%s/pulls/%d/commits' % (github.repo, number))
    person_commits = [_describe_commit(commit) for commit in commits if not _is_bot_commit(commit, author)]
    checks_failed = _read_checks_failed(github, number, head_sha)
    change_list = markers.read_change_list(pull.get('body'))
    state = {'number': number, 'author': author, 'head_sha': head_sha,
             'change_list': change_list if change_list is not None else [],
             'person_commits': person_commits, 'checks_failed': checks_failed}
    things: List[ThingToCheck] = []
    if person_commits:
        first = person_commits[0]
        things.append(ThingToCheck(
            key='pull-request-has-a-person-commit:%d' % number,
            text=('#%d has commit %s by %s (%s), which the bot didn\'t make, so it no longer updates #%d. '
                  'Close #%d and run the workflow with `reopen-rejected` for a fresh PR, or merge it yourself.') % (
                      number, markdown_code(first['sha'][:7]), markdown_code(first['login']),
                      markdown_code(first['subject']), number, number)))
    if checks_failed:
        things.append(ThingToCheck(
            key='%s%d' % (CHECKS_FAILED_KEY_PREFIX, number),
            text=('The checks on #%d failed, so it can\'t auto-merge. Fix the cause on the base branch and the bot '
                  'rebuilds #%d when it moves, or close #%d to skip these versions until a run with `reopen-rejected`.') % (number, number, number)))
    return state, things


def _is_bot_commit(commit: Dict[str, Any], pull_request_author: Optional[str]) -> bool:
    """The trailer alone can be typed by anyone, so the commit's author must also be the account that opened the PR."""
    if len(commit.get('parents') or []) > 1:
        return False
    message = (commit.get('commit') or {}).get('message') or ''
    has_trailer = markers.COMMIT_TRAILER in [line.strip() for line in message.splitlines()]
    login = (commit.get('author') or {}).get('login')
    return has_trailer and login is not None and login == pull_request_author


def _describe_commit(commit: Dict[str, Any]) -> Dict[str, str]:
    message = (commit.get('commit') or {}).get('message') or ''
    lines = message.splitlines()
    return {'sha': commit.get('sha') or '',
            'login': (commit.get('author') or {}).get('login') or ((commit.get('commit') or {}).get('author') or {}).get('name') or 'unknown',
            'subject': lines[0] if lines else ''}


def _read_checks_failed(github: Any, number: int, head_sha: str) -> bool:
    owner, name = github.repo.split('/', 1)
    data = github.graphql(_READ_CHECKS_QUERY, {'owner': owner, 'name': name, 'number': number})
    pull = ((data.get('repository') or {}).get('pullRequest')) or {}
    nodes = (pull.get('commits') or {}).get('nodes') or []
    if not nodes:
        return False
    commit = nodes[-1].get('commit') or {}
    if commit.get('oid') not in (None, head_sha):
        return False
    state = (commit.get('statusCheckRollup') or {}).get('state')
    return state in ('FAILURE', 'ERROR')


def _find_rejected_changes(open_pulls: List[Dict[str, Any]], closed_pulls: List[Dict[str, Any]]) -> List[Dict[str, Any]]:
    bump_pulls = [pull for pull in open_pulls + closed_pulls if markers.has_marker(pull.get('body'), markers.PULL_REQUEST_MARKER)]
    pairs_listed_by: Dict[Tuple[str, str], List[int]] = {}
    for pull in bump_pulls:
        for pair in _change_pairs(pull):
            pairs_listed_by.setdefault(pair, []).append(pull['number'])
    rejected: Dict[Tuple[str, str], int] = {}
    for pull in bump_pulls:
        if not _is_closed_by_a_person(pull):
            continue
        for pair in _change_pairs(pull):
            reopened_later = any(number > pull['number'] for number in pairs_listed_by[pair])
            if not reopened_later:
                rejected[pair] = max(rejected.get(pair, 0), pull['number'])
    return [{'pin': pin, 'new': new, 'pull_request': number}
            for (pin, new), number in sorted(rejected.items(), key=lambda item: (item[1], item[0]))]


def _is_closed_by_a_person(pull: Dict[str, Any]) -> bool:
    body = pull.get('body') or ''
    return (pull.get('state') == 'closed' and not pull.get('merged_at')
            and markers.CLOSED_BY_BOT_MARKER not in body)


def _change_pairs(pull: Dict[str, Any]) -> List[Tuple[str, str]]:
    changes = markers.read_change_list(pull.get('body')) or []
    return [(str(change.get('pin', '')),
             android_levels.rejection_value_of(change.get('kind'), change.get('old'), str(change.get('new', ''))))
            for change in changes if change.get('pin')]


def rebuild_change(pinned: PinnedVersions, change: Dict[str, Any]) -> Optional[SafeChange]:
    """The open PR's change is re-placed on today's main, or dropped when it no longer applies."""
    kind = change.get('kind')
    pin = change.get('pin') or ''
    new = change.get('new')
    if not isinstance(pin, str) or not isinstance(new, str) or not new:
        return None
    old = change.get('old') or None
    inserted_lines = list(change.get('inserted_lines') or [])
    if kind in _ANDROID_LEVEL_KINDS and not _parse_as_android_levels(new, old):
        return None
    if kind == _ANDROID_REMOVAL_KIND and (old is None or new != android_levels.REMOVED_LEG_NEW_VALUE
                                          or not _parse_as_android_levels(old)):
        return None
    if kind in _WORKLOAD_SET_AND_XCODE_KINDS and not _is_workload_set_with_xcode_text(new, old):
        return None
    family_and_rebuilder = _FAMILY_AND_REBUILDER_OF_KIND.get(kind) if kind in PULL_REQUEST_CHANGE_KINDS else None
    if family_and_rebuilder is None or change.get('file') not in markers.PIN_FILES:
        return None
    family, rebuild = family_and_rebuilder
    if change.get('family') != family:
        return None
    return rebuild(pinned, change, pin, old, new, inserted_lines)


def _is_workload_set_with_xcode_text(new: str, old: Optional[str]) -> bool:
    """The body is editable by a person, and a pair is only carried when both of its values are present and well formed."""
    return old is not None and parse_workload_set_with_xcode(new) is not None and parse_workload_set_with_xcode(old) is not None


def _parse_as_android_levels(*texts: Optional[str]) -> bool:
    """The change list comes out of a pull request body that a person could have edited."""
    try:
        for text in texts:
            if text:
                parse_android_level(text)
    except ValueError:
        return False
    return True


def _carried(change: Dict[str, Any], line: int, old: Optional[str], new: str, inserted_lines: List[str],
             pin: str, description: str) -> SafeChange:
    return SafeChange(family=change.get('family') or '', kind=change['kind'], file=change['file'], line=line,
                      old=old, new=new, inserted_lines=inserted_lines, pin=pin, description=description,
                      source=_CARRIED_SOURCE)


def _rebuild_workload_set_and_xcode(pinned: PinnedVersions, change: Dict[str, Any], pin: str, old: Optional[str], new: str,
                                    inserted_lines: List[str]) -> Optional[SafeChange]:
    """Carried only while main still holds both old values, so a pair is never half applied."""
    key = pin.split(':', 1)[1] if pin.startswith('env:') else ''
    build = next((build for build in BUILDS if build.workload_set_key == key), None)
    if build is None or change['file'] != _SHARED_ENV_FILE:
        return None
    current_set = pinned.shared_env[build.workload_set_key]
    current_xcode = pinned.shared_env[build.xcode_key]
    if (current_set.value, current_xcode.value) != parse_workload_set_with_xcode(old):
        return None
    new_set, new_xcode = parse_workload_set_with_xcode(new)
    return _carried(change, current_set.line, old, new, [], pin,
                    'Use workload set %s with Xcode %s for the %s build' % (new_set, new_xcode, build.name))


def parse_android_pin(pin: str) -> Optional[Tuple[str, int]]:
    if not pin.startswith('android-leg:'):
        return None
    target, _, major_text = pin[len('android-leg:'):].rpartition(':')
    if not target or not re.fullmatch(r'\d+', major_text, re.ASCII):
        return None
    return target, int(major_text)


def _is_a_sixteen_kb_leg_the_four_kb_leg_replaces(other: AndroidLeg, moving_leg: AndroidLeg) -> bool:
    """The 4 KB leg may move onto the level of the 16 KB leg that the same pull request removes; the validator refuses it without the removal."""
    return other.target == android_levels.SIXTEEN_KB_TARGET and moving_leg.target == android_levels.FOUR_KB_TARGET


def _rebuild_api_level(pinned: PinnedVersions, change: Dict[str, Any], pin: str, old: Optional[str], new: str,
                       inserted_lines: List[str]) -> Optional[SafeChange]:
    parsed = parse_android_pin(pin)
    if parsed is None or change['file'] != _ANDROID_FILE or old is None:
        return None
    target, major = parsed
    new_level = parse_android_level(new)
    for leg in pinned.android_legs:
        if leg.target == target and leg.level.major == major:
            if leg.level.text != old:
                return None
            if any(other is not leg and other.level == new_level and not _is_a_sixteen_kb_leg_the_four_kb_leg_replaces(other, leg)
                   for other in pinned.android_legs):
                return None
            return _carried(change, leg.api_level_line, old, new, [], pin,
                            'Move the Android leg from API %s to %s' % (old, new))
    return None


def _rebuild_android_leg_insert(pinned: PinnedVersions, change: Dict[str, Any], pin: str, old: Optional[str],
                                new: str, inserted_lines: List[str]) -> Optional[SafeChange]:
    parsed = parse_android_pin(pin)
    if parsed is None or change['file'] != _ANDROID_FILE or not inserted_lines:
        return None
    target, major = parsed
    new_level = parse_android_level(new)
    main_already_has_the_leg = any(
        (leg.level == new_level and not (leg.target == android_levels.SIXTEEN_KB_TARGET
                                         and target == android_levels.FOUR_KB_TARGET))
        or (leg.target == target and leg.level.major == major)
        for leg in pinned.android_legs)
    if main_already_has_the_leg:
        return None
    lower_legs = [leg for leg in pinned.android_legs if leg.level < new_level]
    line = max(lower_legs, key=lambda leg: leg.level).entry_end if lower_legs else pinned.android_include_line
    return _carried(change, line, None, new, android_leg_lines(pinned.android_dash_prefix, new_level.text, target), pin,
                    'Add an Android leg for API %s' % new)


def _rebuild_android_leg_removal(pinned: PinnedVersions, change: Dict[str, Any], pin: str, old: Optional[str], new: str,
                                 inserted_lines: List[str]) -> Optional[SafeChange]:
    """Carried only while main still has that 16 KB leg at the level the change was planned on."""
    parsed = parse_android_pin(pin)
    if parsed is None or change['file'] != _ANDROID_FILE or old is None:
        return None
    target, major = parsed
    if target != android_levels.SIXTEEN_KB_TARGET:
        return None
    for leg in pinned.android_legs:
        if leg.target == target and leg.level.major == major and leg.level.text == old:
            return _carried(change, leg.api_level_line, old, new, [], pin, 'Remove the 16 KB Android %s leg' % old)
    return None


def _rebuild_runner_label(pinned: PinnedVersions, change: Dict[str, Any], pin: str, old: Optional[str], new: str,
                          inserted_lines: List[str]) -> Optional[SafeChange]:
    """The change list comes from a body a person can edit, so only a rise of one job that device_tests needs is carried."""
    place = runner_labels.parse_runner_label_pin(pin)
    if place is None or place[0] != change['file'] or old is None:
        return None
    if not is_a_newer_label_of_the_same_family(old, new):
        return None
    for occurrence in pinned.ubuntu_and_windows_label_occurrences:
        if occurrence.is_movable and (occurrence.file, occurrence.job_id) == place:
            if occurrence.label != old:
                return None
            return _carried(change, occurrence.line, old, new, [], pin,
                            runner_labels.describe_runner_label_move(occurrence.job_id, old, new))
    return None


# A body a person edited could pair a kind with another family and slip past that family's freeze.
_FAMILY_AND_REBUILDER_OF_KIND = {
    'set-workload-set-and-xcode': (xcode_changes.FAMILY, _rebuild_workload_set_and_xcode),
    'replace-api-level': (android_levels.FAMILY, _rebuild_api_level),
    'insert-android-leg': (android_levels.FAMILY, _rebuild_android_leg_insert),
    'remove-android-leg': (android_levels.FAMILY, _rebuild_android_leg_removal),
    'replace-runner-label': (runner_labels.RUNNER_LABELS_FAMILY, _rebuild_runner_label),
}

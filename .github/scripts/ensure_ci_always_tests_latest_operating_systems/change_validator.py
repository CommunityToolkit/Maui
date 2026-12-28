"""Decides whether a pull request's edit of a pin file is one the bot is allowed to make on its own.

The bot checks its own plan with this, and the approval step checks the pushed commit with it again, so a hand edit or a bug in the
editor can't get approved. Only safe changes pass; Apple labels, iOS legs and anything else go to a person.
"""
from __future__ import annotations

import difflib
import itertools
import re
from typing import Dict, List, Optional, Tuple

from .data_types import AndroidLeg
from .errors import PinnedVersionsFormatError
from .markers import PIN_FILES
from .pinned_versions import (ANDROID_RUNTIME_JOB, DEFAULT_ANDROID_TARGET, DEVICE_TESTS_FILE, LIBRARY_BUILD, MOVABLE_RUNS_ON_LINE, REQUIRED_DEVICE_TESTS_JOB,
                              SHARED_ENV_FILE, SIXTEEN_KB_TARGET, WORKLOAD_SET_KEYS, XCODE_VERSION_KEYS, is_a_newer_label_of_the_same_family,
                              parse_ubuntu_or_windows_label, read_android_legs, read_coverage_levels, read_movable_runs_on_lines,
                              split_into_lines)
from .version_numbers import (GA_WORKLOAD_SET_PATTERN, feature_band, major_minor, numeric_key, parse_android_level,
                              parse_workload_set_band)

# A busy night's Android and Xcode edits plus one block per moved runs-on line; every block is still checked on its own.
MAX_CHANGED_BLOCKS = 16

_XCODE_VERSION_LINE = re.compile(r'^(%s)=[0-9]+\.[0-9]+$' % '|'.join(XCODE_VERSION_KEYS), re.ASCII)
_WORKLOAD_SET_LINE = re.compile(r'^(%s)=(%s)$' % ('|'.join(WORKLOAD_SET_KEYS), GA_WORKLOAD_SET_PATTERN), re.ASCII)
_ENV_LINE = re.compile(r'^([A-Za-z0-9_]+)=(.*)$', re.ASCII)
_SHARED_ENV_EDIT_RULE = 'only a workload set or Xcode value may change in shared.env'
_API_LEVEL_LINE = re.compile(r"^(\s+(?:-\s+)?)api-level: '(\d+(?:\.\d+)?)'$", re.ASCII)
_NEW_LEG_LEVEL_LINE = re.compile(r"^(\s+-\s+)api-level: '\d+(?:\.\d+)?'$", re.ASCII)
_NEW_LEG_TARGET_LINE = re.compile(r'^( +)target: %s$' % SIXTEEN_KB_TARGET, re.ASCII)


def _problem(path: str, line: int, reason: str) -> str:
    return '%s line %d: %s' % (path, line, reason)


def _carriage_return_of_each_line(text: str) -> List[bool]:
    raw_lines = text.split('\n')
    if raw_lines and raw_lines[-1] == '':
        raw_lines.pop()
    return [line.endswith('\r') for line in raw_lines]


def _line_ending_problems(path: str, base_text: str, head_text: str,
                          opcodes: List[Tuple[str, int, int, int, int]]) -> List[str]:
    """A file that already mixes endings could otherwise gain or lose a carriage return on one changed line."""
    base_ends = _carriage_return_of_each_line(base_text)
    head_ends = _carriage_return_of_each_line(head_text)
    problems = []
    for _, base_start, base_end, head_start, head_end in opcodes:
        paired = min(base_end - base_start, head_end - head_start)
        inserted = (head_end - head_start) - paired
        if inserted > 0:
            endings_an_insert_may_take = set(base_ends[base_start:base_end]) or {base_ends[max(base_start - 1, 0)]}
            carriage_returns_gained = sum(head_ends[head_start:head_end]) - sum(base_ends[base_start:base_end])
            mismatched = carriage_returns_gained not in {inserted * int(ending) for ending in endings_an_insert_may_take}
        else:
            mismatched = base_ends[base_start:base_start + paired] != head_ends[head_start:head_start + paired]
        if mismatched:
            problems.append(_problem(path, base_start + 1, 'a changed or inserted line has a different line ending than the line it replaces or follows'))
    return problems


def _line_ending_style(text: str) -> str:
    line_feeds = text.count('\n')
    carriage_returns = text.count('\r')
    if carriage_returns == 0:
        return 'lf' if line_feeds else 'none'
    return 'crlf' if text.count('\r\n') == line_feeds == carriage_returns else 'mixed'


def count_changed_blocks(base_text: str, head_text: str) -> int:
    return len(_changed_opcodes(split_into_lines(base_text), split_into_lines(head_text)))


def _changed_opcodes(base_lines: List[str], head_lines: List[str]) -> List[Tuple[str, int, int, int, int]]:
    matcher = difflib.SequenceMatcher(None, base_lines, head_lines, autojunk=False)
    return [opcode for opcode in matcher.get_opcodes() if opcode[0] != 'equal']


def _find_shared_env_line_problem(base_line: str, head_line: str) -> Optional[str]:
    """Both sides must hold the same key; a preview set value on either side is a person's change."""
    for pattern in (_XCODE_VERSION_LINE, _WORKLOAD_SET_LINE):
        base_match = pattern.match(base_line)
        head_match = pattern.match(head_line)
        if base_match is not None and head_match is not None:
            return None if base_match.group(1) == head_match.group(1) else 'the line changed to another key'
    if any(_is_preview_workload_set_line(line) for line in (base_line, head_line)):
        return '%s (a preview workload set is never changed by the bot)' % _SHARED_ENV_EDIT_RULE
    return '%s (a workload set is like 11.0.100 or 11.0.101.1; an Xcode is X.Y)' % _SHARED_ENV_EDIT_RULE


def _is_preview_workload_set_line(line: str) -> bool:
    key, _, value = line.partition('=')
    return key in WORKLOAD_SET_KEYS and ('-preview.' in value or '-rc.' in value)


def _read_env_values(text: str) -> Dict[str, str]:
    values: Dict[str, str] = {}
    for line in split_into_lines(text):
        match = _ENV_LINE.match(line)
        if match is not None and match.group(1) not in values:
            values[match.group(1)] = match.group(2)
    return values


def _find_workload_set_rule_problems(path: str, base_text: str, head_text: str, line_of_key: Dict[str, int]) -> List[str]:
    """The rules that need both files: a set only rises, stays in its .NET major.minor, and the library's stays in its SDK band."""
    base_values = _read_env_values(base_text)
    head_values = _read_env_values(head_text)
    problems = []
    for key in WORKLOAD_SET_KEYS:
        if key not in line_of_key:
            continue
        old, new = base_values[key], head_values[key]
        if numeric_key(new) <= numeric_key(old):
            problems.append(_problem(path, line_of_key[key], 'a workload set may only rise (%s to %s)' % (old, new)))
        elif major_minor(new) != major_minor(old):
            problems.append(_problem(path, line_of_key[key], 'a workload set may not move to another .NET major.minor (%s to %s); '
                                                             'that is a person\'s change' % (old, new)))
    library_key = LIBRARY_BUILD.workload_set_key
    if library_key in line_of_key:
        try:
            toolkit_band = feature_band(head_values['TOOLKIT_NET_VERSION'])
        except (KeyError, ValueError):
            toolkit_band = None
        if toolkit_band is None or parse_workload_set_band(head_values[library_key]) != toolkit_band:
            problems.append(_problem(path, line_of_key[library_key], 'the library workload set must stay in the SDK band of TOOLKIT_NET_VERSION'))
    return problems


def _find_runner_label_move_problem(base_line: str, head_line: str) -> Optional[str]:
    base_match = MOVABLE_RUNS_ON_LINE.fullmatch(base_line)
    head_match = MOVABLE_RUNS_ON_LINE.fullmatch(head_line)
    if base_match is None or head_match is None or base_match.group('key') != head_match.group('key') \
            or base_match.group('rest') != head_match.group('rest'):
        return 'a runs-on line may change only its label'
    base_label = base_match.group('label')
    head_label = head_match.group('label')
    parsed_head = parse_ubuntu_or_windows_label(head_label)
    if parsed_head is None:
        return '%s is not an ubuntu-NN.NN or windows-NNNN label' % head_label
    parsed_base = parse_ubuntu_or_windows_label(base_label)
    if parsed_base is None or parsed_base.family != parsed_head.family:
        return 'a runner label may not move to another family (%s to %s)' % (base_label, head_label)
    if not is_a_newer_label_of_the_same_family(base_label, head_label):
        return 'a runner label may only move to a newer one (%s to %s)' % (base_label, head_label)
    return None


class _EditableLinesOfBase:
    def __init__(self, base_text: str) -> None:
        self.movable_runs_on_lines = read_movable_runs_on_lines(base_text)
        legs, include_line, dash_prefix = read_android_legs(base_text)
        self.api_level_lines = {leg.api_level_line: leg for leg in legs}
        self.include_line = include_line
        self.dash_prefix = dash_prefix
        self.insertion_points = {leg.entry_end for leg in legs} | {include_line}

    def replacement_problem(self, base_number: int, base_line: str, head_line: str) -> Optional[str]:
        if base_number in self.movable_runs_on_lines:
            return _find_runner_label_move_problem(base_line, head_line)
        if base_number not in self.api_level_lines:
            return 'only an api-level line of an Android leg in %s, or the runs-on label of a job that %s needs, may change' % (
                ANDROID_RUNTIME_JOB, REQUIRED_DEVICE_TESTS_JOB)
        base_match = _API_LEVEL_LINE.match(base_line)
        head_match = _API_LEVEL_LINE.match(head_line)
        if base_match is None or head_match is None:
            return "the line must stay of the form api-level: '<level>' with the level in single quotes"
        if base_match.group(1) != head_match.group(1):
            return 'the indentation of the api-level line changed'
        base_level = parse_android_level(base_match.group(2))
        head_level = parse_android_level(head_match.group(2))
        if head_level <= base_level:
            return 'Android levels may only rise (%s to %s)' % (base_match.group(2), head_match.group(2))
        if head_level.major != base_level.major:
            return 'an Android level may not move to another major (%s to %s); that drops the leg of Android %d' % (
                base_match.group(2), head_match.group(2), base_level.major)
        return None

    def insertion_problems(self, path: str, after_line: int, inserted: List[str]) -> List[str]:
        if after_line not in self.insertion_points:
            return [_problem(path, after_line + 1, 'a new Android leg may only be inserted right after the last line of an existing leg or after the include: line')]
        problems = []
        index = 0
        while index < len(inserted):
            level_match = _NEW_LEG_LEVEL_LINE.match(inserted[index])
            if level_match is None:
                problems.append(_problem(path, after_line + 1 + index,
                                         "an inserted line must be a new Android leg, api-level: '<level>' after a dash"))
                index += 1
                continue
            if level_match.group(1) != self.dash_prefix:
                problems.append(_problem(path, after_line + 1 + index, 'the dash prefix differs from the list\'s'))
            index += 1
            if index < len(inserted):
                target_match = _NEW_LEG_TARGET_LINE.match(inserted[index])
                if target_match is not None:
                    if len(target_match.group(1)) != len(self.dash_prefix):
                        problems.append(_problem(path, after_line + 1 + index, 'the target line is not aligned with the api-level key'))
                    index += 1
        return problems


def _device_tests_opcode_problems(path: str, base_lines: List[str], head_lines: List[str],
                                  opcodes: List[Tuple[str, int, int, int, int]], base: _EditableLinesOfBase) -> List[str]:
    problems = []
    for tag, base_start, base_end, head_start, head_end in opcodes:
        base_count = base_end - base_start
        head_count = head_end - head_start
        if tag == 'delete' or (tag == 'replace' and head_count < base_count):
            problems.append(_problem(path, base_start + 1, 'a line was deleted'))
            continue
        if tag == 'insert':
            problems.extend(base.insertion_problems(path, base_start, head_lines[head_start:head_end]))
            continue
        problems.extend(_replace_block_problems(path, base_lines, head_lines, base_start, base_end, head_start, head_end, base))
    return problems


def _replace_block_problems(path: str, base_lines: List[str], head_lines: List[str], base_start: int, base_end: int,
                            head_start: int, head_end: int, base: _EditableLinesOfBase) -> List[str]:
    """A replaced level next to an inserted leg is one block for difflib; try each split point of the inserted lines."""
    base_count = base_end - base_start
    inserted_count = (head_end - head_start) - base_count
    failures: List[str] = []
    for paired_before_insert in range(base_count + 1):
        attempt: List[str] = []
        for offset in range(base_count):
            head_offset = offset if offset < paired_before_insert else offset + inserted_count
            reason = base.replacement_problem(base_start + offset + 1, base_lines[base_start + offset],
                                              head_lines[head_start + head_offset])
            if reason is not None:
                attempt.append(_problem(path, base_start + offset + 1, reason))
        if inserted_count > 0:
            inserted_start = head_start + paired_before_insert
            attempt.extend(base.insertion_problems(path, base_start + paired_before_insert,
                                                   head_lines[inserted_start:inserted_start + inserted_count]))
        if not attempt:
            return []
        if not failures:
            failures = attempt
    return failures


def _lines_without_removed_legs(base_lines: List[str], removed_legs: Tuple[AndroidLeg, ...]) -> List[str]:
    removed_numbers = {number for leg in removed_legs for number in range(leg.leading_comment_start, leg.entry_end + 1)}
    return [line for number, line in enumerate(base_lines, start=1) if number not in removed_numbers]


def _problems_of_removed_legs(path: str, removed_legs: Tuple[AndroidLeg, ...], head_text: str) -> List[str]:
    """A 16 KB leg may go only because the same Android major keeps a 4 KB leg at or above its level."""
    try:
        head_legs, _, _ = read_android_legs(head_text)
    except PinnedVersionsFormatError as error:
        return [_problem(path, 1, 'the edited file can no longer be read: %s' % error)]
    problems = [_problem(path, leg.api_level_line, 'the 16 KB leg %s may only be removed when its Android major keeps a 4 KB leg at or above it'
                         % leg.level.text)
                for leg in removed_legs
                if not any(head_leg.target == DEFAULT_ANDROID_TARGET and head_leg.level.major == leg.level.major
                           and head_leg.level >= leg.level for head_leg in head_legs)]
    problems.extend(
        _problem(path, head_leg.api_level_line, 'the 16 KB leg %s may not come back in the Android major whose 16 KB leg the edit removes'
                 % head_leg.level.text)
        for leg in removed_legs for head_leg in head_legs
        if head_leg.target == SIXTEEN_KB_TARGET and head_leg.level.major == leg.level.major)
    return problems


def _device_tests_problems(path: str, base_text: str, base_lines: List[str], head_text: str, head_lines: List[str],
                           opcodes: List[Tuple[str, int, int, int, int]]) -> List[str]:
    """The edit passes when the base, without some whole 16 KB legs (each with its comment lines), differs from the head only by the allowed edits."""
    try:
        sixteen_kb_legs = tuple(leg for leg in read_android_legs(base_text).legs if leg.target == SIXTEEN_KB_TARGET)
    except PinnedVersionsFormatError as error:
        return [_problem(path, 1, 'the file before the edit can\'t be read: %s' % error)]
    failure_without_removal: Optional[List[str]] = None
    failure_with_removal: Optional[List[str]] = None
    for count in range(len(sixteen_kb_legs) + 1):
        for removed_legs in itertools.combinations(sixteen_kb_legs, count):
            remaining_lines = _lines_without_removed_legs(base_lines, removed_legs)
            try:
                base = _EditableLinesOfBase('\n'.join(remaining_lines))
            except PinnedVersionsFormatError:
                continue
            remaining_opcodes = opcodes if not removed_legs else _changed_opcodes(remaining_lines, head_lines)
            problems = _device_tests_opcode_problems(path, remaining_lines, head_lines, remaining_opcodes, base)
            if problems:
                if not removed_legs:
                    failure_without_removal = problems
                continue
            problems = _problems_of_removed_legs(path, removed_legs, head_text) + _problems_after_the_edit(path, head_text)
            if not problems:
                return []
            if not removed_legs:
                return problems
            failure_with_removal = failure_with_removal or problems
    return failure_with_removal or failure_without_removal or [_problem(path, 1, 'the file before the edit can\'t be read')]


def _problems_after_the_edit(path: str, head_text: str) -> List[str]:
    try:
        head_legs, _, _ = read_android_legs(head_text)
        coverage_levels = read_coverage_levels(head_text)
    except PinnedVersionsFormatError as error:
        return [_problem(path, 1, 'the edited file can no longer be read: %s' % error)]
    problems = []
    for leg in head_legs:
        if leg.level in coverage_levels:
            problems.append(_problem(path, leg.api_level_line,
                                     'API %s is also run by the coverage job, so two jobs would share a name' % leg.level.text))
    return problems


def validate_file_change(path: str, base_text: str, head_text: str) -> List[str]:
    if path not in PIN_FILES:
        return ['%s is not one of the files the bot may edit (%s)' % (path, ', '.join(PIN_FILES))]
    if _line_ending_style(base_text) != _line_ending_style(head_text):
        return [_problem(path, 1, 'the line ending style changed')]
    if base_text.endswith('\n') != head_text.endswith('\n'):
        return [_problem(path, 1, 'the final newline was added or removed')]

    base_lines = split_into_lines(base_text)
    head_lines = split_into_lines(head_text)
    opcodes = _changed_opcodes(base_lines, head_lines)
    if len(opcodes) > MAX_CHANGED_BLOCKS:
        return [_problem(path, 1, 'the edit has %d changed blocks, more than the %d the bot makes' % (len(opcodes), MAX_CHANGED_BLOCKS))]

    ending_problems = _line_ending_problems(path, base_text, head_text, opcodes)
    if ending_problems:
        return ending_problems

    if path == DEVICE_TESTS_FILE:
        return _device_tests_problems(path, base_text, base_lines, head_text, head_lines, opcodes)

    problems = []
    changed_set_lines: Dict[str, int] = {}
    for tag, base_start, base_end, head_start, head_end in opcodes:
        if path == SHARED_ENV_FILE and tag == 'replace' and base_end - base_start == head_end - head_start:
            for offset in range(base_end - base_start):
                reason = _find_shared_env_line_problem(base_lines[base_start + offset], head_lines[head_start + offset])
                if reason is not None:
                    problems.append(_problem(path, base_start + offset + 1, reason))
                    continue
                set_match = _WORKLOAD_SET_LINE.match(head_lines[head_start + offset])
                if set_match is not None:
                    changed_set_lines[set_match.group(1)] = base_start + offset + 1
        else:
            reason = 'a person must make this edit' if path != SHARED_ENV_FILE else (
                'only a one-line replacement of a workload set or Xcode value is allowed')
            problems.append(_problem(path, base_start + 1, reason))
    if path == SHARED_ENV_FILE and not problems:
        problems.extend(_find_workload_set_rule_problems(path, base_text, head_text, changed_set_lines))
    return problems


def validate_changes(base_texts: Dict[str, str], head_texts: Dict[str, str]) -> List[str]:
    problems: List[str] = []
    total_blocks = 0
    for path in sorted(set(base_texts) | set(head_texts)):
        if path not in base_texts or path not in head_texts:
            problems.append('%s was added or removed' % path)
            continue
        problems.extend(validate_file_change(path, base_texts[path], head_texts[path]))
        total_blocks += count_changed_blocks(base_texts[path], head_texts[path])
    if total_blocks > MAX_CHANGED_BLOCKS:
        problems.append('the edits have %d changed blocks in total, more than the %d the bot makes' % (total_blocks, MAX_CHANGED_BLOCKS))
    return problems

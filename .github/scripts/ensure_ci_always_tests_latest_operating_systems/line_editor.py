"""Applies safe changes to the pin files by editing single lines, and renders the result as a patch.

Every byte a change doesn't touch stays as it was: line endings, the final newline and non-ASCII comments. A change whose
line doesn't hold the value the planner saw is a bug in the plan, so it raises ValueError instead of editing something else.
"""
from __future__ import annotations

import difflib
import hashlib
import re
from typing import Dict, Iterable, List, Tuple, Union

from .data_types import SafeChange
from .errors import PinnedVersionsFormatError
from .pinned_versions import BUILDS, DEFAULT_ANDROID_TARGET, SIXTEEN_KB_TARGET, BuildPins, read_android_legs
from .version_numbers import AndroidLevel, parse_android_level, parse_workload_set_with_xcode

_API_LEVEL_IN_LINE = re.compile(r"api-level: '(\d+(?:\.\d+)?)'", re.ASCII)
_NO_NEWLINE_NOTE = '\\ No newline at end of file\n'


def _split_keeping_endings(text: str) -> List[str]:
    """Splits on the line feed only, like the reader, so line numbers agree."""
    parts = text.split('\n')
    lines = [part + '\n' for part in parts[:-1]]
    if parts[-1] != '':
        lines.append(parts[-1])
    return lines


def _without_ending(line: str) -> str:
    return line.rstrip('\n').rstrip('\r') if line.endswith('\n') else line


def _ending_of(line: str) -> str:
    if line.endswith('\r\n'):
        return '\r\n'
    return '\n' if line.endswith('\n') else ''


def _check_the_line_is_inside_the_file(lines: List[str], change: SafeChange) -> None:
    if change.line < 1 or change.line > len(lines):
        raise ValueError('%s: line %d is outside the file (%d lines)' % (change.file, change.line, len(lines)))


def _line_at(lines: List[str], change: SafeChange) -> str:
    _check_the_line_is_inside_the_file(lines, change)
    return lines[change.line - 1]


def _find_xcode_line_of_the_build(lines: List[str], change: SafeChange, xcode_key: str) -> int:
    """The Xcode line is found by its key, because only the set line's number is in the change."""
    numbers = [number for number, line in enumerate(lines, start=1) if line.startswith(xcode_key + '=')]
    if len(numbers) != 1:
        raise ValueError('%s: expected exactly one %s line but found %d' % (change.file, xcode_key, len(numbers)))
    return numbers[0]


def _read_pair_of(change: SafeChange) -> Tuple[str, str, str, str]:
    old_pair = parse_workload_set_with_xcode(change.old or '')
    new_pair = parse_workload_set_with_xcode(change.new or '')
    if old_pair is None or new_pair is None:
        raise ValueError('%s line %d: %r to %r is not a workload set with its Xcode'
                         % (change.file, change.line, change.old, change.new))
    return old_pair + new_pair


def _find_build_of(change: SafeChange) -> BuildPins:
    key = change.pin.split(':', 1)[1] if change.pin.startswith('env:') else ''
    build = next((build for build in BUILDS if build.workload_set_key == key), None)
    if build is None:
        raise ValueError('%s line %d: %r is not one of the workload set keys' % (change.file, change.line, key))
    return build


def _list_lines_replaced_by_workload_set_and_xcode(lines: List[str], change: SafeChange) -> List[int]:
    return [change.line, _find_xcode_line_of_the_build(lines, change, _find_build_of(change).xcode_key)]


def _replace_one_line(lines: List[str], file: str, number: int, key: str, old: str, new: str) -> None:
    line = lines[number - 1]
    expected = '%s=%s' % (key, old)
    if _without_ending(line) != expected:
        raise ValueError('%s line %d: expected %r but the line is %r' % (file, number, expected, _without_ending(line)))
    lines[number - 1] = '%s=%s%s' % (key, new, _ending_of(line))


def _replace_workload_set_and_xcode(lines: List[str], change: SafeChange) -> None:
    _check_the_line_is_inside_the_file(lines, change)
    build = _find_build_of(change)
    old_set, old_xcode, new_set, new_xcode = _read_pair_of(change)
    xcode_number = _find_xcode_line_of_the_build(lines, change, build.xcode_key)
    _replace_one_line(lines, change.file, change.line, build.workload_set_key, old_set, new_set)
    _replace_one_line(lines, change.file, xcode_number, build.xcode_key, old_xcode, new_xcode)


def _replace_api_level(lines: List[str], change: SafeChange) -> None:
    line = _line_at(lines, change)
    old_text = "api-level: '%s'" % change.old
    if line.count(old_text) != 1:
        raise ValueError('%s line %d: expected %s exactly once but the line is %r'
                         % (change.file, change.line, old_text, _without_ending(line)))
    lines[change.line - 1] = line.replace(old_text, "api-level: '%s'" % change.new, 1)


def _replace_runner_label(lines: List[str], change: SafeChange) -> None:
    line = _line_at(lines, change)
    label = re.compile(r'(?<![\w.-])' + re.escape(change.old or '') + r'(?![\w.-])', re.ASCII)
    occurrences = label.findall(line)
    if len(occurrences) != 1:
        raise ValueError('%s line %d: expected the label %s once but found it %d times in %r'
                         % (change.file, change.line, change.old, len(occurrences), _without_ending(line)))
    lines[change.line - 1] = label.sub(change.new or '', line, count=1)


def _insertion_order_key(change: SafeChange) -> AndroidLevel:
    """Inserts after one line go in ascending level order; applying the highest first leaves the lowest nearest the line."""
    for inserted in change.inserted_lines:
        match = _API_LEVEL_IN_LINE.search(inserted)
        if match is not None:
            return parse_android_level(match.group(1))
    return AndroidLevel(0, 0, '0')


def _insert_after(lines: List[str], change: SafeChange) -> None:
    anchor = _line_at(lines, change)
    ending = _ending_of(anchor) or '\n'
    if not _ending_of(anchor):
        lines[change.line - 1] = anchor + ending
    lines[change.line:change.line] = [text + ending for text in change.inserted_lines]


def _find_lines_of_removed_leg(text: str, change: SafeChange) -> Tuple[int, int]:
    """The first and last line of the leg's entry with the comment lines above it, read from the text the change was planned on."""
    try:
        legs = read_android_legs(text).legs
    except PinnedVersionsFormatError as error:
        raise ValueError('%s: the Android legs can not be read: %s' % (change.file, error))
    for leg in legs:
        if leg.api_level_line != change.line:
            continue
        if leg.level.text != change.old or leg.target != SIXTEEN_KB_TARGET:
            raise ValueError('%s line %d: expected the 16 KB leg %s but the leg is %s (%s)'
                             % (change.file, change.line, change.old, leg.level.text, leg.target))
        return leg.leading_comment_start, leg.entry_end
    raise ValueError('%s line %d: no Android leg has its api-level on this line' % (change.file, change.line))


_REPLACERS = {
    'set-workload-set-and-xcode': _replace_workload_set_and_xcode,
    'replace-api-level': _replace_api_level,
    'replace-runner-label': _replace_runner_label,
}
_INSERTERS = ('insert-android-leg', 'insert-ios-leg')
_REMOVER = 'remove-android-leg'


def _list_lines_replaced_by(lines: List[str], change: SafeChange) -> List[int]:
    if change.kind == 'set-workload-set-and-xcode':
        return _list_lines_replaced_by_workload_set_and_xcode(lines, change)
    return [change.line]


def apply_changes(text: str, changes: Iterable[SafeChange]) -> str:
    changes = list(changes)
    lines = _split_keeping_endings(text)

    replaced_lines: Dict[int, SafeChange] = {}
    for change in changes:
        if change.kind in _REPLACERS:
            for number in _list_lines_replaced_by(lines, change):
                if number in replaced_lines:
                    raise ValueError('%s line %d is replaced by two changes (%s and %s)'
                                     % (change.file, number, replaced_lines[number].pin, change.pin))
                replaced_lines[number] = change
        elif change.kind not in _INSERTERS and change.kind != _REMOVER:
            raise ValueError('unknown change kind %r' % change.kind)
    for change in changes:
        if change.kind in _REPLACERS:
            _REPLACERS[change.kind](lines, change)

    removals = [(change, *_find_lines_of_removed_leg(text, change)) for change in changes if change.kind == _REMOVER]
    inserts = [change for change in changes if change.kind in _INSERTERS]
    _check_removals_leave_the_other_changes_alone(removals, replaced_lines, inserts)

    # Edits go from the bottom up, so the line numbers of the ones still to apply stay those of the original text. An insert after
    # the last line of a removed leg goes first, which leaves the removed lines where they were.
    edits = sorted([(removed_end, 0, '', removal) for removal, _, removed_end in removals]
                   + [(insert.line, 1, _insertion_order_key(insert), insert) for insert in inserts],
                   key=lambda edit: edit[:3], reverse=True)
    for _, _, _, edit in edits:
        if edit.kind == _REMOVER:
            first, last = next((first, last) for removal, first, last in removals if removal is edit)
            del lines[first - 1:last]
        else:
            _insert_after(lines, edit)
    return ''.join(lines)


def _check_removals_leave_the_other_changes_alone(removals: List[Tuple[SafeChange, int, int]],
                                                  replaced_lines: Dict[int, SafeChange], inserts: List[SafeChange]) -> None:
    for index, (removal, first, last) in enumerate(removals):
        for number, replacing in replaced_lines.items():
            if first <= number <= last:
                raise ValueError('%s line %d is replaced by %s and removed by %s' % (removal.file, number, replacing.pin, removal.pin))
        for insert in inserts:
            if first <= insert.line < last:
                raise ValueError('%s line %d: %s inserts inside the leg that %s removes' % (removal.file, insert.line, insert.pin, removal.pin))
        for other, other_first, other_last in removals[index + 1:]:
            if first <= other_last and other_first <= last:
                raise ValueError('%s: %s and %s remove the same lines' % (removal.file, removal.pin, other.pin))


def apply_changes_to_texts(texts: Dict[str, str], changes: Iterable[SafeChange]) -> Dict[str, str]:
    changes = list(changes)
    for change in changes:
        if change.file not in texts:
            raise ValueError('no text was given for %s' % change.file)
    return {path: apply_changes(text, [change for change in changes if change.file == path])
            for path, text in texts.items()}


def _level_text(level: Union[AndroidLevel, str]) -> str:
    return level.text if isinstance(level, AndroidLevel) else level


def android_leg_lines(dash_prefix: str, level: Union[AndroidLevel, str], target: str) -> List[str]:
    lines = ["%sapi-level: '%s'" % (dash_prefix, _level_text(level))]
    if target != DEFAULT_ANDROID_TARGET:
        lines.append('%starget: %s' % (' ' * len(dash_prefix), target))
    return lines


def ios_leg_lines(dash_prefix: str, ios_version: str, runner: str, xcode: str) -> List[str]:
    padding = ' ' * len(dash_prefix)
    return ["%sios-version: '%s'" % (dash_prefix, ios_version),
            '%srunner: %s' % (padding, runner),
            "%sxcode: '%s'" % (padding, xcode)]


def git_blob_id(text: str) -> str:
    data = text.encode('utf-8')
    return hashlib.sha1(b'blob %d\0' % len(data) + data).hexdigest()


def unified_diff(path: str, before: str, after: str) -> str:
    """A patch that `git apply` accepts; the blob ids on the index line let `git apply -3` fall back to a three-way merge."""
    if before == after:
        return ''
    body = []
    for line in difflib.unified_diff(_split_keeping_endings(before), _split_keeping_endings(after),
                                     fromfile='a/%s' % path, tofile='b/%s' % path, n=3):
        body.append(line if line.endswith('\n') else line + '\n' + _NO_NEWLINE_NOTE)
    header = 'diff --git a/%s b/%s\nindex %s..%s 100644\n' % (path, path, git_blob_id(before), git_blob_id(after))
    return header + ''.join(body)

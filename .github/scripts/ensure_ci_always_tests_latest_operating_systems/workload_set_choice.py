"""Chooses the workload set each build pins, from the sets the reader found and the Xcode versions that are GA on the image.

Pure functions: no I/O, and the clock is the 'now' that the caller passes in."""
from __future__ import annotations

from dataclasses import dataclass
from datetime import datetime, timedelta
from typing import Callable, Collection, Iterable, List, Optional, Tuple

from .version_numbers import is_dotted_number, numeric_key, parse_workload_set_band

# Seen on 2026-05-12: the newest workload set briefly asked for an older Xcode for 50 minutes before it was replaced.
NEWEST_SET_WITH_OLDER_XCODE_WAIT = timedelta(hours=24)

KEEP = 'keep'
MOVE = 'move'
NO_USABLE_SET = 'no-usable-set'
LEFT_ALONE = 'left-alone'

SKIP_UNREADABLE = 'unreadable'
SKIP_IOS_AND_MACCATALYST_DIFFER = 'ios-and-maccatalyst-differ'
SKIP_XCODE_NOT_GA = 'xcode-not-ga'
SKIP_NEWER_SET_WITH_OLDER_XCODE = 'newer-set-with-older-xcode-under-24-hours'
SKIP_NOT_A_GA_SET = 'not-a-ga-set'
SKIP_UNLISTED = 'unlisted'

LEFT_ALONE_PIN_IS_NOT_A_GA_SET = 'pin-is-not-a-ga-set'
LEFT_ALONE_PIN_IS_NOT_IN_THE_SETS = 'pin-is-not-in-the-sets'
LEFT_ALONE_PIN_IS_UNREADABLE = 'pin-is-unreadable'


@dataclass(frozen=True)
class WorkloadSet:
    version: str
    band: str
    published: datetime
    is_listed: bool
    ios_xcode: Optional[str]
    maccatalyst_xcode: Optional[str]

    @property
    def is_readable(self) -> bool:
        return self.ios_xcode is not None and self.maccatalyst_xcode is not None

    @property
    def xcode(self) -> Optional[str]:
        """One Xcode drives both platforms of a job, so a set whose two Xcodes differ can't be used."""
        return self.ios_xcode if self.ios_xcode == self.maccatalyst_xcode else None


@dataclass(frozen=True)
class SkippedSet:
    workload_set: WorkloadSet
    reason: str


@dataclass(frozen=True)
class SetChoice:
    kind: str
    chosen: Optional[WorkloadSet]
    skipped: Tuple[SkippedSet, ...]
    left_alone_reason: Optional[str] = None


def _why_unusable(candidate: WorkloadSet, pinned: WorkloadSet, ga_xcodes: Collection[str], now: datetime) -> Optional[str]:
    if not candidate.is_listed and candidate.version != pinned.version:
        return SKIP_UNLISTED
    if not candidate.is_readable:
        return SKIP_UNREADABLE
    candidate_xcode = candidate.xcode
    if candidate_xcode is None:
        return SKIP_IOS_AND_MACCATALYST_DIFFER
    if candidate_xcode not in ga_xcodes:
        return SKIP_XCODE_NOT_GA
    if candidate.version != pinned.version and _is_older_xcode_still_settling(candidate, candidate_xcode, pinned, now):
        return SKIP_NEWER_SET_WITH_OLDER_XCODE
    return None


def _is_older_xcode_still_settling(candidate: WorkloadSet, candidate_xcode: str, pinned: WorkloadSet, now: datetime) -> bool:
    pinned_xcode = pinned.xcode
    if pinned_xcode is None:
        return False
    return numeric_key(candidate_xcode) < numeric_key(pinned_xcode) and now - candidate.published < NEWEST_SET_WITH_OLDER_XCODE_WAIT


def _choose(sets: Iterable[WorkloadSet], pinned_version: str, ga_xcodes: Collection[str], now: datetime,
            is_in_range: Callable[[WorkloadSet, str], bool], prefers_lowest: bool) -> SetChoice:
    if not is_dotted_number(pinned_version):
        return SetChoice(LEFT_ALONE, None, (), LEFT_ALONE_PIN_IS_NOT_A_GA_SET)
    pinned = next((candidate for candidate in sets if candidate.version == pinned_version), None)
    if pinned is None:
        return SetChoice(LEFT_ALONE, None, (), LEFT_ALONE_PIN_IS_NOT_IN_THE_SETS)
    if not pinned.is_readable:
        return SetChoice(LEFT_ALONE, None, (), LEFT_ALONE_PIN_IS_UNREADABLE)

    skipped: List[SkippedSet] = []
    candidates: List[WorkloadSet] = []
    for candidate in sets:
        if not is_dotted_number(candidate.version):
            skipped.append(SkippedSet(candidate, SKIP_NOT_A_GA_SET))
        elif numeric_key(candidate.version) >= numeric_key(pinned_version) and is_in_range(candidate, pinned_version):
            candidates.append(candidate)
    candidates.sort(key=lambda candidate: numeric_key(candidate.version), reverse=not prefers_lowest)

    for candidate in candidates:
        reason = _why_unusable(candidate, pinned, ga_xcodes, now)
        if reason is None:
            kind = KEEP if candidate.version == pinned_version else MOVE
            return SetChoice(kind, candidate, tuple(skipped), None)
        skipped.append(SkippedSet(candidate, reason))
    return SetChoice(NO_USABLE_SET, None, tuple(skipped), None)


def choose_library_set(sets: Iterable[WorkloadSet], pinned_version: str, ga_xcodes: Collection[str], now: datetime) -> SetChoice:
    """The library moves up only when it must: it keeps its set while the set's Xcode is GA, and otherwise takes the lowest usable set of its band."""
    def is_in_pinned_band(candidate: WorkloadSet, pinned: str) -> bool:
        return candidate.band == parse_workload_set_band(pinned)

    return _choose(list(sets), pinned_version, ga_xcodes, now, is_in_pinned_band, prefers_lowest=True)


def choose_sample_set(sets: Iterable[WorkloadSet], pinned_version: str, ga_xcodes: Collection[str], now: datetime) -> SetChoice:
    """The sample rises with the newest usable set, in any band the reader passed."""
    return _choose(list(sets), pinned_version, ga_xcodes, now, lambda candidate, pinned: True, prefers_lowest=False)

#!/usr/bin/env python3
"""Fails when a native library in an Android app cannot load on a device with 16 KB memory pages.

Google Play requires 16 KB page support from apps that target Android 15 or later
(https://developer.android.com/guide/practices/page-sizes). Every LOAD segment of a 64-bit library must be aligned to at least 16 KB, and a
library stored uncompressed in the APK must start at a 16 KB offset, because the device maps it straight from the APK. 32-bit libraries are
exempt: devices with 16 KB pages run only 64-bit code.

Usage: check-16kb-page-alignment.py <app.apk>...
Exit code 1 when a library is not 16 KB aligned, or when an app has no 64-bit native library (a wrong path or a broken build).
"""
from __future__ import annotations

import struct
import sys
import zipfile
from typing import List, Optional

SIXTEEN_KB = 16384
SIXTY_FOUR_BIT_ABIS = ('arm64-v8a', 'x86_64')
PT_LOAD = 1
_ZIP_LOCAL_HEADER_SIZE = 30


def smallest_load_alignment(elf: bytes) -> Optional[int]:
    """The smallest p_align of the library's LOAD segments, or None when it has none."""
    is_64_bit = elf[4] == 2
    byte_order = '<' if elf[5] == 1 else '>'
    if is_64_bit:
        program_headers_offset = struct.unpack_from(byte_order + 'Q', elf, 0x20)[0]
        header_size, header_count = struct.unpack_from(byte_order + 'HH', elf, 0x36)
        align_offset, align_format = 48, 'Q'
    else:
        program_headers_offset = struct.unpack_from(byte_order + 'I', elf, 0x1C)[0]
        header_size, header_count = struct.unpack_from(byte_order + 'HH', elf, 0x2A)
        align_offset, align_format = 28, 'I'
    alignments = []
    for index in range(header_count):
        header_offset = program_headers_offset + index * header_size
        if struct.unpack_from(byte_order + 'I', elf, header_offset)[0] == PT_LOAD:
            alignments.append(struct.unpack_from(byte_order + align_format, elf, header_offset + align_offset)[0])
    return min(alignments) if alignments else None


def data_offset_in_apk(apk_file, info: zipfile.ZipInfo) -> int:
    # The local header's extra field can differ in length from the central directory's, so read the local one.
    apk_file.seek(info.header_offset)
    local_header = apk_file.read(_ZIP_LOCAL_HEADER_SIZE)
    name_length, extra_length = struct.unpack_from('<HH', local_header, 26)
    return info.header_offset + _ZIP_LOCAL_HEADER_SIZE + name_length + extra_length


def find_problems(apk_path: str) -> List[str]:
    problems = []
    checked = 0
    with zipfile.ZipFile(apk_path) as apk, open(apk_path, 'rb') as apk_file:
        for info in apk.infolist():
            parts = info.filename.split('/')
            if len(parts) != 3 or parts[0] != 'lib' or parts[1] not in SIXTY_FOUR_BIT_ABIS or not parts[2].endswith('.so'):
                continue
            checked += 1
            elf = apk.read(info)
            if elf[:4] != b'\x7fELF':
                problems.append('%s is not an ELF library' % info.filename)
                continue
            alignment = smallest_load_alignment(elf)
            if alignment is None or alignment < SIXTEEN_KB:
                problems.append('%s has a LOAD segment aligned to %s bytes, not 16 KB' % (info.filename, alignment))
            if info.compress_type == zipfile.ZIP_STORED and data_offset_in_apk(apk_file, info) % SIXTEEN_KB != 0:
                problems.append('%s is stored uncompressed at an offset that is not a multiple of 16 KB' % info.filename)
    if checked == 0:
        problems.append('has no 64-bit native library (lib/arm64-v8a or lib/x86_64)')
    print('%s: %d 64-bit native libraries checked' % (apk_path, checked))
    return problems


def main(arguments: List[str]) -> int:
    if not arguments:
        print(__doc__, file=sys.stderr)
        return 2
    failed = False
    for apk_path in arguments:
        for problem in find_problems(apk_path):
            print('::error::%s: %s' % (apk_path, problem))
            failed = True
    return 1 if failed else 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1:]))

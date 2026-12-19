"""Tests for check-16kb-page-alignment.py."""
from __future__ import annotations

import importlib.util
import io
import os
import struct
import tempfile
import unittest
import zipfile
from contextlib import redirect_stdout
from typing import Iterable, Tuple

_SCRIPT = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'check-16kb-page-alignment.py')
_SPEC = importlib.util.spec_from_file_location('check_16kb_page_alignment', _SCRIPT)
alignment_check = importlib.util.module_from_spec(_SPEC)
_SPEC.loader.exec_module(alignment_check)

PT_LOAD = 1
PT_DYNAMIC = 2
PT_GNU_RELRO = 0x6474E552


def elf_64(segments: Iterable[Tuple[int, ...]]) -> bytes:
    """Each segment is (type, alignment) or (type, alignment, virtual address, memory size)."""
    segments = [segment if len(segment) == 4 else (*segment, 0, 0) for segment in segments]
    header = bytearray(64)
    header[0:4] = b'\x7fELF'
    header[4], header[5] = 2, 1
    struct.pack_into('<Q', header, 0x20, 64)
    struct.pack_into('<HH', header, 0x36, 56, len(segments))
    program_headers = b''.join(struct.pack('<IIQQQQQQ', segment_type, 0, 0, virtual_address, 0, 0, memory_size, alignment)
                               for segment_type, alignment, virtual_address, memory_size in segments)
    return bytes(header) + program_headers


def elf_32(segments: Iterable[Tuple[int, int]]) -> bytes:
    segments = list(segments)
    header = bytearray(52)
    header[0:4] = b'\x7fELF'
    header[4], header[5] = 1, 1
    struct.pack_into('<I', header, 0x1C, 52)
    struct.pack_into('<HH', header, 0x2A, 32, len(segments))
    program_headers = b''.join(struct.pack('<IIIIIIII', segment_type, 0, 0, 0, 0, 0, 0, alignment)
                               for segment_type, alignment in segments)
    return bytes(header) + program_headers


ALIGNED_64 = elf_64([(PT_LOAD, 16384), (PT_DYNAMIC, 8), (PT_LOAD, 65536)])
FOUR_KB_64 = elf_64([(PT_LOAD, 16384), (PT_LOAD, 4096)])
# Examples 1 and 4 of the RELRO section of https://developer.android.com/guide/practices/page-sizes
RELRO_WITH_WRITABLE_DATA_AFTER_IT_64 = elf_64([
    (PT_LOAD, 16384, 0x0, 0xcfaf0), (PT_LOAD, 16384, 0xdfaf0, 0x4510), (PT_GNU_RELRO, 1, 0xdfaf0, 0x1510)])
RELRO_FILLING_ITS_LOAD_SEGMENT_64 = elf_64([
    (PT_LOAD, 16384, 0x0, 0x680), (PT_LOAD, 16384, 0x4680, 0x980), (PT_GNU_RELRO, 1, 0x4680, 0x980)])


class CheckSixteenKbPageAlignmentTests(unittest.TestCase):

    def setUp(self) -> None:
        self.folder = tempfile.TemporaryDirectory()
        self.addCleanup(self.folder.cleanup)

    def write_apk(self, entries, name: str = 'app.apk') -> str:
        path = os.path.join(self.folder.name, name)
        with zipfile.ZipFile(path, 'w') as apk:
            for entry_name, data, compression, extra in entries:
                info = zipfile.ZipInfo(entry_name)
                info.compress_type = compression
                info.extra = extra
                apk.writestr(info, data)
        return path

    def problems_of(self, path: str):
        with redirect_stdout(io.StringIO()):
            return alignment_check.find_problems(path)

    def test_libraries_aligned_to_16_kb_or_more_pass(self) -> None:
        # Arrange
        apk = self.write_apk([('lib/x86_64/liba.so', ALIGNED_64, zipfile.ZIP_DEFLATED, b''),
                              ('lib/arm64-v8a/liba.so', ALIGNED_64, zipfile.ZIP_DEFLATED, b'')])

        # Act
        problems = self.problems_of(apk)

        # Assert
        self.assertEqual(problems, [])

    def test_a_load_segment_aligned_to_4_kb_fails(self) -> None:
        # Arrange
        apk = self.write_apk([('lib/arm64-v8a/libold.so', FOUR_KB_64, zipfile.ZIP_DEFLATED, b'')])

        # Act
        problems = self.problems_of(apk)

        # Assert
        self.assertEqual(problems, ['lib/arm64-v8a/libold.so has a LOAD segment aligned to 4096 bytes, not 16 KB'])

    def test_an_uncompressed_library_at_an_offset_that_is_not_16_kb_fails(self) -> None:
        # Arrange
        apk = self.write_apk([('lib/x86_64/liba.so', ALIGNED_64, zipfile.ZIP_STORED, b'')])

        # Act
        problems = self.problems_of(apk)

        # Assert
        self.assertEqual(problems,
                         ['lib/x86_64/liba.so is stored uncompressed at an offset that is not a multiple of 16 KB'])

    def test_an_uncompressed_library_at_a_16_kb_offset_passes(self) -> None:
        # Arrange
        name = 'lib/x86_64/liba.so'
        padding = b'\x00' * (16384 - 30 - len(name))
        apk = self.write_apk([(name, ALIGNED_64, zipfile.ZIP_STORED, padding)])

        # Act
        problems = self.problems_of(apk)

        # Assert
        self.assertEqual(problems, [])

    def test_a_32_bit_library_aligned_to_4_kb_is_exempt(self) -> None:
        # Arrange
        apk = self.write_apk([('lib/x86_64/liba.so', ALIGNED_64, zipfile.ZIP_DEFLATED, b''),
                              ('lib/armeabi-v7a/liba.so', elf_32([(PT_LOAD, 4096)]), zipfile.ZIP_DEFLATED, b'')])

        # Act
        problems = self.problems_of(apk)

        # Assert
        self.assertEqual(problems, [])

    def test_a_32_bit_elf_reads_its_load_alignment(self) -> None:
        # Act
        alignment = alignment_check.smallest_load_alignment(
            alignment_check.read_segments(elf_32([(PT_LOAD, 65536), (PT_LOAD, 4096)])))

        # Assert
        self.assertEqual(alignment, 4096)

    def test_a_relro_segment_that_ends_before_writable_data_in_the_same_16_kb_page_fails(self) -> None:
        # Arrange
        apk = self.write_apk([('lib/arm64-v8a/librelro.so', RELRO_WITH_WRITABLE_DATA_AFTER_IT_64, zipfile.ZIP_DEFLATED, b'')])

        # Act
        problems = self.problems_of(apk)

        # Assert
        self.assertEqual(problems, ['lib/arm64-v8a/librelro.so has writable data in the 16 KB page where GNU_RELRO ends'])

    def test_a_relro_segment_that_fills_its_load_segment_passes(self) -> None:
        # Arrange
        apk = self.write_apk([('lib/arm64-v8a/librelro.so', RELRO_FILLING_ITS_LOAD_SEGMENT_64, zipfile.ZIP_DEFLATED, b'')])

        # Act
        problems = self.problems_of(apk)

        # Assert
        self.assertEqual(problems, [])

    def test_a_library_that_is_not_elf_fails(self) -> None:
        # Arrange
        apk = self.write_apk([('lib/x86_64/libbroken.so', b'not a library', zipfile.ZIP_DEFLATED, b'')])

        # Act
        problems = self.problems_of(apk)

        # Assert
        self.assertEqual(problems, ['lib/x86_64/libbroken.so is not an ELF library'])

    def test_an_app_with_no_64_bit_library_fails(self) -> None:
        # Arrange
        apk = self.write_apk([('classes.dex', b'dex', zipfile.ZIP_DEFLATED, b''),
                              ('lib/x86/liba.so', elf_32([(PT_LOAD, 4096)]), zipfile.ZIP_DEFLATED, b'')])

        # Act
        problems = self.problems_of(apk)

        # Assert
        self.assertEqual(problems, ['has no 64-bit native library (lib/arm64-v8a or lib/x86_64)'])

    def test_main_reports_each_problem_as_an_error_and_returns_1(self) -> None:
        # Arrange
        apk = self.write_apk([('lib/arm64-v8a/libold.so', FOUR_KB_64, zipfile.ZIP_DEFLATED, b'')])
        output = io.StringIO()

        # Act
        with redirect_stdout(output):
            exit_code = alignment_check.main([apk])

        # Assert
        self.assertEqual(exit_code, 1)
        self.assertIn('::error::%s: lib/arm64-v8a/libold.so has a LOAD segment aligned to 4096 bytes, not 16 KB' % apk,
                      output.getvalue())

    def test_main_returns_0_when_every_app_passes(self) -> None:
        # Arrange
        apk = self.write_apk([('lib/x86_64/liba.so', ALIGNED_64, zipfile.ZIP_DEFLATED, b'')])

        # Act
        with redirect_stdout(io.StringIO()):
            exit_code = alignment_check.main([apk])

        # Assert
        self.assertEqual(exit_code, 0)


if __name__ == '__main__':
    unittest.main()

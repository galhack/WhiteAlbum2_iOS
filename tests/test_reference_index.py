# SPDX-License-Identifier: Apache-2.0
"""Synthetic CK-GAL fixtures. No game data required."""
import csv
import hashlib
import importlib.util
import io
import json
from pathlib import Path
import struct
import unittest

SPEC = importlib.util.spec_from_file_location('reference', Path(__file__).parents[1] / 'tools/build_reference_index.py')
ref = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(ref)


def export(texts):
    stream = io.StringIO()
    writer = csv.writer(stream)
    writer.writerow(ref.HEADER)
    for line, text in enumerate(texts, 1):
        writer.writerow(['IC', 'fixture', '1001_020', line, 'dialogue', '', text])
    return stream.getvalue().encode('utf-8-sig')


def script(*words):
    return b'LSCR' + struct.pack('<2I', 12, 0) + struct.pack(f'<{len(words)}i', *words)


def archive(files):
    header = bytearray(b'KCAP' + bytes(8) + struct.pack('<I', len(files)))
    body = bytearray()
    for name, data in files.items():
        offset = 16 + 44 * len(files) + len(body)
        header.extend(struct.pack('<I24s8xII', 0, name.encode(), offset, len(data)))
        body.extend(data)
    return bytes(header + body)


def message(token, number, op=0x83):
    return [3, token, 5, 3, number, 5, 3, 1, 4, op]


class ReferenceIndexTests(unittest.TestCase):
    def test_duplicate_text_and_choice_have_distinct_token_indexes(self):
        text = '「…」'
        raw = export([text, '「？」', text])
        table = (',' + text + ',「？」,' + text + ',!').encode('cp932')
        commands = script(*message(1, 0), 3, 2, 4, 0xd0,
                          5, 3, 2013, 5, 3, 2, 5, 3, 29, 5, 3, -1, 5, 3, 1, 4, 0xcb,
                          *message(3, 7, 0x82), *message(4, 8, 0x85))
        pak = archive({'1001_020.txt': table, '1001_020.bnr': commands, '9999.txt': b'', 'lf3.bnr': b''})
        result = ref.build_index(raw, raw, pak)
        self.assertEqual(result['csv_sha256'], hashlib.sha256(raw).hexdigest())
        self.assertEqual(result['pak_sha256'], hashlib.sha256(pak).hexdigest())
        self.assertEqual(result['scenes'], [{'id': '1001_020', 'start': [0, 52, 0],
                                             'lines': [[1, 0, 52, 0], [3, 7, 176, 20130229]],
                                             'unmapped': [[8, 216, 20130229]]}])
        self.assertNotIn(text, json.dumps(result, ensure_ascii=False))

    def test_damaged_export_keeps_script_anchor(self):
        raw = export(['\0\0'])
        pak = archive({'1001_020.txt': b',!', '1001_020.bnr': script(*message(1, 0))})
        scene = ref.build_index(raw, raw, pak)['scenes'][0]
        self.assertEqual(scene['unmapped'], [scene['start']])
        self.assertEqual(scene['lines'], [])

    def test_verifies_readable_edits_and_glyph_consistency(self):
        raw = export([r'「<W5>…\k」'])
        self.assertEqual(ref.verify_exports(raw, export(['「…」']))['1001_020'], [r'「<W5>…\k」'])
        with self.assertRaises(ValueError):
            ref.verify_exports(raw, export(['「？」']))
        with self.assertRaises(ValueError):
            ref.match_tokens('1001', b',\x88\x9f,\x88\x9f', ['甲', '乙'], {})

    def test_compression_size_variants_and_truncation(self):
        for size in (6, 14):
            data = struct.pack('<II', size, 6) + b'\x07abc\xee\xf0'
            self.assertEqual(ref.unpack(data), b'abcabc')
            with self.assertRaises(ValueError):
                ref.unpack(data[:-1])
        with self.assertRaises(ValueError):
            list(ref.messages(script(0, 7, 2, 1)))


if __name__ == '__main__':
    unittest.main()

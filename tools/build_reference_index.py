#!/usr/bin/env python3
# SPDX-License-Identifier: Apache-2.0
"""Build a text-free Mac reference index from local CK-GAL resources.

python3 tools/build_reference_index.py --csv-dir DIR --pak ck-gal.pak --output index.json

CSV row IDs are one-based within a scene. VM message IDs and text-table
offsets are different namespaces. Resolve them through the original TXT
token ordinal, never by searching for a sentence or subtracting one.
"""
import argparse
import csv
import hashlib
import io
import json
from pathlib import Path
import re
import struct
import tempfile


RAW = 'WA2_全剧本完整整合版.csv'
READABLE = 'WA2_全剧本_可阅读版.csv'
HEADER = ['chapter', 'route', 'scene_id', 'line_id', 'type', 'speaker', 'text']
SCENE = re.compile(r'[1235][0-9]{3}(?:_[0-9]+)*')


def clean(text):
    """Reproduce only the readable export's formatting changes."""
    def ruby(match):
        base = match[1].strip()
        annotation = re.sub(r'\s+', '', match[2])
        return base + ('（' + annotation + '）' if annotation else '')

    text = re.sub(r'<[Ww]\d+>', '', text).replace(r'\k', '')
    text = re.sub(r'<R([^|>]+)\|([^>]+)>', ruby, text)
    text = re.sub(r'<[FSfs]\d+|[<>]', '', text)
    return text.replace(r'\n', '').strip()


def csv_rows(data):
    # Some Python versions reject NUL bytes in CSV. Keep an explicit marker
    # so that a damaged export can never become a plausible reference line.
    reader = csv.reader(io.StringIO(data.decode('utf-8-sig').replace('\0', '\ufffd'), newline=''), strict=True)
    if next(reader, None) != HEADER:
        raise ValueError('Unexpected reference CSV columns')
    return reader


def verify_exports(raw, readable):
    scenes = {}
    a, b = csv_rows(raw), csv_rows(readable)
    for number, row in enumerate(a, 1):
        pretty = next(b, None)
        if len(row) != len(HEADER) or pretty != row[:-1] + [clean(row[-1])]:
            raise ValueError(f'CSV exports disagree at record {number}')
        scene = row[2]
        if not SCENE.fullmatch(scene):
            continue  # System tables, including 9999 and lf3, are not story scenes.
        lines = scenes.setdefault(scene, [])
        if row[3] != str(len(lines) + 1) or not row[6]:
            raise ValueError(f'Missing, duplicate or unordered record in scene {scene}')
        lines.append(row[6])
    if not scenes or next(b, None) is not None:
        raise ValueError('Empty or incomplete CSV export')
    return scenes


def unpack(entry):
    """KCAP uses a 4 KiB LZSS window. TXT sizes may exclude the header."""
    if len(entry) < 8:
        raise ValueError('Truncated compressed entry')
    size, expected = struct.unpack_from('<II', entry)
    if size not in (len(entry), len(entry) - 8) or expected > 16 * 1024 * 1024:
        raise ValueError('Invalid KCAP entry size')
    window = bytearray(b' ' * 0xfee + bytes(18))
    out = bytearray()
    pos = 8
    while pos < len(entry) and len(out) < expected:
        flags = entry[pos]
        pos += 1
        for bit in range(8):
            if pos >= len(entry) or len(out) >= expected:
                break
            first = entry[pos]
            pos += 1
            if flags & (1 << bit):
                window[(0xfee + len(out)) & 4095] = first
                out.append(first)
            else:
                if pos >= len(entry):
                    raise ValueError('Truncated KCAP back-reference')
                second = entry[pos]
                pos += 1
                start = first | ((second & 0xf0) << 4)
                for j in range((second & 15) + 3):
                    value = window[(start + j) & 4095]
                    window[(0xfee + len(out)) & 4095] = value
                    out.append(value)
    if len(out) != expected:
        raise ValueError('KCAP decompressed size mismatch')
    return bytes(out)


def entries(blob):
    if len(blob) < 16 or blob[:4] != b'KCAP':
        raise ValueError('Expected CK-GAL KCAP archive')
    count, = struct.unpack_from('<I', blob, 12)
    end = 16 + 44 * count
    if end > len(blob):
        raise ValueError('Truncated KCAP directory')
    result = {}
    for offset in range(16, end, 44):
        flag, name, start, size = struct.unpack_from('<I24s8xII', blob, offset)
        name = name.split(b'\0', 1)[0].decode('cp932').lower()
        if not name.endswith(('.txt', '.bnr')) or not SCENE.fullmatch(name[:-4]):
            continue
        if name in result or start < end or start + size > len(blob):
            raise ValueError(f'Invalid or duplicate entry {name}')
        chunk = blob[start:start + size]
        result[name] = unpack(chunk) if flag else chunk
    return result


# The Chinese font substitutes these double-byte glyphs for CJK characters.
# Use private-use characters to identify glyphs without bundling a font map.
GLYPH = 0xe000
CJK = re.compile(r'[\u4e00-\u9fff\ue000-\uf30c]')


def token(data):
    result = []
    i = 0
    while i < len(data):
        first = data[i]
        if (0x81 <= first <= 0x9f or 0xe0 <= first <= 0xfc) and i + 1 < len(data):
            code = (first << 8) | data[i + 1]
            if 0x889f <= code <= 0x9bab and 0x40 <= data[i + 1] <= 0xfc:
                result.append(chr(GLYPH + code - 0x889f))
            else:
                try:
                    result.append(data[i:i + 2].decode('cp932'))
                except UnicodeDecodeError:
                    result.append('?')
            i += 2
        else:
            result.append(chr(first))
            i += 1
    return ''.join(result).strip()


def exported_tokens(data):
    """Follow the supplied CSV export's token filtering, including its quirks."""
    values = []
    for index, raw in enumerate(data.split(b',')):
        text = token(raw)
        if not (CJK.search(text) or re.search('[「」『』“”（）…—？]', text)):
            continue
        if text.startswith(('mv', '@', 'F', 'Csys_', 'D<', 'pf', 'weather', 'sakura', 'page_', 'sys_', 'B0', 'T0')):
            continue
        if text.lower().endswith(('.tga', '.amp', '.ani', '.wav', '.ogg', '.avi', '.psh', '.bmp', '.dat', '.fnc', '.pk')):
            continue
        values.append((index, text))

    for j, (index, text) in enumerate(values):
        following = values[j + 1][1] if j + 1 < len(values) else ''
        quoted = (following.startswith('「') or
                  (following.startswith('『') and following.endswith('』') and r'\n' not in following and '\n' not in following) or
                  (following.startswith('“') and following.endswith('”')))
        name = (text == '？？？' or (len(text) <= 10 and CJK.search(text) and not text.startswith(('「', '『', '“', '（'))
                                 and not re.search(r'[\n。，、！？!?…—]|\\n', text)))
        if not (name and quoted):
            yield index, text


def match_tokens(scene, text_table, rows, glyphs):
    # One original TXT is stored uncompressed. The CSV exporter tried to
    # decompress it and produced a single NUL-filled record. Keep VM anchors
    # for that scene but never point the UI at the corrupt text.
    if len(rows) == 1 and '\ufffd' in rows[0]:
        return {}
    exported = list(exported_tokens(text_table))
    if len(exported) != len(rows):
        raise ValueError(f'CSV and TXT record counts differ in {scene}')
    by_token = {}
    for line, ((index, source), target) in enumerate(zip(exported, rows), 1):
        if len(source) != len(target):
            raise ValueError(f'CSV and TXT lengths differ in {scene}/{line}')
        for encoded, char in zip(source, target):
            if GLYPH <= ord(encoded) <= 0xf30c:
                if '\u4e00' <= char <= '\u9fff' and glyphs.setdefault(encoded, char) == char:
                    continue
            elif encoded == char:
                continue
            raise ValueError(f'Inconsistent glyph or punctuation in {scene}/{line}')
        by_token[index] = line
    return by_token


def messages(script):
    """Walk LSCR instructions statically in file order, without taking branches."""
    if len(script) < 12 or len(script) % 4 or script[:4] != b'LSCR':
        raise ValueError('Invalid LSCR script')
    words = struct.unpack(f'<{len(script) // 4}i', script)
    i = 3 + 2 * words[2]
    if i < 3 or i * 4 != words[1] or i >= len(words):
        raise ValueError('Invalid LSCR point table')
    date = 0
    args = []
    while i < len(words):
        if i + 1 >= len(words):
            raise ValueError('Truncated LSCR command')
        cmd, op = words[i:i + 2]
        i += 2
        if cmd == 0:
            # Jump tables contain literal offsets that can look like commands.
            if op == 7:
                if i == len(words) or not 0 <= words[i] <= 64:
                    raise ValueError('Invalid LSCR switch')
                i += 2 + 2 * words[i]
            elif 0 <= op <= 16:
                i += {2: 2, 3: 1, 5: 4, 6: 1, 12: 1}.get(op, 0)
            else:
                raise ValueError('Unknown LSCR jump')
            args.clear()
        elif cmd in (1, 2, 3):
            args.append((cmd, op))
        elif cmd == 5:
            if i == len(words):
                raise ValueError('Truncated LSCR operand')
            args.append((5 if op == 3 else None, words[i]))
            i += 1
        elif cmd == 6:
            if op == 0x17 and args and args[-1][0] == 5:
                args[-1] = (5, -args[-1][1])
            else:
                args.clear()
        elif cmd == 4:
            if op in (0x82, 0x83, 0x85):
                if [k for k, _ in args[-3:]] != [3, 5, 5]:
                    raise ValueError(f'Nonliteral message operands at byte {i * 4}')
                # Wa2Script.CallFunc has consumed the function code when
                # SetMessageEx receives the message index and shows text.
                yield args[-3][1], [args[-2][1], i * 4, date]
            elif op == 0xcb:
                date = 0
                if len(args) == 5 and all(k == 5 for k, _ in args[:3]):
                    year, month, day = (v for _, v in args[:3])
                    # Respect the game's fictional leap day. Reject its
                    # isolated malformed three-digit year instead of guessing.
                    if 1000 <= year <= 9999 and 1 <= month <= 12 and 1 <= day <= 31:
                        date = year * 10000 + month * 100 + day
            args.clear()
        else:
            raise ValueError(f'Unknown LSCR instruction at byte {(i - 2) * 4}')
    if i != len(words):
        raise ValueError('Truncated LSCR jump')


def build_index(raw, readable, pak):
    rows = verify_exports(raw, readable)
    files = entries(pak)
    if set(files) != {s + ext for s in rows for ext in ('.bnr', '.txt')}:
        raise ValueError('Story scene sets in the CSV and KCAP archive do not match')
    scenes = []
    glyphs = {}
    for scene in sorted(rows):
        ids = match_tokens(scene, files[scene + '.txt'], rows[scene], glyphs)
        lines, unmapped = [], []
        for index, anchor in messages(files[scene + '.bnr']):
            if not lines and not unmapped:
                start = anchor
            if index in ids:
                lines.append([ids[index], *anchor])
            else:
                unmapped.append(anchor)
        if not lines and not unmapped:
            raise ValueError(f'Missing message anchors in {scene}')
        item = {'id': scene, 'start': start, 'lines': lines}
        if unmapped:
            item['unmapped'] = unmapped
        scenes.append(item)
    return {'version': 1, 'csv_sha256': hashlib.sha256(readable).hexdigest(),
            'pak_sha256': hashlib.sha256(pak).hexdigest(), 'scenes': scenes}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--csv-dir', type=Path, required=True)
    parser.add_argument('--pak', type=Path, required=True)
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args()
    sources = [args.csv_dir / RAW, args.csv_dir / READABLE, args.pak]
    if args.output.resolve() in {p.resolve() for p in sources}:
        parser.error('Output must differ from the inputs')
    result = build_index(*(source.read_bytes() for source in sources))
    args.output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile('w', encoding='utf-8', dir=args.output.parent, delete=False) as f:
        json.dump(result, f, separators=(',', ':'), ensure_ascii=False)
    Path(f.name).replace(args.output)
    scenes = result['scenes']
    mapped = sum(len(s['lines']) for s in scenes)
    missing = sum(len(s.get('unmapped', [])) for s in scenes)
    print(f'{len(scenes)} scenes, {mapped} mapped messages, {missing} without CSV text')


if __name__ == '__main__':
    main()

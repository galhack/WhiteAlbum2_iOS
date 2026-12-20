// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// Build the catalog from the exact script tables mounted for this edition.
// No exported transcript, prebuilt index or writable game directory is needed.
internal static class Wa2ReferenceScripts
{
    public static Wa2ReferenceCatalog Create(string titles, Encoding encoding, Func<string, byte[]> readScript)
    {
        var catalog = new Wa2ReferenceCatalog();
        var seen = new HashSet<string>();
        foreach (string row in titles.Split('\n'))
        {
            int comma = row.IndexOf(',');
            if (comma < 1) continue;
            string id = row[..comma].Trim();
            int route = Wa2ReferenceCatalog.RouteFor(id);
            if (route < 1 || !seen.Add(id)) continue;

            byte[] script = readScript(id + ".bnr");
            if (script == null) continue;
            byte[] table = readScript(id + ".txt");
            string[] tokens = table == null ? Array.Empty<string>() : Wa2ReferenceText.Decode(table, encoding).Split(',');
            var points = ReadMessages(script, tokens);
            if (points.Count == 0) continue;
            catalog.HasTranscript |= points.Exists(p => p.Text.Length != 0);
            catalog.Scenes.Add(new(id, row[(comma + 1)..].Trim(), route, points));
            catalog.Count += points.Count;
        }
        if (catalog.Count == 0) throw new InvalidDataException("未找到可回看的本篇剧情，请检查游戏目录。");
        return catalog;
    }

    // Keep existing scene:line addresses. Visible choices consume line numbers
    // too, but are never selectable messages. VM locations come only from BNR.
    private static int[] LineNumbers(string[] tokens, out int count)
    {
        var numbers = new int[tokens.Length];
        count = 0;
        int pending = -1;
        for (int i = 0; i < tokens.Length; i++)
        {
            string text = tokens[i].Trim();
            if (!IsText(text)) continue;
            bool quote = text.StartsWith('「') || text.StartsWith('“') && text.EndsWith('”') ||
                text.StartsWith('『') && text.EndsWith('』') && !text.Contains('\n') && !text.Contains("\\n");
            if (pending >= 0 && !quote) numbers[pending] = ++count;
            pending = -1;
            if (text == "？？？" || text.Length <= 10 && text[0] is not ('「' or '『' or '“' or '（') &&
                !text.Contains("\\n") && text.AsSpan().IndexOfAny("\n。，、！？!?…—") < 0 &&
                text.AsSpan().IndexOfAnyInRange('\u4e00', '\u9fff') >= 0)
                pending = i;
            else numbers[i] = ++count;
        }
        if (pending >= 0) numbers[pending] = ++count;
        return numbers;
    }

    private static readonly string[] Prefixes = { "mv", "@", "F", "Csys_", "D<", "pf", "weather", "sakura", "page_", "sys_", "B0", "T0" };
    private static readonly string[] Extensions = { ".tga", ".amp", ".ani", ".wav", ".ogg", ".avi", ".psh", ".bmp", ".dat", ".fnc", ".pk" };

    private static bool IsText(string token)
    {
        if (token.AsSpan().IndexOfAnyInRange('\u4e00', '\u9fff') < 0 && token.AsSpan().IndexOfAny("「」『』“”（）…—？") < 0)
            return false;
        foreach (var prefix in Prefixes)
            if (token.StartsWith(prefix, StringComparison.Ordinal)) return false;
        foreach (var ext in Extensions)
            if (token.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    private static List<Wa2ReferencePoint> ReadMessages(ReadOnlySpan<byte> script, string[] tokens)
    {
        var points = new List<Wa2ReferencePoint>();
        var words = MemoryMarshal.Cast<byte, int>(script);
        if (script.Length % 4 != 0 || words.Length < 3 || words[0] != 0x5243534c ||
            words[2] < 0 || words[1] != 12L + 8L * words[2] || words[1] > script.Length) return points;

        int[] numbers = LineNumbers(tokens, out int last);
        int date = 0, speaker = -1, literal = -1;
        string Text(int n) => (uint)n < (uint)tokens.Length ? Wa2ReferenceText.Clean(tokens[n]) : "";

        // Walk instruction boundaries, never inspect the contents of a jump
        // table as code. A dialogue uses the TXT token, not the message ID.
        for (int i = words[1] / 4; i + 1 < words.Length;)
        {
            int cmd = words[i++], op = words[i++];
            if (cmd == 0)
            {
                if (op == 7)
                {
                    if (i >= words.Length || words[i] is < 0 or > 64) return points;
                    i += 2 + 2 * words[i];
                }
                else i += op switch { 2 => 2, 3 or 6 or 12 => 1, 5 => 4, _ => 0 };
            }
            else if (cmd == 5) i++;
            else if (cmd == 4)
            {
                if (op is 0x90 or 0xdf) speaker = literal;
                else if (op == 0xcb && words[..i] is [.., 5, 3, var year, 5, 3, var month,
                         5, 3, var day, 5, 3, _, 5, 3, _, 4, _])
                {
                    date = year is >= 1000 and <= 9999 && month is >= 1 and <= 12 && day is >= 1 and <= 31
                        ? year * 10000 + month * 100 + day : 0;
                }
                else if (op is 0x82 or 0x83 or 0x85 && words[..i] is
                    [.., 3, var token, 5, 3, var message, 5, 3, _, 4, _] && (uint)message < 4096)
                {
                    int number = (uint)token < (uint)numbers.Length ? numbers[token] : 0;
                    // Give previously unnumbered messages their own address
                    // after the regular rows, without renumbering later lines.
                    string text = Text(token);
                    if (number == 0 && text.Length != 0) number = ++last;
                    points.Add(new(number, message, i * 4, date, Text(speaker), text));
                    speaker = -1;
                }
            }
            else if (cmd is not (1 or 2 or 3 or 6)) return points;
            literal = cmd == 3 ? op : -1;
        }
        return points;
    }
}

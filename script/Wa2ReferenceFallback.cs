// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

// Without a transcript, use only the mounted scripts and bundled scene titles.
internal static class Wa2ReferenceFallback
{
    public static Wa2ReferenceCatalog Create(string titles, Func<string, byte[]> readScript)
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

            var points = ReadMessages(readScript(id + ".bnr"));
            if (points.Count == 0) continue;
            catalog.Scenes.Add(new Wa2ReferenceScene(id, row[(comma + 1)..].Trim(), route, points));
            catalog.Count += points.Count;
        }
        if (catalog.Count == 0) throw new InvalidDataException("未找到可用的参考存档。");
        return catalog;
    }

    private static List<Wa2ReferencePoint> ReadMessages(ReadOnlySpan<byte> script)
    {
        var points = new List<Wa2ReferencePoint>();
        // LSCR stores little-endian words, native on both Intel and Apple Silicon.
        var words = MemoryMarshal.Cast<byte, int>(script);
        if (script.Length % 4 != 0 || words.Length < 3 || words[0] != 0x5243534c ||
            words[2] < 0 || words[1] != 12L + 8L * words[2]) return points;

        int date = 0;
        for (int i = words[1] / 4; i < words.Length; i++)
        {
            // Match literal arguments together with the call. Choice text uses
            // a different opcode and must never acquire a dialogue position.
            var code = words[i..];
            if (code is [3, _, 5, 3, >= 0 and < 4096, 5, 3, _, 4, 0x82 or 0x83 or 0x85, ..])
            {
                points.Add(new Wa2ReferencePoint(0, code[4], (i + 10) * 4, date, "", ""));
                i += 9;
            }
            else if (code is [5, 3, var year, 5, 3, var month, 5, 3, var day, 5, 3, _, 5, 3, _, 4, 0xcb, ..])
            {
                // Preserve the game's fictional leap day, but discard malformed years.
                date = year is >= 1000 and <= 9999 && month is >= 1 and <= 12 && day is >= 1 and <= 31
                    ? year * 10000 + month * 100 + day : 0;
                i += 16;
            }
        }
        return points;
    }
}

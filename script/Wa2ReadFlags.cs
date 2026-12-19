// SPDX-License-Identifier: Apache-2.0

using System;
using System.Collections.Generic;
using System.Linq;

// The original per-profile sys.sav reserves the space before CG flags for
// 4,096 bits per script. Keep this layout for old saves and route replays.
public static class Wa2ReadFlags
{
    private const int BytesPerScript = 512;
    private const int CgStart = 0x80000;

    public static bool TryLocate(int script, int message, out ulong offset, out byte mask)
    {
        offset = mask = 0;
        if ((uint)script >= CgStart / BytesPerScript || (uint)message >= BytesPerScript * 8) return false;
        offset = (ulong)(script * BytesPerScript + message / 8);
        mask = (byte)(0x80 >> (message % 8));
        return true;
    }

    public static Dictionary<string, int> ScriptSlots(string[] original, IEnumerable<string> resources)
    {
        // Keep every existing ordinal, including common sub-scripts. Append
        // extra chapters in stable order, independent of archive enumeration.
        var slots = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < original.Length; i++) slots.Add(original[i], i);
        foreach (string file in resources.Where(f => f.EndsWith(".bnr", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            slots.TryAdd(file[..^4], slots.Count);
        return slots;
    }
}

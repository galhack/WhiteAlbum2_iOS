// SPDX-License-Identifier: Apache-2.0
using System;
using System.IO;
using System.Text;

internal static class Wa2MacCover
{
    internal const string Default = "music_room";

    // Route filters group several story branches together in the archive.
    // Only select an ending illustration once the script has actually forked.
    private static string ForScene(string scene) => Wa2ReferenceCatalog.RouteFor(scene) switch
    {
        1 => Default,
        2 => scene == "2025" ? "ski" : "campus",
        3 => "koharu",
        4 => scene switch
        {
            "2401" or "2402" => "chiaki_dvd",
            "2413" => "chiaki_letter",
            _ => "chiaki"
        },
        5 => "mari",
        6 => "setsuna",
        7 => scene == "3024" ? "promise" : "strasbourg",
        8 => "kazusa",
        9 => "setsuna_te",
        10 => "kazusa_train",
        11 => "kazusa_river",
        12 => "setsuna_gate",
        _ => null
    };

    // Same numbered slots and in-file clock as LoadSaveMenu. Copies and
    // imported files may all have the same filesystem modification date.
    internal static string ForLatestSave(string directory)
    {
        if (!Directory.Exists(directory)) return Default;
        DateTime latest = DateTime.MinValue;
        string cover = Default;
        for (int i = 0; i < 100; i++)
        {
            string path = Path.Combine(directory, $"sav{i:D2}.sav");
            if (!File.Exists(path)) continue;
            try
            {
                using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (file.Length < 0x1b438) continue;
                using var reader = new BinaryReader(file);
                int year = reader.ReadInt32(), month = reader.ReadInt32();
                reader.ReadInt32(); // weekday
                var time = new DateTime(year, month, reader.ReadInt32(), reader.ReadInt32(),
                    reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
                if (time <= latest) continue;

                // Wa2GameSav stores a 256 x 144 RGB thumbnail before the script ID.
                file.Position = 32 + 256 * 144 * 3;
                string scene = Encoding.ASCII.GetString(reader.ReadBytes(8)).TrimEnd('\0');
                string candidate = ForScene(scene);
                if (candidate == null) continue;
                latest = time;
                cover = candidate;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentOutOfRangeException)
            {
                // An unreadable slot or malformed timestamp must never block launch.
            }
        }
        return cover;
    }
}

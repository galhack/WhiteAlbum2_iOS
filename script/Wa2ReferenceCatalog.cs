// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

// Indexes carry numeric script locations only. The transcript stays in the
// player's own folder, and is used only when it matches this exact index.
internal sealed record Wa2ReferencePoint(int CsvLine, int Message, int Position, int Date, string Speaker, string Text)
{
    public string DateLabel => Date > 0 ? $"{Date / 100 % 100}月{Date % 100}日" : "";
    public string Caption => Speaker.Length == 0 ? Text : $"{Speaker}  {Text}";
}

internal sealed record Wa2ReferenceScene(string Id, string Title, int Route, List<Wa2ReferencePoint> Lines);
internal readonly record struct Wa2ReferenceHit(Wa2ReferenceScene Scene, int Index)
{
    public Wa2ReferencePoint Point => Scene.Lines[Index];
    public string Key => $"{Scene.Id}:{Point.Message}:{Point.Position}";
}

internal sealed class Wa2ReferenceCatalog
{
    internal static readonly string[] Routes = {
        "全部路线", "IC　序章", "CC　共通线", "CC　小春线", "CC　千晶线", "CC　麻理线", "CC　雪菜线",
        "Coda　共通线", "Coda　冬马 TE", "Coda　雪菜 TE", "Coda　冬马 NE", "特典　冬马视角", "特典　雪菜视角"
    };
    public List<Wa2ReferenceScene> Scenes { get; } = new();
    public bool HasTranscript { get; private set; }
    public int Count { get; internal set; }

    public static int RouteFor(string id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 16 || id.Any(c => !char.IsAsciiDigit(c) && c != '_')
            || !int.TryParse(id.Split('_')[0], out int number)) return -1;
        return number switch
        {
            >= 1001 and <= 1013 => 1,
            >= 2001 and <= 2025 => 2, // 2025 and 3024 are separate endings of the shared chapters.
            >= 2301 and <= 2322 => 3,
            >= 2401 and <= 2413 => 4,
            >= 2501 and <= 2517 => 5,
            >= 2026 and <= 2033 => 6,
            >= 3001 and <= 3024 => 7,
            >= 3101 and <= 3111 => 8,
            >= 3201 and <= 3211 => 9,
            >= 3901 and <= 3909 => 10,
            >= 5000 and <= 5004 => 11,
            >= 5100 and <= 5104 => 12,
            _ => -1
        };
    }

    private static bool Matches(string path, string digest)
    {
        if (!File.Exists(path)) return false;
        using var stream = File.OpenRead(path);
        return string.Equals(Convert.ToHexString(SHA256.HashData(stream)), digest, StringComparison.OrdinalIgnoreCase);
    }

    private static string TranscriptPath(string folder)
    {
        string link = Path.Combine(folder, "source.txt");
        if (!File.Exists(link)) return "";
        string path = File.ReadAllText(link).Trim();
        if (path.Length == 0) return "";
        return path.StartsWith("~/", StringComparison.Ordinal)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path[2..])
            : Path.GetFullPath(path, folder);
    }

    public static Wa2ReferenceCatalog Load(string folder, string pack, string titleText = null, string csvPath = null)
    {
        var catalog = new Wa2ReferenceCatalog();
        using var stream = File.OpenRead(Path.Combine(folder, "index.json"));
        using var document = JsonDocument.Parse(stream);
        var root = document.RootElement;
        if (root.GetProperty("version").GetInt32() != 1 || !Matches(pack, root.GetProperty("pak_sha256").GetString()))
            throw new InvalidDataException("参考存档与当前剧本版本不符，请使用对应的简体中文本篇。");
        titleText ??= File.ReadAllText(Path.Combine(folder, "scene_titles.txt"));
        var titles = titleText.Split('\n').Skip(1)
            .Select(x => x.Split(',', 2)).Where(x => x.Length == 2).ToDictionary(x => x[0], x => x[1].Trim());
        var text = new Dictionary<(string, int), (string Speaker, string Body)>();
        try
        {
            string source = csvPath ?? TranscriptPath(folder);
            if (Matches(source, root.GetProperty("csv_sha256").GetString()))
            {
                // This version of the readable export has seven fields, one
                // physical line per row, with no commas in the first six.
                foreach (string row in File.ReadLines(source).Skip(1))
                {
                    string[] parts = row.Split(',', 7);
                    if (parts.Length != 7 || !int.TryParse(parts[3], out int line)) continue;
                    text[(parts[2], line)] = (parts[5].Trim(), parts[6].Trim('"').Replace("\"\"", "\"").Trim());
                }
                catalog.HasTranscript = text.Count > 0;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Missing or moved CSVs never invalidate a verified script position.
            text.Clear();
        }

        foreach (var scene in root.GetProperty("scenes").EnumerateArray())
        {
            string id = scene.GetProperty("id").GetString();
            int route = RouteFor(id);
            if (route < 0) continue;
            var lines = new List<Wa2ReferencePoint>();
            void Add(JsonElement values, int first)
            {
                int line = first == 0 ? 0 : values[0].GetInt32();
                int message = values[first].GetInt32(), position = values[first + 1].GetInt32();
                if ((uint)message >= 4096 || position < 8 || position % 4 != 0)
                    throw new InvalidDataException($"场景 {id} 的定位信息无效。");
                var row = text.GetValueOrDefault((id, line));
                lines.Add(new Wa2ReferencePoint(line, message, position, values[first + 2].GetInt32(),
                    row.Speaker ?? "", row.Body ?? ""));
            }
            foreach (var record in scene.GetProperty("lines").EnumerateArray()) Add(record, 1);
            if (scene.TryGetProperty("unmapped", out var missing))
                foreach (var row in missing.EnumerateArray()) Add(row, 0);
            if (lines.Count == 0 && scene.TryGetProperty("start", out var start)) Add(start, 0);
            if (lines.Count == 0) continue;
            lines.Sort((a, b) => a.Position.CompareTo(b.Position));
            catalog.Count += lines.Count;
            catalog.Scenes.Add(new Wa2ReferenceScene(id, titles.GetValueOrDefault(id, $"场景 {id}"), route, lines));
        }
        if (catalog.Count == 0) throw new InvalidDataException("未找到可用的参考存档。");
        return catalog;
    }

    // A route shows one named entry per script. A text query locates the
    // matching dialogue itself, including repeated lines on different paths.
    public List<Wa2ReferenceHit> Find(int route, string query)
    {
        var results = new List<Wa2ReferenceHit>();
        string[] words = query.Trim().Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        foreach (var scene in Scenes)
        {
            if (route > 0 && route != scene.Route) continue;
            bool InHeading(string word) => scene.Title.Contains(word, StringComparison.OrdinalIgnoreCase)
                || scene.Id.Contains(word, StringComparison.OrdinalIgnoreCase);
            if (words.All(InHeading))
            {
                results.Add(new(scene, 0));
                continue;
            }
            string[] terms = words.Where(w => !InHeading(w)).ToArray();
            for (int i = 0; i < scene.Lines.Count; i++)
            {
                var line = scene.Lines[i];
                bool match = true;
                foreach (string term in terms)
                {
                    if (line.Text.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || line.Speaker.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || (term.Contains(':') && term == $"{scene.Id}:{line.CsvLine}")) continue;
                    match = false;
                    break;
                }
                if (match) results.Add(new(scene, i));
            }
        }
        return results;
    }
}

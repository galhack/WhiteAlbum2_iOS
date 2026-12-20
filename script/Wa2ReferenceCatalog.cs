// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

internal sealed record Wa2ReferencePoint(int LineNumber, int Message, int Position, int Date, string Speaker, string Text)
{
    public string DateLabel => Date > 0 ? $"{Date / 100 % 100}月{Date % 100}日" : "";
    public string Caption => Speaker.Length == 0 ? Text : $"{Speaker}  {Text}";
}

internal sealed record Wa2ReferenceScene(string Id, string Title, int Route, List<Wa2ReferencePoint> Lines);
internal readonly record struct Wa2ReferenceHit(Wa2ReferenceScene Scene, int Index, int Lead = -1)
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
    private readonly Lazy<Wa2ReferenceSearch> _search;

    internal Wa2ReferenceCatalog() => _search = new(() => new Wa2ReferenceSearch(Scenes));

    public bool HasTranscript { get; internal set; }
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

    // Both menu entry points use this same literal-first policy. In the UI
    // the two stages can run separately so exact matches stay immediate.
    internal List<Wa2ReferenceHit> Suggest(int route, string query, CancellationToken cancel = default)
    {
        if (!Wa2ReferenceSearch.CanSuggest(query)) return new();
        cancel.ThrowIfCancellationRequested();
        return _search.Value.Suggest(route, query, cancel);
    }

    // A route shows one named entry per script. A text query locates the
    // matching dialogue itself, including repeated lines on different paths.
    public List<Wa2ReferenceHit> Find(int route, string query, bool exactOnly = false)
    {
        var results = new List<Wa2ReferenceHit>();
        // Accept an IME's full-width digits and colon for a literal ID.
        if (query.Any(c => c is '：' or '＿' or >= '０' and <= '９') && !query.Any(char.IsLetter))
            query = query.Normalize(System.Text.NormalizationForm.FormKC);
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
                        || (line.LineNumber > 0 && term.Contains(':') && term == $"{scene.Id}:{line.LineNumber}")) continue;
                    match = false;
                    break;
                }
                if (match) results.Add(new(scene, i));
            }
        }
        return exactOnly || results.Count > 0 ? results : Suggest(route, query);
    }
}

// SPDX-License-Identifier: Apache-2.0
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// The catalog owns the real replay points. This read-only index can only
// return those points, and is used only when the literal search was empty.
internal sealed class Wa2ReferenceSearch
{
    internal const int Limit = 6;
    private const int MaxLength = 80;
    private const int MaxGap = 7;
    private readonly record struct Row(string Text, ulong Mask, string Voice, int Previous, int Group);
    private sealed record Chapter(Wa2ReferenceScene Scene, string Title, Row[] Rows);
    private readonly Chapter[] _chapters;

    // A mask collision only costs an extra distance check. A missing bit
    // proves at least one edit is needed without comparing every substring.
    private static ulong Mask(string text)
    {
        ulong mask = 0;
        foreach (char c in text) mask |= 1UL << c;
        return mask;
    }

    private static string Fold(string text)
    {
        if (text.Length == 0) return "";
        var b = new StringBuilder(text.Length);
        foreach (char c in text.Normalize(NormalizationForm.FormKC))
            if (char.IsLetterOrDigit(c)) b.Append(c switch
            {
                '曽' => '曾', '毎' => '每', '緒' => '绪', '馬' => '马', '紗' => '纱',
                '穂' => '穗', '楽' => '乐', _ => char.ToLowerInvariant(c)
            });
        return b.ToString();
    }

    // Only the short query goes through the system transliterator. It
    // handles traditional input without a bundled dictionary or service.
    private static string Simplify(string text)
    {
#if GODOT_MACOS || !GODOT
        if (!OperatingSystem.IsMacOS()) return text;
        const string cf = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
        [DllImport(cf)] static extern nint CFStringCreateMutable(nint allocator, nint maxLength);
        [DllImport(cf, CharSet = CharSet.Unicode)] static extern void CFStringAppendCharacters(nint str, string chars, nint length);
        [DllImport(cf)] static extern byte CFStringTransform(nint str, nint range, nint transform, byte reverse);
        [DllImport(cf)] static extern nint CFStringGetLength(nint str);
        [DllImport(cf)] static extern ushort CFStringGetCharacterAtIndex(nint str, nint index);
        [DllImport(cf)] static extern void CFRelease(nint obj);

        const string id = "Traditional-Simplified";
        nint input = CFStringCreateMutable(0, 0);
        nint transform = CFStringCreateMutable(0, 0);
        try
        {
            if (input == 0 || transform == 0) return text;
            CFStringAppendCharacters(input, text, text.Length);
            CFStringAppendCharacters(transform, id, id.Length);
            if (CFStringTransform(input, 0, transform, 0) == 0) return text;
            int length = checked((int)CFStringGetLength(input));
            var result = new char[length];
            for (int i = 0; i < length; i++) result[i] = (char)CFStringGetCharacterAtIndex(input, i);
            return new string(result);
        }
        finally
        {
            if (input != 0) CFRelease(input);
            if (transform != 0) CFRelease(transform);
        }
#else
        return text;
#endif
    }

    internal static bool CanSuggest(string text) =>
        text.Length <= 2 * MaxLength && text.Any(char.IsLetter) && text.Count(char.IsLetterOrDigit) >= 3;

    internal Wa2ReferenceSearch(IEnumerable<Wa2ReferenceScene> scenes)
    {
        _chapters = scenes.Select(scene =>
        {
            var rows = new Row[scene.Lines.Count];
            var last = new Dictionary<string, int>();
            int group = 0;
            for (int i = 0; i < rows.Length; i++)
            {
                var p = scene.Lines[i];
                if (i == 0 || p.LineNumber == 0 || scene.Lines[i - 1].LineNumber + 1 != p.LineNumber ||
                    scene.Lines[i - 1].Date != p.Date || scene.Lines[i - 1].Position >= p.Position ||
                    scene.Lines[i - 1].Text.Length == 0)
                {
                    last.Clear();
                    group++;
                }
                string voice = Fold(p.Speaker), body = Fold(p.Text);
                int before = last.GetValueOrDefault(voice, -1);
                if (voice.Length > 0) last[voice] = i;
                rows[i] = new(body, Mask(body), voice, i - before <= MaxGap ? before : -1, group);
            }
            return new Chapter(scene, Fold(scene.Title), rows);
        }).ToArray();
    }

    // Edits dominate. Only ties use the form of the match and its distance
    // from the start of the line. Preserve script order for equal scores.
    private readonly record struct Match(Chapter Chapter, int Index, int Lead, int Edits, int Penalty)
    {
        public int First => Lead >= 0 ? Lead : Index;
        public int Cost => 100 * Edits + Penalty;
        public Wa2ReferenceHit Hit => new(Chapter.Scene, Index, Lead);
    }

    internal List<Wa2ReferenceHit> Suggest(int route, string input, CancellationToken cancel)
    {
        var text = Fold(input);
        if (text.Length is < 3 or > MaxLength) return new();
        var matches = Collect(route, text, cancel);
        // A system conversion may change an already simplified character.
        // Keep both spellings and let the closer one win.
        string simplified = Simplify(input);
        if (simplified != input && Fold(simplified) is { Length: >= 3 and <= MaxLength } variant && variant != text)
            matches.AddRange(Collect(route, variant, cancel));
        if (matches.Count == 0 && text.Length >= 9)
        {
            matches = Fragments(route, input, cancel);
            if (simplified != input) matches.AddRange(Fragments(route, simplified, cancel));
        }
        if (matches.Count == 0) return new();

        int best = matches.Min(x => x.Cost);
        bool weak = text.Length <= 5 || text.Length <= 7 && best >= 200;
        int limit = weak ? 3 : Limit;
        var close = matches.Where(x => x.Cost <= best + 35).OrderBy(x => x.Cost);
        if (weak && close.Take(Limit * 2 + 1).Count() > Limit * 2) return new();
        var result = new List<Wa2ReferenceHit>(limit);
        // Never pad a page with weaker matches. Suppress overlapping joins,
        // but keep identical dialogue from distinct places in the story.
        foreach (var match in close)
        {
            if (result.Any(hit => hit.Scene == match.Chapter.Scene &&
                (hit.Lead >= 0 ? hit.Lead : hit.Index) <= match.Index && hit.Index >= match.First)) continue;
            result.Add(match.Hit);
            if (result.Count == limit) break;
        }
        return result;
    }

    private List<Match> Collect(int route, string query, CancellationToken cancel)
    {
        var matches = new List<Match>();
        int length = query.Length;
        int allowance = length switch { < 4 => 0, < 6 => 1, < 15 => 2, < 20 => 3, _ => 4 };
        if (query.Distinct().Count() <= 2) allowance = 0;
        ulong wanted = Mask(query);

        foreach (var chapter in _chapters)
        {
            cancel.ThrowIfCancellationRequested();
            if (route > 0 && chapter.Scene.Route != route) continue;
            if (chapter.Title.Length >= length - allowance && BitOperations.PopCount(wanted & ~Mask(chapter.Title)) <= allowance)
            {
                var title = Align(query, chapter.Title);
                if (title.Edits <= allowance) matches.Add(new(chapter, 0, -1, title.Edits, 8));
            }
            var rows = chapter.Rows;
            for (int i = 0; i < rows.Length; i++)
            {
                if ((i & 255) == 0) cancel.ThrowIfCancellationRequested();
                var row = rows[i];
                if (row.Text.Length == 0) continue;
                var best = new Match(chapter, i, -1, allowance + 1, 0);
                if (row.Text.Length >= length - allowance && BitOperations.PopCount(wanted & ~row.Mask) <= allowance)
                {
                    var span = Align(query, row.Text);
                    if (span.Edits <= allowance)
                        best = new(chapter, i, -1, span.Edits, Math.Abs(span.End - span.Start - length) * 3 +
                            (span.Start == 0 ? 0 : 2) + (span.End == row.Text.Length ? 0 : 1));
                }
                if (row.Voice.Length > 0 && length >= row.Voice.Length + 3 && query.StartsWith(row.Voice, StringComparison.Ordinal))
                {
                    var rest = query.AsSpan(row.Voice.Length);
                    var part = Align(rest, row.Text);
                    if (part.Edits <= Math.Min(allowance, rest.Length / 4) && part.Edits < best.Edits)
                        best = new(chapter, i, -1, part.Edits, 12);
                }
                if (length >= 4 && best.Edits > 0)
                {
                    if (row.Previous >= 0) Join(row.Previous, true);
                    if (i > 0 && i - 1 != row.Previous && rows[i - 1].Group == row.Group) Join(i - 1, false);
                }
                if (best.Edits <= allowance) matches.Add(best);

                void Join(int previous, bool sameSpeaker)
                {
                    var lead = rows[previous];
                    if (BitOperations.PopCount(wanted & ~(lead.Mask | row.Mask)) > allowance) return;
                    int left = Math.Min(lead.Text.Length, length + allowance);
                    int right = Math.Min(row.Text.Length, length + allowance);
                    if (left + right < length - allowance) return;
                    Span<char> joined = stackalloc char[left + right];
                    lead.Text.AsSpan(lead.Text.Length - left).CopyTo(joined);
                    row.Text.AsSpan(0, right).CopyTo(joined[left..]);
                    var span = Align(query, joined);
                    if (span.Start >= left || span.End <= left || span.Edits > allowance) return;
                    // One incidental character on either side often points to
                    // the wrong line. Require evidence on both sides for typos.
                    if (span.Edits > 0 && (left - span.Start < 2 || span.End - left < 2)) return;
                    int penalty = (sameSpeaker ? 5 : 19) + i - previous +
                        (span.Start == 0 && left == lead.Text.Length ? 0 : 8);
                    var pair = new Match(chapter, i, previous, span.Edits, penalty);
                    if (pair.Cost < best.Cost) best = pair;
                }
            }
        }
        return matches;
    }

    // Only combine independently matched fragments in the same script run.
    // An unmatched clause alone is not enough to suggest a scene.
    private List<Match> Fragments(int route, string input, CancellationToken cancel)
    {
        var parts = new List<string>();
        foreach (string sentence in input.Split(['。', '！', '？', '!', '?', '.', '…', ';', '；', '\n']))
        {
            var chunks = sentence.Split([',', '，', '、', ' ', '　', '\t'], StringSplitOptions.RemoveEmptyEntries)
                                 .Select(Fold).ToArray();
            for (int i = 0; i < chunks.Length; i++)
            {
                string part = chunks[i];
                if (part.Length < 4 && i + 1 < chunks.Length) part += chunks[++i];
                if (part.Length >= 4 && !parts.Contains(part)) parts.Add(part);
            }
        }
        var pairs = new List<Match>();
        if (parts.Count < 2 || parts.Any(x => x.Length > MaxLength)) return pairs;
        var found = parts.Take(4).Select(s => Collect(route, s, cancel)
            .OrderBy(x => x.Cost).Take(64).ToArray()).ToArray();
        for (int a = 0; a < found.Length; a++)
        for (int b = a + 1; b < found.Length; b++)
        foreach (var first in found[a])
        foreach (var second in found[b])
        {
            if (first.Chapter != second.Chapter) continue;
            bool ordered = first.Index < second.First;
            var (x, y) = ordered ? (first, second) : (second, first);
            if (x.Index >= y.First || y.Index - x.First > 13) continue;
            var rows = x.Chapter.Rows;
            if (rows[x.Index].Group != rows[y.Index].Group) continue;
            pairs.Add(x with { Edits = x.Edits + y.Edits, Penalty = (ordered ? 0 : 8) +
                y.Index - x.First + (x.Penalty + y.Penalty) / 4 });
        }
        return pairs;
    }

    // Minimum edit distance to a substring. The first column is free so
    // starting mid-sentence has no cost. Keep only three columns, including
    // the one needed to treat transposed adjacent characters as one edit.
    private readonly record struct SpanMatch(int Edits, int Start, int End);
    private readonly record struct Cell(int Edits, int Start)
    {
        public Cell Plus(int extra = 1) => new(Edits + extra, Start);
        public Cell Better(Cell other) => other.Edits < Edits ? other : this;
    }

    private static SpanMatch Align(ReadOnlySpan<char> query, ReadOnlySpan<char> text)
    {
        int n = query.Length, exact = text.IndexOf(query);
        if (exact >= 0) return new(0, exact, exact + n);
        Span<Cell> older = stackalloc Cell[n + 1], last = stackalloc Cell[n + 1], next = stackalloc Cell[n + 1];
        for (int i = 0; i <= n; i++) last[i] = new(i, 0);
        var best = new SpanMatch(n, 0, 0);
        for (int j = 1; j <= text.Length; j++)
        {
            next[0] = new(0, j);
            for (int i = 1; i <= n; i++)
            {
                var c = last[i - 1].Plus(query[i - 1] == text[j - 1] ? 0 : 1)
                    .Better(last[i].Plus()).Better(next[i - 1].Plus());
                if (i > 1 && j > 1 && query[i - 1] == text[j - 2] && query[i - 2] == text[j - 1])
                    c = c.Better(older[i - 2].Plus());
                next[i] = c;
            }
            var end = next[n];
            if (end.Edits < best.Edits || end.Edits == best.Edits && j - end.Start > best.End - best.Start)
                best = new(end.Edits, end.Start, j);
            var temp = older;
            older = last;
            last = next;
            next = temp;
        }
        return best;
    }
}

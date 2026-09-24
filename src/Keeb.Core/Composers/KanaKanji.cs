using System.Globalization;
using System.Text.RegularExpressions;

namespace Keeb.Core.Composers;

/// <summary>Kana helpers shared by every Japanese layout and composer.</summary>
public static class Kana
{
    public static string ToKatakana(string s) => new(s.Select(c => c is >= 'ぁ' and <= 'ゖ' or 'ゝ' or 'ゞ' ? (char)(c + 0x60) : c).ToArray());
    public static string ToHiragana(string s) => new(s.Select(c => c is >= 'ァ' and <= 'ヶ' or 'ヽ' or 'ヾ' ? (char)(c - 0x60) : c).ToArray());

    // The ゛゜小 key: each group cycles plain -> voiced -> semi-voiced / small -> plain.
    static readonly string[] Groups =
    [
        "かが", "きぎ", "くぐ", "けげ", "こご", "さざ", "しじ", "すず", "せぜ", "そぞ", "ただ", "ちぢ", "つっづ", "てで", "とど",
        "はばぱ", "ひびぴ", "ふぶぷ", "へべぺ", "ほぼぽ", "あぁ", "いぃ", "うぅゔ", "えぇ", "おぉ", "やゃ", "ゆゅ", "よょ", "わゎ",
    ];
    static readonly Dictionary<char, char> Next = BuildCycle();

    static Dictionary<char, char> BuildCycle()
    {
        var next = new Dictionary<char, char>();
        foreach (var g in Groups.Concat(Groups.Select(ToKatakana)))
            for (int i = 0; i < g.Length; i++) next[g[i]] = g[(i + 1) % g.Length];
        return next;
    }

    /// <summary>か→が→か, は→ば→ぱ→は, つ→っ→づ→つ. Other characters are returned unchanged.</summary>
    public static char Cycle(char c) => Next.GetValueOrDefault(c, c);
}

/// <summary>
/// Reading → candidates, for kana→kanji, pinyin→hanzi and Cangjie codes. Candidates keep file order (cost order),
/// and learned picks move up.
/// </summary>
public sealed class ConversionDictionary
{
    readonly Dictionary<string, List<string>> map = [];
    readonly Dictionary<(string, string), int> learned = [];
    public int MaxReadingLength { get; private set; }
    public int Count => map.Count;

    public void Add(string reading, string surface)
    {
        if (reading.Length == 0 || surface.Length == 0) return;
        var list = map.TryGetValue(reading, out var l) ? l : map[reading] = [];
        if (!list.Contains(surface)) list.Add(surface);
        MaxReadingLength = Math.Max(MaxReadingLength, reading.Length);
    }

    public IReadOnlyList<string> Lookup(string reading)
    {
        if (!map.TryGetValue(reading, out var list)) return [];
        if (learned.Count == 0) return list;
        return [.. list.Select((s, i) => (s, i)).OrderByDescending(x => learned.GetValueOrDefault((reading, x.s))).ThenBy(x => x.i).Select(x => x.s)];
    }

    public void Learn(string reading, string surface) => learned[(reading, surface)] = learned.GetValueOrDefault((reading, surface)) + 1;

    /// <summary>"reading&lt;TAB&gt;surface[&lt;TAB&gt;cost]" (the bundled format, also Cangjie "code&lt;TAB&gt;char"). Lower cost first.</summary>
    public static ConversionDictionary ParseTsv(string text)
    {
        var rows = new List<(string R, string S, long Cost, int Line)>();
        int n = 0;
        foreach (var line in text.Split('\n'))
        {
            var p = line.TrimEnd('\r').Split('\t');
            if (p.Length < 2 || line.StartsWith('#')) continue;
            rows.Add((p[0], p[1], p.Length > 2 && long.TryParse(p[2], out var c) ? c : 0, n++));
        }
        var d = new ConversionDictionary();
        foreach (var r in rows.OrderBy(r => r.Cost).ThenBy(r => r.Line)) d.Add(r.R, r.S);
        return d;
    }

    /// <summary>SKK-JISYO: "よみ /候補1/候補2;注釈/". Annotations are stripped.</summary>
    public static ConversionDictionary ParseSkk(string text)
    {
        var d = new ConversionDictionary();
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith(';')) continue;
            int sp = line.IndexOf(" /", StringComparison.Ordinal);
            if (sp <= 0) continue;
            var reading = line[..sp];
            // ponytail: okuri-ari entries ("おおきi") need the okurigana from the next keystrokes; only okuri-nasi is used.
            if (reading[^1] is >= 'a' and <= 'z') continue;
            foreach (var cand in line[(sp + 2)..].TrimEnd('\r', '/').Split('/'))
                d.Add(reading, cand.Split(';')[0]);
        }
        return d;
    }

    /// <summary>CC-CEDICT: "trad simp [pin1 yin1] /gloss/". Keyed by toneless pinyin, simplified form.</summary>
    public static ConversionDictionary ParseCedict(string text)
    {
        var d = new ConversionDictionary();
        var rx = new Regex(@"^\S+ (\S+) \[([^\]]+)\]");
        foreach (var line in text.Split('\n'))
            if (!line.StartsWith('#') && rx.Match(line) is { Success: true } m)
                d.Add(Regex.Replace(m.Groups[2].Value.ToLowerInvariant().Replace("u:", "v"), @"[\d\s]", ""), m.Groups[1].Value);
        return d;
    }
}

/// <summary>
/// Conversion input: the reading (kana, pinyin, Cangjie code) composes, then Convert (or space) segments it by greedy
/// longest-prefix lookup and shows each segment's best candidate. Convert again cycles the focused segment; picking a
/// candidate commits that segment; Enter commits all. An optional inner composer (romaji→kana, zhuyin→pinyin) feeds
/// the reading. Kana layouts always get hiragana and katakana candidates.
/// </summary>
public sealed class KanaKanji(ConversionDictionary dictionary, IComposer? inner = null, bool spaceCommits = false, bool kanaFallbacks = true) : IComposer
{
    sealed class Segment(string reading, List<string> candidates)
    {
        public string Reading = reading;
        public List<string> Candidates = candidates;
        public int Choice;
        public string Text => Candidates[Choice];
    }

    string reading = "";
    List<Segment>? segments;

    public ConversionDictionary Dictionary => dictionary;
    public bool Converting => segments is not null;
    string Pending => reading + (inner?.Composing ?? "");

    public string Composing => segments is null ? Pending : string.Concat(segments.Select(s => s.Text));

    public IReadOnlyList<string> Candidates => segments is not null ? segments[0].Candidates
        : Pending.Length > 0 ? Split(Pending)[0].Candidates : [];

    List<string> Fallbacks(string r) => kanaFallbacks ? [Kana.ToHiragana(r), Kana.ToKatakana(r)] : [r];

    List<Segment> Split(string text)
    {
        var result = new List<Segment>();
        int i = 0, unmatched = -1;
        while (i < text.Length)
        {
            int len = Math.Min(dictionary.MaxReadingLength, text.Length - i);
            for (; len > 0; len--)
                if (dictionary.Lookup(Kana.ToHiragana(text.Substring(i, len))).Count > 0) break;
            if (len == 0) { if (unmatched < 0) unmatched = i; i++; continue; }
            if (unmatched >= 0) { var u = text[unmatched..i]; result.Add(new(u, Fallbacks(u))); unmatched = -1; }
            var r = text.Substring(i, len);
            result.Add(new(r, [.. dictionary.Lookup(Kana.ToHiragana(r)).Concat(Fallbacks(r)).Distinct()]));
            i += len;
        }
        if (unmatched >= 0) { var u = text[unmatched..]; result.Add(new(u, Fallbacks(u))); }
        return result;
    }

    public string Input(string text, long ms)
    {
        if (text == " ")
        {
            if (Pending.Length == 0 && segments is null) return " ";
            if (spaceCommits) { if (segments is null) Convert(); return Flush(); }
            Convert();
            return "";
        }
        var commit = segments is not null ? Flush() : "";
        if (inner is not null) reading += inner.Input(text, ms);
        else if (text.All(c => char.IsLetter(c) || c == 'ー')) reading += text;
        else commit += Flush() + text;
        return commit;
    }

    public void Convert()
    {
        if (segments is not null) { var s = segments[0]; s.Choice = (s.Choice + 1) % s.Candidates.Count; return; }
        if (inner is not null) reading += inner.Flush();
        if (reading.Length > 0) segments = Split(reading);
    }

    public string Pick(int index)
    {
        if (segments is null)
        {
            if (inner is not null) reading += inner.Flush();
            if (reading.Length == 0) return "";
            segments = Split(reading);
        }
        var seg = segments[0];
        seg.Choice = Math.Clamp(index, 0, seg.Candidates.Count - 1);
        dictionary.Learn(Kana.ToHiragana(seg.Reading), seg.Text);
        reading = reading[seg.Reading.Length..];
        segments.RemoveAt(0);
        if (segments.Count == 0) segments = null;
        return seg.Text;
    }

    /// <summary>The ゛゜小 key: cycles the last composing kana. False when there is nothing to cycle.</summary>
    public bool CycleLast()
    {
        if (segments is not null || inner is not null || reading.Length == 0) return false;
        reading = reading[..^1] + Kana.Cycle(reading[^1]);
        return true;
    }

    public bool Backspace()
    {
        if (segments is not null) { segments = null; return true; }
        if (inner?.Backspace() == true) return true;
        if (reading.Length == 0) return false;
        reading = reading[..StringInfo.ParseCombiningCharacters(reading)[^1]];
        return true;
    }

    public string Flush()
    {
        string text;
        if (segments is not null)
        {
            foreach (var s in segments) dictionary.Learn(Kana.ToHiragana(s.Reading), s.Text);
            text = string.Concat(segments.Select(s => s.Text));
        }
        else text = reading + (inner?.Flush() ?? "");
        segments = null;
        reading = "";
        return text;
    }
}

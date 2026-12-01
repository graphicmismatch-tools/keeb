using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace Keeb.Core;

/// <summary>Unicode-aware word helpers. Nothing here assumes [a-z].</summary>
public static class Words
{
    public static bool IsMark(char c) => char.GetUnicodeCategory(c)
        is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    public static bool IsWordChar(char c) => char.IsLetter(c) || IsMark(c);

    public static bool IsApostrophe(char c) => c is '\'' or '’';

    /// <summary>User-perceived characters (grapheme clusters).</summary>
    public static List<string> Graphemes(string s)
    {
        var list = new List<string>();
        var e = StringInfo.GetTextElementEnumerator(s);
        while (e.MoveNext()) list.Add(e.GetTextElement());
        return list;
    }

    /// <summary>The word that ends at the end of the text. An apostrophe counts only between two word chars.</summary>
    public static string LastWord(string text)
    {
        int i = text.Length;
        while (i > 0 && (IsWordChar(text[i - 1]) ||
               (IsApostrophe(text[i - 1]) && i < text.Length && IsWordChar(text[i]) && i > 1 && IsWordChar(text[i - 2]))))
            i--;
        return text[i..];
    }

    /// <summary>"pt-BR" -> "pt".</summary>
    public static string PrimaryTag(string language) => language.Split('-', '_')[0].ToLowerInvariant();

    public static CultureInfo Culture(string language)
    {
        try { return CultureInfo.GetCultureInfo(language); }
        catch (CultureNotFoundException) { return CultureInfo.InvariantCulture; }
    }

    public static string Upper(string s, string language) => Culture(language).TextInfo.ToUpper(s);
    public static string Lower(string s, string language) => Culture(language).TextInfo.ToLower(s);

    /// <summary>The Util.ToggleCase cycle: lower → UPPER → Title Case → lower. Anything mixed goes to lower first.</summary>
    public static string CycleCase(string s, string language)
    {
        var ti = Culture(language).TextInfo;
        string lower = ti.ToLower(s), upper = ti.ToUpper(s);
        if (s == lower && s != upper) return upper;
        if (s == upper && s != lower) return ti.ToTitleCase(lower);
        return lower;
    }

    /// <summary>
    /// Lower-case, then drop the marks that come from decomposing precomposed letters (é -> e, ü -> u).
    /// Standalone marks such as the Devanagari virama are kept, and Hangul syllables survive (FormC).
    /// </summary>
    public static string Fold(string s, string language = "")
    {
        var sb = new StringBuilder(s.Length);
        foreach (var rune in Lower(s, language).EnumerateRunes())
        {
            var d = rune.ToString().Normalize(NormalizationForm.FormD);
            if (d.Length == rune.Utf16SequenceLength) { sb.Append(rune.ToString()); continue; }
            foreach (char c in d) if (!IsMark(c)) sb.Append(c);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>No spaces between words: autocorrect-on-space makes no sense.</summary>
    public static bool IsNoSpaceLanguage(string language) =>
        PrimaryTag(language) is "th" or "ja" or "zh" or "lo" or "km" or "my";
}

/// <summary>
/// A word list: word to frequency, with a trie over folded (lower-case, accent-free) words for prefix completion,
/// plus user words that grow with learning.
/// </summary>
public sealed class Dictionary
{
    sealed class Node
    {
        public Dictionary<char, Node>? Kids;
        public List<string>? Words; // original spellings that fold to this node
    }

    /// <summary>
    /// Takes a word out of the trie, and the nodes only it needed: left in, they'd still be walked on every keystroke,
    /// and every word ever learned and dropped would keep making typing slower.
    /// </summary>
    void Unlink(string lower)
    {
        var path = new List<(Node Node, char C)>();
        var node = root;
        foreach (char c in folded[lower]) { path.Add((node, c)); node = node.Kids![c]; }
        node.Words!.Remove(lower);
        if (node.Words.Count == 0) node.Words = null;
        for (int i = path.Count - 1; i >= 0; i--)
        {
            var (parent, c) = path[i];
            var kid = parent.Kids![c];
            if (kid.Words is not null || kid.Kids is { Count: > 0 }) break;
            parent.Kids.Remove(c);
            if (parent.Kids.Count == 0) parent.Kids = null;
        }
    }

    /// <summary>How many nodes the trie has (for tests: dropped words take theirs with them).</summary>
    internal int NodeCount()
    {
        int n = 0;
        var stack = new Stack<Node>([root]);
        while (stack.TryPop(out var x)) { n++; if (x.Kids is not null) foreach (var k in x.Kids.Values) stack.Push(k); }
        return n;
    }

    readonly Node root = new();
    readonly Dictionary<string, long> freq = new(StringComparer.Ordinal);   // lower-case word -> base frequency
    readonly Dictionary<string, string> spelling = new(StringComparer.Ordinal); // lower-case -> as listed
    readonly Dictionary<string, int> user = new(StringComparer.Ordinal);    // lower-case -> times learned
    readonly Dictionary<string, long> lastUse = new(StringComparer.Ordinal); // lower-case -> when last learned (useClock)
    long useClock;
    readonly Dictionary<string, string> folded = new(StringComparer.Ordinal);  // lower-case -> Fold(word), for swipe
    readonly Dictionary<string, Dictionary<string, long>> pairs = new(StringComparer.Ordinal);     // lower prev -> lower next -> weight
    readonly Dictionary<string, Dictionary<string, int>> userPairs = new(StringComparer.Ordinal);  // lower prev -> lower next -> times
    long total;
    Dictionary? learnInto; // a bilingual merge also learns into the main language's own list, which is the one that gets saved

    /// <summary>Bumped on every change, so callers can cache query results (and know when there's something to save).</summary>
    public int Version { get; private set; }

    public string Language { get; }
    public int Count => spelling.Count;

    public Dictionary(string language) => Language = language;

    /// <summary>Lines of "word&lt;TAB&gt;frequency" (a space also works). Blank and '#' lines are skipped.</summary>
    public static Dictionary Parse(string text, string language)
    {
        var d = new Dictionary(language);
        foreach (var raw in text.AsSpan().EnumerateLines())
        {
            var line = raw.Trim();
            if (line.IsEmpty || line[0] == '#') continue;
            int sep = line.IndexOfAny('\t', ' ');
            if (sep < 0) d.Add(line.ToString(), 1);
            else if (long.TryParse(line[(sep + 1)..].Trim(), out var f)) d.Add(line[..sep].ToString(), f);
        }
        return d;
    }

    /// <summary>
    /// AOSP / HeliBoard "combined" word lists (" word=foo,f=123"), f being a 0..255 log frequency.
    /// Bigrams (indented "  bigram=next,f=N" lines under their word) become word pairs for next-word prediction.
    /// Shortcut, not_a_word and possibly_offensive entries are skipped.
    /// </summary>
    public static Dictionary ParseAospCombined(string text, string language)
    {
        var d = new Dictionary(language);
        string? prev = null;
        var bigrams = new List<(string, string, long)>(); // added last: a bigram's word is often listed further down
        foreach (var raw in text.AsSpan().EnumerateLines())
        {
            var line = raw.ToString();
            bool bigram = line.StartsWith("  bigram=");
            if (!bigram && !line.StartsWith(" word=")) continue;
            var kv = line.Trim().Split(',').Select(p => p.Trim().Split('=', 2)).Where(p => p.Length == 2)
                .GroupBy(p => p[0]).ToDictionary(g => g.Key, g => g.First()[1]);
            int.TryParse(kv.GetValueOrDefault("f"), out var f);
            if (bigram) { if (prev is not null && f > 0) bigrams.Add((prev, kv["bigram"], f)); continue; }
            prev = null;
            if (kv.GetValueOrDefault("not_a_word") == "true" || kv.GetValueOrDefault("possibly_offensive") == "true") continue;
            if (f > 0) { d.Add(kv["word"], (long)Math.Round(Math.Exp(f * Math.Log(1e6) / 255))); prev = kv["word"]; }
        }
        foreach (var (p, n, w) in bigrams) d.AddPair(p, n, w);
        return d;
    }

    public void Add(string word, long frequency)
    {
        var lower = Words.Lower(word, Language);
        if (spelling.TryGetValue(lower, out var existing) && existing != lower && word == lower) spelling[lower] = word;
        if (!spelling.ContainsKey(lower))
        {
            spelling[lower] = word;
            var node = root;
            foreach (char c in folded[lower] = Words.Fold(word, Language))
                node = (node.Kids ??= []).TryGetValue(c, out var n) ? n : (node.Kids[c] = new Node());
            (node.Words ??= []).Add(lower);
        }
        freq[lower] = freq.GetValueOrDefault(lower) + frequency;
        total += frequency;
        Version++;
    }

    /// <summary>What one learned use is worth: the average frequency of a listed word.</summary>
    long UserUnit => Math.Max(1, total / Math.Max(1, freq.Count));

    public long Frequency(string word) => FrequencyOf(Words.Lower(word, Language));

    long FrequencyOf(string lower) => freq.GetValueOrDefault(lower) + user.GetValueOrDefault(lower) * UserUnit;

    /// <summary>Exact (case-insensitive, accent-sensitive) membership, including learned words.</summary>
    public bool Contains(string word) => Frequency(word) > 0;

    /// <summary>All words as listed, with effective frequency.</summary>
    public IEnumerable<(string Word, long Freq)> All => spelling.Select(kv => (kv.Value, FrequencyOf(kv.Key)));

    /// <summary>Like All, plus each word's lower-case and folded forms, so hot loops don't recompute them.</summary>
    internal IEnumerable<(string Word, string Lower, string Folded, long Freq)> Entries =>
        spelling.Select(kv => (kv.Value, kv.Key, folded[kv.Key], FrequencyOf(kv.Key)));

    /// <summary>
    /// The entries whose folded form is within <paramref name="max"/> of the folded typed word, walking the trie and
    /// skipping every subtree that can't get there. The distance here is a lower bound of Distance (any mismatch
    /// 0.5 for letters that may be neighbors (all of them without <paramref name="adjacentFolded"/>) and 1 otherwise, accents
    /// free, transposition 0.7), so nothing Distance would accept is missed; callers compute the exact one.
    /// </summary>
    internal List<(string Word, string Lower, string Folded, long Freq)> Near(string typed, float max, Func<char, char, bool>? adjacentFolded = null)
    {
        var t = Words.Fold(typed, Language);
        int n = t.Length;
        var found = new List<(string, string, string, long)>();
        // One row per depth, reused: the walk is depth-first. A word can't be longer than typed + max.
        var rows = new float[n + (int)max + 2][];
        for (int d = 0; d < rows.Length; d++) rows[d] = new float[n + 1];
        for (int j = 0; j <= n; j++) rows[0][j] = j;
        Visit(root, 0, float.PositiveInfinity, '\0');
        return found;

        void Visit(Node node, int depth, float aboveMin, char last)
        {
            var row = rows[depth];
            float rowMin = float.PositiveInfinity;
            for (int j = 0; j <= n; j++) rowMin = Math.Min(rowMin, row[j]);
            if (node.Words is not null && row[n] <= max)
                foreach (var lower in node.Words) found.Add((spelling[lower], lower, folded[lower], FrequencyOf(lower)));
            // A child's cells build on this row (+0.5 or more) and, through a transposition, the row above (+0.7):
            // once neither can reach max, nothing below can.
            if (node.Kids is null || depth + 1 >= rows.Length || (rowMin > max && aboveMin + 0.7f > max)) return;
            var above = depth > 0 ? rows[depth - 1] : null;
            var next = rows[depth + 1];
            foreach (var (c, kid) in node.Kids)
            {
                next[0] = row[0] + 1;
                for (int j = 1; j <= n; j++)
                {
                    float sub = t[j - 1] == c ? 0 : adjacentFolded is null || adjacentFolded(t[j - 1], c) ? 0.5f : 1;
                    float v = Math.Min(Math.Min(row[j] + 1, next[j - 1] + 1), row[j - 1] + sub);
                    if (above is not null && j > 1 && t[j - 1] == last && t[j - 2] == c) v = Math.Min(v, above[j - 2] + 0.7f);
                    next[j] = v;
                }
                Visit(kid, depth + 1, rowMin, c);
            }
        }
    }

    /// <summary>The entries whose folded form starts with one of these letters (swipe: the letters near the path's start).</summary>
    internal IEnumerable<(string Word, string Lower, string Folded, long Freq)> StartingWith(IEnumerable<char> firsts)
    {
        foreach (char c in firsts)
        {
            if (root.Kids is null || !root.Kids.TryGetValue(c, out var start)) continue;
            var stack = new Stack<Node>([start]);
            while (stack.TryPop(out var node))
            {
                if (node.Words is not null) foreach (var lower in node.Words) yield return (spelling[lower], lower, folded[lower], FrequencyOf(lower));
                if (node.Kids is not null) foreach (var k in node.Kids.Values) stack.Push(k);
            }
        }
    }

    /// <summary>
    /// StartingWith, pruned: walking down the trie, <paramref name="step"/> gets each letter and the state so far and
    /// returns the next state, or -1 to skip every word below (swipe: a letter whose key the path never passes).
    /// </summary>
    internal IEnumerable<(string Word, string Lower, string Folded, long Freq)> StartingWith(IEnumerable<char> firsts, Func<char, int, int> step)
    {
        foreach (char c in firsts)
        {
            if (root.Kids is null || !root.Kids.TryGetValue(c, out var start) || step(c, 0) is var s0 && s0 < 0) continue;
            var stack = new Stack<(Node, int)>([(start, s0)]);
            while (stack.TryPop(out var top))
            {
                var (node, state) = top;
                if (node.Words is not null) foreach (var lower in node.Words) yield return (spelling[lower], lower, folded[lower], FrequencyOf(lower));
                if (node.Kids is not null)
                    foreach (var (k, kid) in node.Kids)
                        if (step(k, state) is var next && next >= 0) stack.Push((kid, next));
            }
        }
    }

    /// <summary>Words that start with the prefix, ignoring case and accents, most frequent first.</summary>
    public List<(string Word, long Freq)> Complete(string prefix, int max = 10)
    {
        var node = root;
        foreach (char c in Words.Fold(prefix, Language))
            if (node.Kids is null || !node.Kids.TryGetValue(c, out node)) return [];
        // ponytail: walks the whole subtree; add per-node max-frequency pruning if 1-letter prefixes get slow on 1M-word lists.
        var found = new List<(string, long)>();
        var stack = new Stack<Node>([node]);
        while (stack.TryPop(out var n))
        {
            if (n.Words is not null) found.AddRange(n.Words.Select(w => (spelling[w], FrequencyOf(w))));
            if (n.Kids is not null) foreach (var k in n.Kids.Values) stack.Push(k);
        }
        return [.. found.OrderByDescending(f => f.Item2).Take(max)];
    }

    /// <summary>
    /// Record <paramref name="times"/> uses of a word. A word keeb already knows (listed or learned) just counts up. A new
    /// one is learned once it has been used twice: the first time it's only noted (<see cref="SeenOnce"/>), so a typo
    /// typed once is never suggested back. <paramref name="confirmed"/> learns it at once: the user said it's a word
    /// (undid the autocorrect of it, picked it from the strip), or it comes from saved or merged learned words.
    /// </summary>
    public void Learn(string word, int times = 1, bool confirmed = false)
    {
        learnInto?.Learn(word, times, confirmed);
        var lower = Words.Lower(word, Language);
        if (!spelling.ContainsKey(lower))
        {
            if (!confirmed)
            {
                times += seenOnce.Remove(lower) ? 1 : 0;
                if (times < 2) { NoteSeen(lower, word); return; }
            }
            else seenOnce.Remove(lower);
            Add(word, 0);
        }
        user[lower] = user.GetValueOrDefault(lower) + times;
        lastUse[lower] = ++useClock;
        Version++;
    }

    // New words typed once, waiting for a second time: lower-case -> spelling, oldest first. Not in the trie, never
    // suggested; saved with the learned words so the second time can come in a later session.
    readonly Dictionary<string, string> seenOnce = new(StringComparer.Ordinal);
    /// <summary>Most new words kept waiting for their second use; past it, the oldest are forgotten.</summary>
    public const int MaxSeenOnce = 2000;

    void NoteSeen(string lower, string word)
    {
        seenOnce.Remove(lower); // to the end: the most recent
        seenOnce[lower] = word;
        if (seenOnce.Count > MaxSeenOnce) seenOnce.Remove(seenOnce.Keys.First());
        Version++;
    }

    /// <summary>New words used once so far: they're learned the next time.</summary>
    public bool SeenOnce(string word) => seenOnce.ContainsKey(Words.Lower(word, Language));

    /// <summary>The words used once so far, one per line, oldest first, for the app to persist.</summary>
    public string ExportSeenOnce() => string.Join('\n', seenOnce.Values);

    public void ImportSeenOnce(string text)
    {
        foreach (var raw in text.AsSpan().EnumerateLines())
        {
            var w = raw.Trim().ToString();
            if (w.Length == 0) continue;
            var lower = Words.Lower(w, Language);
            if (!spelling.ContainsKey(lower)) NoteSeen(lower, w);
        }
    }

    public IReadOnlyDictionary<string, int> UserWords => user;

    /// <summary>Whether the user taught this word (as opposed to it only being listed).</summary>
    public bool IsLearned(string word) => user.ContainsKey(Words.Lower(word, Language));

    /// <summary>
    /// Forgets a learned word and every learned pair it is in. A word that isn't listed goes away completely;
    /// a listed one keeps its listed frequency. Returns false when the word wasn't learned.
    /// </summary>
    public bool Forget(string word)
    {
        learnInto?.Forget(word);
        var lower = Words.Lower(word, Language);
        if (seenOnce.Remove(lower)) Version++;
        if (!user.Remove(lower)) return false;
        lastUse.Remove(lower);
        userPairs.Remove(lower);
        foreach (var next in userPairs.Values) next.Remove(lower);
        if (freq.GetValueOrDefault(lower) == 0 && !pairs.Values.Any(p => p.ContainsKey(lower)))
        {
            Unlink(lower);
            spelling.Remove(lower);
            folded.Remove(lower);
            freq.Remove(lower);
        }
        Version++;
        return true;
    }

    /// <summary>
    /// A listed word pair: <paramref name="next"/> often follows <paramref name="prev"/>. Weights compare only within
    /// one prev. Ignored unless <paramref name="next"/> is a listed word.
    /// </summary>
    public void AddPair(string prev, string next, long weight)
    {
        var n = Words.Lower(next, Language);
        if (!freq.ContainsKey(n)) return;
        var lp = Words.Lower(prev, Language);
        var p = pairs.TryGetValue(lp, out var m) ? m : pairs[lp] = new(StringComparer.Ordinal);
        p[n] = p.GetValueOrDefault(n) + weight;
        Version++;
    }

    /// <summary>Record that the user typed <paramref name="next"/> right after <paramref name="prev"/>.</summary>
    /// <param name="saved">A pair from saved or merged learned words: kept as is, whatever the dictionary knows.</param>
    public void LearnPair(string prev, string next, int times = 1, bool saved = false)
    {
        learnInto?.LearnPair(prev, next, times, saved);
        var p = Words.Lower(prev, Language);
        var n = Words.Lower(next, Language);
        if (!saved && (!spelling.ContainsKey(n) || !spelling.ContainsKey(p))) return; // a word not learned yet (typed once) makes no pairs
        if (!spelling.ContainsKey(n)) Add(next, 0);
        var m = userPairs.TryGetValue(p, out var x) ? x : userPairs[p] = new(StringComparer.Ordinal);
        m[n] = m.GetValueOrDefault(n) + times;
        Version++;
    }

    /// <summary>Likeliest words to follow <paramref name="prev"/>. A pair the user typed outranks every listed one.</summary>
    public List<string> Next(string prev, int max = 3)
    {
        var p = Words.Lower(prev, Language);
        var score = new Dictionary<string, double>(StringComparer.Ordinal);
        if (pairs.TryGetValue(p, out var listed))
        {
            double top = listed.Values.Max();
            foreach (var (n, w) in listed) score[n] = w / top; // 0..1
        }
        if (userPairs.TryGetValue(p, out var learned))
            foreach (var (n, c) in learned) score[n] = score.GetValueOrDefault(n) + c;
        return [.. score.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Take(max).Select(kv => spelling[kv.Key])];
    }

    /// <summary>Listed pairs as "prev&lt;TAB&gt;next&lt;TAB&gt;weight" lines (bundled .next files), or learned ones with counts.</summary>
    public void ImportPairs(string text, bool learned = false)
    {
        foreach (var raw in text.AsSpan().EnumerateLines())
        {
            var parts = raw.ToString().Split('\t');
            if (parts.Length != 3 || !long.TryParse(parts[2], out var w) || w <= 0) continue;
            if (learned) LearnPair(parts[0], parts[1], (int)Math.Min(w, int.MaxValue), saved: true);
            else AddPair(parts[0], parts[1], w);
        }
    }

    public string ExportUserPairs() =>
        string.Join('\n', userPairs.SelectMany(p => p.Value.Select(n => $"{p.Key}\t{spelling[n.Key]}\t{n.Value}")));

    public bool HasUserPairs => userPairs.Count > 0;

    /// <summary>User words as "word&lt;TAB&gt;count" lines, for the app to persist.</summary>
    /// <remarks>Least recently used first, so importing them in order keeps which were used last.</remarks>
    public string ExportUserWords() => string.Join('\n', user.OrderBy(kv => lastUse.GetValueOrDefault(kv.Key)).Select(kv => $"{spelling[kv.Key]}\t{kv.Value}"));

    // ---- Keeping learning bounded: every word typed that isn't listed (names, slang, and typos nobody fixed) is
    // learned, and every pair of words typed; left alone they'd grow for as long as the keyboard is used, and with
    // them the trie every keystroke searches, the predictions after common words, and the files saved on each close. ----

    /// <summary>Most learned words that aren't in the list; past it, the least used (then least recent) go.</summary>
    public const int MaxNewWords = 4000;
    /// <summary>Most learned word pairs in all, and after any one word.</summary>
    public const int MaxPairs = 30_000, MaxPairsPerWord = 100;

    /// <summary>
    /// Drops the weakest learned words and pairs once there are more than the limits: down to 90% of them, so this
    /// runs now and then rather than on every save. Returns whether anything went.
    /// </summary>
    public bool TrimLearned(int maxNewWords = MaxNewWords, int maxPairs = MaxPairs, int maxPerWord = MaxPairsPerWord)
    {
        bool trimmed = false;
        // Words: only ones the list doesn't have; a listed word's count is one number either way.
        var unlisted = user.Keys.Where(w => freq.GetValueOrDefault(w) == 0).ToList();
        HashSet<string> gone = [];
        if (unlisted.Count > maxNewWords)
        {
            foreach (var w in unlisted.OrderBy(w => user[w]).ThenBy(w => lastUse.GetValueOrDefault(w)).Take(unlisted.Count - maxNewWords * 9 / 10))
                gone.Add(w);
            HashSet<string> listedNext = [.. pairs.Values.SelectMany(p => p.Keys)];
            foreach (var w in gone)
            {
                user.Remove(w);
                lastUse.Remove(w);
                userPairs.Remove(w);
                if (listedNext.Contains(w)) continue;
                Unlink(w);
                spelling.Remove(w);
                folded.Remove(w);
                freq.Remove(w);
            }
            trimmed = true;
        }
        // Pairs: none that lead to a dropped word; then the most-typed after each word; then the most-typed overall.
        foreach (var (prev, next) in userPairs.ToList())
        {
            if (gone.Count > 0) foreach (var w in next.Keys.Where(gone.Contains).ToList()) next.Remove(w);
            if (next.Count > maxPerWord)
            {
                foreach (var w in next.OrderBy(kv => kv.Value).Take(next.Count - maxPerWord).Select(kv => kv.Key).ToList()) next.Remove(w);
                trimmed = true;
            }
            if (next.Count == 0) userPairs.Remove(prev);
        }
        int count = userPairs.Values.Sum(n => n.Count);
        if (count > maxPairs)
        {
            // Dictionary order is roughly insertion order, so among equal counts the oldest pairs go first.
            var weakest = userPairs.SelectMany(p => p.Value.Select(n => (Prev: p.Key, Next: n.Key, n.Value))).OrderBy(x => x.Value).Take(count - maxPairs * 9 / 10).ToList();
            foreach (var (prev, next, _) in weakest)
            {
                var m = userPairs[prev];
                m.Remove(next);
                if (m.Count == 0) userPairs.Remove(prev);
            }
            trimmed = true;
        }
        if (trimmed) Version++;
        return trimmed;
    }

    /// <summary>How many learned pairs there are, in all.</summary>
    public int UserPairCount => userPairs.Values.Sum(n => n.Count);

    public void ImportUserWords(string text)
    {
        foreach (var (w, f) in Parse(text, Language).All) Learn(w, (int)Math.Min(f, int.MaxValue), confirmed: true);
    }

    /// <summary>Bilingual: both lists, each scaled to the same total so neither language drowns the other.</summary>
    public static Dictionary Merge(Dictionary a, Dictionary b)
    {
        var m = new Dictionary(a.Language);
        foreach (var d in new[] { a, b })
        {
            double scale = 1e9 / Math.Max(1, d.total);
            foreach (var (lower, f) in d.freq) m.Add(d.spelling[lower], Math.Max(1, (long)(f * scale)));
            foreach (var (lower, n) in d.user) m.Learn(d.spelling[lower], n, confirmed: true);
            foreach (var w in d.seenOnce.Values) m.ImportSeenOnce(w);
            foreach (var (p, next) in d.pairs) foreach (var (n, w) in next) m.AddPair(p, d.spelling[n], w);
            foreach (var (p, next) in d.userPairs) foreach (var (n, c) in next) m.LearnPair(p, d.spelling[n], c, saved: true);
        }
        m.learnInto = a;
        return m;
    }

    /// <summary>
    /// Damerau-Levenshtein (optimal string alignment) with keyboard-aware costs: insert/delete 1, substitution 1,
    /// substituting a neighboring key 0.5, an accent-only difference 0.1, and a transposition 0.7. Compare lower-case strings.
    /// Stops early and returns infinity once the distance must exceed <paramref name="max"/>.
    /// </summary>
    public static float Distance(string a, string b, Func<char, char, bool>? adjacent = null, float max = float.PositiveInfinity)
    {
        // Three rolling rows (the transposition looks back two), on the stack for normal word lengths.
        int w = b.Length + 1;
        Span<float> rows = 3 * w <= 256 ? stackalloc float[3 * w] : new float[3 * w];
        Span<float> prev2 = rows[..w], prev = rows[w..(2 * w)], cur = rows[(2 * w)..];
        for (int j = 0; j < w; j++) prev[j] = j;
        float prevMin = 0;
        for (int i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            float curMin = i;
            char x = a[i - 1];
            for (int j = 1; j < w; j++)
            {
                char y = b[j - 1];
                float sub = x == y ? 0
                    : Base(x) == Base(y) ? 0.1f
                    : adjacent?.Invoke(x, y) == true ? 0.5f : 1f;
                float v = Math.Min(Math.Min(prev[j] + 1, cur[j - 1] + 1), prev[j - 1] + sub);
                if (i > 1 && j > 1 && x == b[j - 2] && a[i - 2] == y) v = Math.Min(v, prev2[j - 2] + 0.7f);
                cur[j] = v;
                curMin = Math.Min(curMin, v);
            }
            // Every cell builds on the two rows above it (the transposition reaches back two), so once both are past max, so is the end.
            if (curMin > max && prevMin > max) return float.PositiveInfinity;
            prevMin = curMin;
            var t = prev2; prev2 = prev; prev = cur; cur = t;
        }
        return prev[b.Length];
    }

    static readonly ConcurrentDictionary<char, char> bases = new();
    static char Base(char c) => c < 128 ? c : bases.GetOrAdd(c, static c => Words.Fold(c.ToString()) is [var f, ..] ? f : c);
}

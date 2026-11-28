namespace Keeb.Core;

/// <summary>
/// Suggestion strip and autocorrect for one dictionary. Keeps the one piece of state autocorrect needs:
/// the last correction, so a backspace right after it can revert.
/// </summary>
public sealed class Suggest(Dictionary dictionary)
{
    public Dictionary Dictionary { get; } = dictionary;
    /// <summary>Key adjacency for the edit distance; set it from the live Geometry.</summary>
    public Func<char, char, bool>? Adjacent { get => adjacent; set { adjacent = value; memo = null; } }
    Func<char, char, bool>? adjacent;
    /// <summary>Adjacency of accent-free letters (Geometry.AdjacentFolded): lets the trie walk skip more.</summary>
    public Func<char, char, bool>? AdjacentFolded { get; set; }
    /// <summary>Share of the candidates' probability mass the best correction needs before autocorrect applies it.</summary>
    public float Threshold { get; set; } = 0.6f;
    /// <summary>Lower-cased words that are never corrected (Settings.NeverCorrect).</summary>
    public HashSet<string> Never { get; set; } = [];

    /// <summary>Threshold for each autocorrect strength.</summary>
    public static float ThresholdFor(Strength s) => s switch { Strength.Mild => 0.85f, Strength.Strong => 0.4f, _ => 0.6f };
    /// <summary>Weighted edit distance past which a word is not a correction candidate.</summary>
    public float MaxDistance { get => maxDistance; set { maxDistance = value; memo = null; } }
    float maxDistance = 2f;

    (string Corrected, string Original)? lastCorrection;
    // For and Correction both run on each keystroke for the same word: scan the dictionary once.
    (string Typed, int Version, List<(string Word, float Dist, double Weight)> List)? memo;

    string Lang => Dictionary.Language;

    /// <summary>Scored corrections: known words near the typed one. Likelihood ~ frequency * e^(-4 * distance).</summary>
    List<(string Word, float Dist, double Weight)> Corrections(string typed)
    {
        if (memo is var (t, v, cached) && t == typed && v == Dictionary.Version) return cached;
        var lower = Words.Lower(typed, Lang);
        var list = new List<(string, float, double)>();
        foreach (var (word, wordLower, _, f) in Dictionary.Near(lower, MaxDistance, AdjacentFolded)) // a trie walk: only words that can be close
        {
            if (Math.Abs(word.Length - lower.Length) > MaxDistance) continue;
            float dist = Dictionary.Distance(lower, wordLower, Adjacent, MaxDistance);
            if (dist <= MaxDistance) list.Add((word, dist, f * Math.Exp(-4 * dist)));
        }
        list.Sort((x, y) => y.Item3.CompareTo(x.Item3));
        memo = (typed, Dictionary.Version, list);
        return list;
    }

    /// <summary>Up to three words for the strip: the likeliest corrections and completions of what's typed.</summary>
    public List<string> For(string typed, int max = 3)
    {
        if (typed.Length == 0) return [];
        var scored = Corrections(typed).Take(10).Select(c => (c.Word, Score: c.Weight)).ToList();
        var completions = Dictionary.Complete(typed, 50); // one trie walk; the top 10 of 50 are the top 10
        foreach (var (w, f) in completions.Take(10))
            scored.Add((w, f * Math.Exp(-4 * (0.3 + 0.1 * (w.Length - typed.Length)))));
        // Diacritic-insensitive: the typed word's accent variants (cafe → café) always make the strip.
        var folded = Words.Fold(typed, Lang);
        var variants = completions.Where(c => Words.Fold(c.Word, Lang) == folded).Select(c => c.Word);
        // Words the user taught us (reverted corrections, picked suggestions) always come back for their prefix.
        var learned = completions.Where(c => Dictionary.UserWords.ContainsKey(Words.Lower(c.Word, Lang)))
            .Select(c => c.Word).Take(1);
        return [.. variants.Concat(learned).Concat(scored.OrderByDescending(s => s.Score).Select(s => s.Word))
            .Select(w => MatchCase(w, typed)).Distinct().Take(max)];
    }

    /// <summary>The confident correction for a finished word, or null to leave it alone.</summary>
    public string? Correction(string typed)
    {
        if (typed.Length < 2 || !typed.All(c => Words.IsWordChar(c) || Words.IsApostrophe(c))) return null;
        if (Dictionary.Contains(typed) || Never.Contains(Words.Lower(typed, Lang))) return null;
        var c = Corrections(typed);
        if (c.Count == 0) return null;
        double sum = c.Sum(x => x.Weight);
        return c[0].Weight / sum >= Threshold ? MatchCase(c[0].Word, typed) : null;
    }

    /// <summary>
    /// Call when a word ends with a space. Returns the word to commit (corrected when allowed and confident)
    /// and remembers a correction so Revert can undo it.
    /// </summary>
    public string WordEnded(string typed, bool autocorrect)
    {
        lastCorrection = null;
        if (!autocorrect || Words.IsNoSpaceLanguage(Lang) || Correction(typed) is not { } fixedWord) return typed;
        lastCorrection = (fixedWord, typed);
        return fixedWord;
    }

    /// <summary>On backspace: the correction to undo if it's the very last thing that happened, else null.</summary>
    public (string Corrected, string Original)? TakeRevert()
    {
        var r = lastCorrection;
        lastCorrection = null;
        return r;
    }

    /// <summary>Any key other than backspace ends the chance to revert.</summary>
    public void ForgetRevert() => lastCorrection = null;

    string MatchCase(string word, string typed)
    {
        if (typed.Length > 1 && typed == Words.Upper(typed, Lang)) return Words.Upper(word, Lang);
        if (char.IsUpper(typed[0])) return Words.Upper(word[..1], Lang) + word[1..];
        return word;
    }
}

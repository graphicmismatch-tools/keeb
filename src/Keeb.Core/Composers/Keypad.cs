namespace Keeb.Core.Composers;

/// <summary>
/// Phone multi-tap: a key sends its whole group ("abc2"); repeated taps within TimeoutMs cycle through it.
/// A different key, a timeout, or a single character commits.
/// </summary>
public sealed class MultiTap : IComposer
{
    public int TimeoutMs { get; set; } = 800;
    string[] group = [];
    string groupText = "";
    int index;
    long last;

    public string Composing => group.Length == 0 ? "" : group[index];

    public string Input(string text, long ms)
    {
        var letters = Words.Graphemes(text).ToArray();
        if (letters.Length < 2) return Flush() + text;
        string commit = "";
        if (text == groupText && ms - last < TimeoutMs) index = (index + 1) % group.Length;
        else { commit = Flush(); group = letters; groupText = text; index = 0; }
        last = ms;
        return commit;
    }

    public string Tick(long ms) => group.Length > 0 && ms - last >= TimeoutMs ? Flush() : "";

    public bool Backspace()
    {
        if (group.Length == 0) return false;
        (group, groupText) = ([], "");
        return true;
    }

    public string Flush()
    {
        var s = Composing;
        (group, groupText, index) = ([], "", 0);
        return s;
    }
}

/// <summary>T9: one digit per letter; the dictionary picks the word. Space or 0 commits the top candidate.</summary>
public sealed class T9(Dictionary dictionary) : IComposer
{
    const string Keys = "22233344455566677778889999"; // a..z
    Dictionary<string, List<(string Word, long Freq)>>? index;
    string digits = "";

    public static string? DigitsFor(string word)
    {
        var chars = Words.Fold(word).ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (chars[i] is < 'a' or > 'z') return null;
            chars[i] = Keys[chars[i] - 'a'];
        }
        return new string(chars);
    }

    Dictionary<string, List<(string Word, long Freq)>> Index()
    {
        if (index is not null) return index;
        index = [];
        foreach (var (w, f) in dictionary.All)
            if (DigitsFor(w) is { } d) (index.TryGetValue(d, out var l) ? l : index[d] = []).Add((w, f));
        return index;
    }

    public IReadOnlyList<string> Candidates
    {
        get
        {
            if (digits.Length == 0) return [];
            var idx = Index();
            // ponytail: prefix fallback scans every key; fine for a 20k-word list.
            var list = idx.TryGetValue(digits, out var exact) ? exact
                : [.. idx.Where(kv => kv.Key.StartsWith(digits, StringComparison.Ordinal)).SelectMany(kv => kv.Value)];
            return [.. list.OrderByDescending(x => x.Freq).Take(8).Select(x => x.Word)];
        }
    }

    public string Composing => digits.Length == 0 ? "" : Candidates is [var top, ..] ? top[..Math.Min(top.Length, digits.Length)] : digits;

    public string Input(string text, long ms)
    {
        if (text is [>= '2' and <= '9']) { digits += text; return ""; }
        if (text is " " or "0") return digits.Length > 0 ? Flush() + " " : " ";
        return Flush() + text;
    }

    public string Pick(int i)
    {
        var c = Candidates;
        digits = "";
        return i < c.Count ? c[i] + " " : "";
    }

    public bool Backspace()
    {
        if (digits.Length == 0) return false;
        digits = digits[..^1];
        return true;
    }

    public string Flush()
    {
        var s = digits.Length == 0 ? "" : Candidates.FirstOrDefault() ?? digits;
        digits = "";
        return s;
    }
}

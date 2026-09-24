using System.Text;

namespace Keeb.Core.Composers;

/// <summary>Vietnamese input table (vi-telex.json, vi-vni.json).</summary>
public sealed class VietTable
{
    /// <summary>Key → combining tone mark ("" removes the tone). Telex: s f r x j z. VNI: 1-5, 0.</summary>
    public Dictionary<string, string> Tones { get; set; } = [];
    /// <summary>Key → (base → marked). Telex "w": {"uo":"ươ","a":"ă","o":"ơ","u":"ư"}.</summary>
    public Dictionary<string, Dictionary<string, string>> Marks { get; set; } = [];
}

/// <summary>
/// Telex / VNI. The word composes; mark keys rewrite the nearest matching letter (aa → â, dd → đ, uow → ươ),
/// tone keys set one tone for the syllable and it is placed on the right vowel. Pressing a key twice undoes it.
/// </summary>
public sealed class Telex(VietTable table) : IComposer
{
    string raw = "";

    public string Composing => Render(raw);

    bool Own(char c) => char.IsLetter(c) || table.Tones.ContainsKey(c.ToString()) || table.Marks.ContainsKey(c.ToString());

    public string Input(string text, long ms)
    {
        var commit = new StringBuilder();
        foreach (char c in text)
            if (Own(c)) raw += c;
            else commit.Append(Flush()).Append(c);
        return commit.ToString();
    }

    public bool Backspace()
    {
        if (raw.Length == 0) return false;
        raw = raw[..^1];
        return true;
    }

    public string Flush()
    {
        var s = Render(raw);
        raw = "";
        return s;
    }

    const string Vowels = "aăâeêioôơuưy";

    public string Render(string keys)
    {
        var word = new StringBuilder();
        string tone = "";
        foreach (char k in keys)
        {
            string lk = char.ToLowerInvariant(k).ToString();
            if (table.Marks.TryGetValue(lk, out var marks) && ApplyMark(word, marks, k)) continue;
            if (table.Tones.TryGetValue(lk, out var t) && word.ToString().Any(c => Vowels.Contains(char.ToLowerInvariant(c))))
            {
                if (t.Length > 0 && t == tone) { tone = ""; word.Append(k); } // same tone key twice: literal
                else if (t.Length == 0 && tone.Length == 0) word.Append(k);
                else tone = t;
                continue;
            }
            word.Append(k);
        }
        if (tone.Length == 0) return word.ToString();
        int at = TonePosition(word.ToString().ToLowerInvariant());
        return at < 0 ? word.ToString() : word.Insert(at + 1, tone).ToString().Normalize(NormalizationForm.FormC);
    }

    static bool ApplyMark(StringBuilder word, Dictionary<string, string> marks, char key)
    {
        var lower = word.ToString().ToLowerInvariant();
        foreach (var (from, to) in marks.OrderByDescending(m => m.Key.Length))
        {
            int i = lower.LastIndexOf(from, StringComparison.Ordinal);
            if (i < 0) continue;
            for (int j = 0; j < from.Length; j++)
                word[i + j] = char.IsUpper(word[i + j]) ? char.ToUpperInvariant(to[j]) : to[j];
            return true;
        }
        foreach (var (from, to) in marks)
        {
            // Already marked: pressing the key again reverts the mark and types the key.
            int i = lower.LastIndexOf(to, StringComparison.Ordinal);
            if (i < 0) continue;
            for (int j = 0; j < to.Length; j++)
                word[i + j] = char.IsUpper(word[i + j]) ? char.ToUpperInvariant(from[j]) : from[j];
            word.Append(key);
            return true;
        }
        return false;
    }

    /// <summary>Index of the vowel that carries the tone (traditional placement: hòa, thúy).</summary>
    static int TonePosition(string w)
    {
        var idx = new List<int>();
        for (int i = 0; i < w.Length; i++)
        {
            if (!Vowels.Contains(w[i])) continue;
            if (w[i] == 'u' && i > 0 && w[i - 1] == 'q') continue;                                    // qu: consonant
            if (w[i] == 'i' && i == 1 && w[0] == 'g' && i + 1 < w.Length && Vowels.Contains(w[i + 1])) continue; // gi + vowel
            idx.Add(i);
        }
        if (idx.Count == 0) return -1;
        if (idx.Contains(w.IndexOf('ơ')) && w.Contains('ơ')) return w.IndexOf('ơ');
        foreach (int i in idx) if ("ăâêôơư".Contains(w[i])) return i;
        if (idx.Count == 1) return idx[0];
        if (idx.Count >= 3) return idx[1];
        bool endsInVowel = idx[^1] == w.Length - 1;
        return endsInVowel ? idx[0] : idx[1];
    }
}

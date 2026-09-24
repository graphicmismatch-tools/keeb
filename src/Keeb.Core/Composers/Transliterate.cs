using System.Text;

namespace Keeb.Core.Composers;

/// <summary>
/// A transliteration table (Composers/*.json). Plain tables use Map only. Abugidas (ITRANS) add Consonants,
/// Vowels ([independent, dependent sign]) and a Virama, which gives implicit-a handling: "namaste" becomes नमस्ते.
/// Romaji tables add Sokuon (kka becomes っか) and SyllabicN (n before a consonant, or "nn", becomes ん).
/// </summary>
public sealed class TranslitTable
{
    public Dictionary<string, string> Map { get; set; } = [];
    public Dictionary<string, string> Consonants { get; set; } = [];
    public Dictionary<string, List<string>> Vowels { get; set; } = [];
    public string? Virama { get; set; }
    /// <summary>Match case-insensitively, and upper-case the output's first letter when the input's was.</summary>
    public bool CaseFold { get; set; }
    public string? Sokuon { get; set; }
    public string? SyllabicN { get; set; }

    // Indic blocks are ISCII-parallel: the same letter sits at the same offset from the block start.
    static readonly Dictionary<string, int> ScriptOffsets = new()
    {
        ["bn"] = 0x80, ["pa"] = 0x100, ["gu"] = 0x180, ["or"] = 0x200, ["ta"] = 0x280, ["te"] = 0x300, ["kn"] = 0x380, ["ml"] = 0x400,
    };

    // ponytail: only the obvious gaps are patched. Tamil has no aspirated/voiced stops, Gurmukhi lacks ष/ऋ, Bengali has no
    // separate व. A native-speaker-reviewed table per script is the upgrade path.
    static readonly Dictionary<string, Dictionary<char, string>> ScriptOverrides = new()
    {
        ["bn"] = new() { ['व'] = "ব" },
        ["pa"] = new() { ['ष'] = "ਸ਼", ['ऋ'] = "ਰਿ", ['ृ'] = "੍ਰਿ", ['ॐ'] = "ੴ" },
        ["ta"] = new()
        {
            ['ख'] = "க", ['ग'] = "க", ['घ'] = "க", ['छ'] = "ச", ['झ'] = "ஜ", ['ठ'] = "ட", ['ड'] = "ட", ['ढ'] = "ட",
            ['थ'] = "த", ['द'] = "த", ['ध'] = "த", ['फ'] = "ப", ['ब'] = "ப", ['भ'] = "ப", ['ऋ'] = "ரு", ['ृ'] = "ு",
        },
    };

    /// <summary>A copy of a Devanagari table moved to another Indic script ("bn", "pa", "gu", "or", "ta", "te", "kn", "ml").</summary>
    public TranslitTable Retarget(string script)
    {
        int offset = ScriptOffsets.TryGetValue(script, out var o) ? o : throw new ArgumentException($"unknown script '{script}'");
        var overrides = ScriptOverrides.GetValueOrDefault(script) ?? [];
        string Move(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s)
                if (overrides.TryGetValue(c, out var r)) sb.Append(r);
                else if (c is >= 'ऀ' and <= 'ॿ' and not ('।' or '॥')) sb.Append((char)(c + offset));
                else sb.Append(c);
            return sb.ToString();
        }
        return new TranslitTable
        {
            Map = Map.ToDictionary(kv => kv.Key, kv => Move(kv.Value)),
            Consonants = Consonants.ToDictionary(kv => kv.Key, kv => Move(kv.Value)),
            Vowels = Vowels.ToDictionary(kv => kv.Key, kv => kv.Value.Select(Move).ToList()),
            Virama = Virama is null ? null : Move(Virama),
            CaseFold = CaseFold, Sokuon = Sokuon, SyllabicN = SyllabicN,
        };
    }
}

/// <summary>Longest-match transliteration. The raw input stays composing until a key outside the table arrives.</summary>
public sealed class Transliterate : IComposer
{
    readonly TranslitTable table;
    readonly HashSet<char> own;
    readonly int maxKey;
    string raw = "";

    public Transliterate(TranslitTable table)
    {
        this.table = table;
        var keys = table.Map.Keys.Concat(table.Consonants.Keys).Concat(table.Vowels.Keys).ToList();
        own = [.. keys.SelectMany(k => table.CaseFold ? k + k.ToUpperInvariant() : k)];
        if (table.SyllabicN is not null) own.UnionWith("n'");
        maxKey = keys.Count == 0 ? 1 : keys.Max(k => k.Length);
    }

    public string Composing => Render(raw, final: false);

    public string Input(string text, long ms)
    {
        var commit = new StringBuilder();
        foreach (char c in text)
            if (own.Contains(c)) raw += c;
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
        var s = Render(raw, final: true);
        raw = "";
        return s;
    }

    static bool IsVowel(char c) => "aiueo".Contains(char.ToLowerInvariant(c));
    static bool IsConsonant(char c) => c is >= 'a' and <= 'z' && !IsVowel(c);

    /// <summary>Transliterates a whole string, as if typed and flushed.</summary>
    public string Render(string s, bool final = true)
    {
        var sb = new StringBuilder();
        bool afterConsonant = false;
        int i = 0;
        while (i < s.Length)
        {
            char c = s[i], next = i + 1 < s.Length ? s[i + 1] : '\0';
            if (table.Sokuon is not null && IsConsonant(c) && c != 'n' && (next == c || c == 't' && next == 'c'))
            {
                sb.Append(table.Sokuon);
                i++;
                continue;
            }
            if (table.SyllabicN is not null && c == 'n')
            {
                char after = i + 2 < s.Length ? s[i + 2] : '\0';
                if (next == '\0') { sb.Append(final ? table.SyllabicN : "n"); i++; continue; }
                if (next == '\'') { sb.Append(table.SyllabicN); i += 2; continue; }
                if (next == 'n') { sb.Append(table.SyllabicN); i += IsVowel(after) || after == 'y' ? 1 : 2; continue; }
                if (IsConsonant(next) && next != 'y') { sb.Append(table.SyllabicN); i++; continue; }
            }

            string? token = null, output = null;
            int kind = 0; // 1 consonant, 2 vowel, 3 map
            for (int len = Math.Min(maxKey, s.Length - i); len > 0 && token is null; len--)
            {
                var sub = s.Substring(i, len);
                var key = table.CaseFold ? sub.ToLowerInvariant() : sub;
                if (table.Consonants.TryGetValue(key, out output)) kind = 1;
                else if (table.Vowels.TryGetValue(key, out var v)) { kind = 2; output = afterConsonant ? v[1] : v[0]; }
                else if (table.Map.TryGetValue(key, out output)) kind = 3;
                else continue;
                token = sub;
                if (table.CaseFold && char.IsUpper(sub[0]) && output.Length > 0)
                    output = char.ToUpperInvariant(output[0]) + output[1..];
            }

            if (token is null) { kind = 3; token = c.ToString(); output = token; }
            if (afterConsonant && kind != 2 && table.Virama is not null) sb.Append(table.Virama);
            sb.Append(output);
            afterConsonant = kind == 1;
            i += token.Length;
        }
        if (afterConsonant && table.Virama is not null) sb.Append(table.Virama);
        return sb.ToString();
    }
}

namespace Keeb.Core.Composers;

/// <summary>
/// 2-beolsik: a stream of compatibility jamo (ㄱ..ㅎ, ㅏ..ㅣ) composed into syllables with the Unicode formula
/// 0xAC00 + (L*21 + V)*28 + T, including compound vowels/finals and final-consonant migration (한+ㅏ → 하나).
/// </summary>
public sealed class Hangul : IComposer
{
    const string Initials = "ㄱㄲㄴㄷㄸㄹㅁㅂㅃㅅㅆㅇㅈㅉㅊㅋㅌㅍㅎ";
    const string Medials = "ㅏㅐㅑㅒㅓㅔㅕㅖㅗㅘㅙㅚㅛㅜㅝㅞㅟㅠㅡㅢㅣ";
    const string Finals = "\0ㄱㄲㄳㄴㄵㄶㄷㄹㄺㄻㄼㄽㄾㄿㅀㅁㅂㅄㅅㅆㅇㅈㅊㅋㅌㅍㅎ";

    static readonly Dictionary<(char, char), char> CompoundVowel = new()
    {
        [('ㅗ', 'ㅏ')] = 'ㅘ', [('ㅗ', 'ㅐ')] = 'ㅙ', [('ㅗ', 'ㅣ')] = 'ㅚ', [('ㅜ', 'ㅓ')] = 'ㅝ',
        [('ㅜ', 'ㅔ')] = 'ㅞ', [('ㅜ', 'ㅣ')] = 'ㅟ', [('ㅡ', 'ㅣ')] = 'ㅢ',
    };
    static readonly Dictionary<(char, char), char> CompoundFinal = new()
    {
        [('ㄱ', 'ㅅ')] = 'ㄳ', [('ㄴ', 'ㅈ')] = 'ㄵ', [('ㄴ', 'ㅎ')] = 'ㄶ', [('ㄹ', 'ㄱ')] = 'ㄺ', [('ㄹ', 'ㅁ')] = 'ㄻ',
        [('ㄹ', 'ㅂ')] = 'ㄼ', [('ㄹ', 'ㅅ')] = 'ㄽ', [('ㄹ', 'ㅌ')] = 'ㄾ', [('ㄹ', 'ㅍ')] = 'ㄿ', [('ㄹ', 'ㅎ')] = 'ㅀ',
        [('ㅂ', 'ㅅ')] = 'ㅄ',
    };

    // The current block: initial, medial, final (0 = empty), plus the keystrokes that built it, for backspace.
    char l, v, t;
    readonly List<char> keys = [];

    public string Composing => Render(l, v, t);

    static bool IsConsonant(char c) => c is >= 'ㄱ' and <= 'ㅎ';
    static bool IsVowel(char c) => c is >= 'ㅏ' and <= 'ㅣ';

    static string Render(char l, char v, char t)
    {
        if (l != 0 && v != 0)
            return ((char)(0xAC00 + (Initials.IndexOf(l) * 21 + Medials.IndexOf(v)) * 28 + (t == 0 ? 0 : Finals.IndexOf(t)))).ToString();
        return $"{(l == 0 ? "" : l)}{(v == 0 ? "" : v)}";
    }

    public string Input(string text, long ms)
    {
        var commit = "";
        foreach (char c in text) commit += Feed(c);
        return commit;
    }

    string Feed(char c)
    {
        if (IsConsonant(c))
        {
            if (l == 0 && v == 0) return Start(c, "");
            if (l != 0 && v != 0 && t == 0 && Finals.Contains(c)) { t = c; keys.Add(c); return ""; }
            if (t != 0 && CompoundFinal.TryGetValue((t, c), out var tt)) { t = tt; keys.Add(c); return ""; }
            return Start(c, Flush());
        }
        if (IsVowel(c))
        {
            if (l != 0 && v == 0) { v = c; keys.Add(c); return ""; }
            if (v != 0 && t == 0 && CompoundVowel.TryGetValue((v, c), out var vv)) { v = vv; keys.Add(c); return ""; }
            if (t != 0)
            {
                // Final-consonant migration: the last consonant leaves this syllable and starts the next one.
                char moving = keys[^1];
                keys.RemoveAt(keys.Count - 1);
                Replay();
                var done = Flush();
                l = moving; v = c;
                keys.AddRange([moving, c]);
                return done;
            }
            var committed = Flush();
            v = c; keys.Add(c);
            return committed;
        }
        return Flush() + c;
    }

    string Start(char c, string committed) { l = c; keys.Add(c); return committed; }

    void Replay()
    {
        var ks = keys.ToList();
        l = v = t = '\0';
        keys.Clear();
        foreach (var k in ks) Feed(k);
    }

    public bool Backspace()
    {
        if (keys.Count == 0) return false;
        keys.RemoveAt(keys.Count - 1);
        Replay();
        return true;
    }

    public string Flush()
    {
        var s = Composing;
        l = v = t = '\0';
        keys.Clear();
        return s;
    }
}

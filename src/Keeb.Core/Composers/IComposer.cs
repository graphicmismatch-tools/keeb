namespace Keeb.Core.Composers;

/// <summary>
/// Turns typed text into committed text through a composing (pre-edit) buffer. KeyboardState sends every
/// text key and space here. Input it doesn't handle flushes the buffer and passes through.
/// </summary>
public interface IComposer
{
    /// <summary>The pre-edit text to show underlined in the editor. Empty means nothing is composing.</summary>
    string Composing { get; }

    /// <summary>Alternatives for the suggestion strip (T9 words, kanji, hanzi).</summary>
    IReadOnlyList<string> Candidates => [];

    /// <summary>Feeds text; returns the text to commit now, which may be empty.</summary>
    string Input(string text, long ms);

    /// <summary>Removes the last composing step. False when nothing is composing, so the editor should delete.</summary>
    bool Backspace();

    /// <summary>Ends composition and returns everything pending, to commit.</summary>
    string Flush();

    /// <summary>The keys type codes, not letters (Morse): Shift and caps lock apply to the letters committed, not to the keys.</summary>
    bool ShiftsOutput => false;

    /// <summary>Timeout commits (Morse, multi-tap). Returns the text to commit, or empty.</summary>
    string Tick(long ms) => "";

    /// <summary>Accepts Candidates[index]; returns the text to commit.</summary>
    string Pick(int index) => "";

    /// <summary>The Convert key: start conversion or cycle the current candidate.</summary>
    void Convert() { }

    /// <summary>
    /// Builds the composer named by Layout.Composer. Null or empty means none.
    /// <list type="bullet">
    /// <item>"hangul" — 2-beolsik jamo composition</item>
    /// <item>"compose" or "compose:&lt;table&gt;" — dead-key sequences</item>
    /// <item>"translit:&lt;table&gt;" or "translit:&lt;table&gt;@&lt;script&gt;" — e.g. "translit:itrans-hi@ta" for Tamil</item>
    /// <item>"multitap", "t9", "morse", "hex"</item>
    /// <item>"telex", "vni" — Vietnamese</item>
    /// <item>"kanakanji" (direct kana) or "kanakanji:&lt;translit table&gt;" (e.g. romaji-hiragana) — dictionary "ja"</item>
    /// <item>"pinyin", "zhuyin" — dictionary "zh-pinyin"; "cangjie" — dictionary "zh-cangjie"</item>
    /// </list>
    /// </summary>
    static IComposer? Create(string? spec, string language, Func<string, Dictionary?>? words = null,
        Func<string, ConversionDictionary?>? conversions = null)
    {
        words ??= Json.BuiltinDictionary;
        conversions ??= Json.BuiltinConversion;
        ConversionDictionary Conv(string name) => conversions(name) ?? throw new ArgumentException($"no conversion dictionary '{name}'");
        return spec?.Split(':', 2) switch
        {
            null or [""] => null,
            ["hangul"] => new Hangul(),
            ["compose"] => new ComposeKey(Json.ComposerMap("compose")),
            ["compose", var table] => new ComposeKey(Json.ComposerMap(table)),
            ["translit", var table] => new Transliterate(Table(table)),
            ["multitap"] => new MultiTap(),
            ["t9"] => new T9(words(Words.PrimaryTag(language)) ?? throw new ArgumentException($"t9 needs a '{language}' dictionary")),
            ["morse"] => new Morse(Json.ComposerMap("morse")),
            ["hex"] => new UnicodeHex(),
            ["telex"] => new Telex(Json.VietTable("vi-telex")),
            ["vni"] => new Telex(Json.VietTable("vi-vni")),
            ["kanakanji"] => new KanaKanji(Conv("ja")),
            ["kanakanji", var table] => new KanaKanji(Conv("ja"), new Transliterate(Table(table))),
            ["pinyin"] => new KanaKanji(Conv("zh-pinyin"), spaceCommits: true, kanaFallbacks: false),
            ["zhuyin"] => new KanaKanji(Conv("zh-pinyin"), new Transliterate(Table("zhuyin-pinyin")), spaceCommits: true, kanaFallbacks: false),
            ["cangjie"] => new KanaKanji(Conv("zh-cangjie"), spaceCommits: true, kanaFallbacks: false),
            _ => throw new ArgumentException($"unknown composer '{spec}'"),
        };

        static TranslitTable Table(string spec) => spec.Split('@') is [var name, var script]
            ? Json.TranslitTable(name).Retarget(script)
            : Json.TranslitTable(spec);
    }
}

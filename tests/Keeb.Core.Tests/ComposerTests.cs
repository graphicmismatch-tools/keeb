using Keeb.Core;
using Keeb.Core.Composers;

public class ComposerTests
{
    /// <summary>Types each grapheme, then flushes; returns everything committed.</summary>
    static string Type(IComposer c, string input, bool flush = true)
    {
        var s = string.Concat(Words.Graphemes(input).Select(g => c.Input(g, 0)));
        return flush ? s + c.Flush() : s;
    }

    static IComposer Make(string spec, string lang = "en") => IComposer.Create(spec, lang)!;

    [Fact]
    public void HangulComposesSyllables()
    {
        var h = new Hangul();
        Assert.Equal("", Type(h, "ㅎㅏㄴ", flush: false));
        Assert.Equal("한", h.Composing);
        Assert.Equal("한", h.Flush());
    }

    [Fact]
    public void HangulFinalConsonantMigrates()
    {
        var h = new Hangul();
        Assert.Equal("하", Type(h, "ㅎㅏㄴㅏ", flush: false));
        Assert.Equal("나", h.Composing);
        Assert.Equal("닭", Type(new Hangul(), "ㄷㅏㄹㄱ"));
        Assert.Equal("달가", Type(new Hangul(), "ㄷㅏㄹㄱㅏ"));
        Assert.Equal("과", Type(new Hangul(), "ㄱㅗㅏ"));
        Assert.Equal("한국어", Type(new Hangul(), "ㅎㅏㄴㄱㅜㄱㅇㅓ"));
    }

    [Fact]
    public void HangulBackspaceRemovesJamo()
    {
        var h = new Hangul();
        Type(h, "ㅎㅏㄴ", flush: false);
        Assert.True(h.Backspace());
        Assert.Equal("하", h.Composing);
        Assert.True(h.Backspace());
        Assert.Equal("ㅎ", h.Composing);
        Assert.True(h.Backspace());
        Assert.False(h.Backspace());
    }

    [Fact]
    public void ItransDevanagari()
    {
        var t = Make("translit:itrans-hi");
        Assert.Equal("नमस्ते", Type(t, "namaste"));
        Assert.Equal("भारत ", Type(t, "bhaarata "));
        Assert.Equal("हिन्दी", Type(t, "hindii"));
        Assert.Equal("कृष्ण", Type(t, "kRRiShNa"));
    }

    [Theory]
    [InlineData("bn", "নমস্তে", 0x0980)]
    [InlineData("ta", "நமஸ்தே", 0x0B80)]
    [InlineData("te", "నమస్తే", 0x0C00)]
    public void ItransRetargetedToOtherScripts(string script, string expected, int block)
    {
        var s = Type(Make($"translit:itrans-hi@{script}"), "namaste");
        Assert.Equal(expected, s);
        Assert.All(s, c => Assert.InRange(c, (char)block, (char)(block + 0x7F)));
    }

    [Fact]
    public void TamilOverridesMissingLetters()
    {
        Assert.Equal("கா", Type(Make("translit:itrans-hi@ta"), "gaa")); // no voiced stops in Tamil
    }

    [Fact]
    public void LatinToRussian()
    {
        Assert.Equal("Привет, щука ", Type(Make("translit:latin-ru"), "Privet, shchuka "));
    }

    [Fact]
    public void ComposeKey()
    {
        var c = Make("compose");
        Assert.Equal("é", Type(c, "'e"));
        Assert.Equal("ñandú", Type(c, "~nand'u"));
        Assert.Equal("it's", Type(c, "it's"));
    }

    [Fact]
    public void MultiTapCyclesAndTimesOut()
    {
        var m = new MultiTap();
        Assert.Equal("", m.Input("abc2", 0));
        m.Input("abc2", 200);
        Assert.Equal("b", m.Composing);
        m.Input("abc2", 400);
        m.Input("abc2", 600);
        Assert.Equal("2", m.Composing);
        m.Input("abc2", 700);
        Assert.Equal("a", m.Composing); // wrapped
        Assert.Equal("a", m.Input("def3", 800)); // another key commits
        Assert.Equal("", m.Tick(1000));
        Assert.Equal("d", m.Tick(1700));
        m.Input("abc2", 5000);
        Assert.Equal("a", m.Input("abc2", 6000)); // too slow: commits, starts again
    }

    [Fact]
    public void T9PredictsFromTheDictionary()
    {
        var t9 = Make("t9");
        Type(t9, "4663", flush: false);
        Assert.Contains("good", t9.Candidates);
        Assert.Contains("home", t9.Candidates);
        Assert.Equal(t9.Candidates[0], t9.Composing);
        Assert.Equal("home ", t9.Pick(t9.Candidates.ToList().IndexOf("home")));
        Assert.Equal("", t9.Composing);
    }

    [Fact]
    public void MorseCommitsOnTimeoutOrSpace()
    {
        var m = new Morse(new() { [".-"] = "a", ["-..."] = "b" });
        m.Input(".", 0);
        m.Input("-", 100);
        Assert.Equal(".-", m.Composing);
        Assert.Equal("", m.Tick(500));
        Assert.Equal("a", m.Tick(1000));
        Assert.Equal("b", Type(m, "-... "));
        Assert.Equal(" ", m.Input(" ", 0));
        Assert.Equal("e", Type(Make("morse"), "."));
    }

    [Fact]
    public void UnicodeHexCommitsCodePoint()
    {
        var u = new UnicodeHex();
        Assert.Equal("", Type(u, "1f600", flush: false));
        Assert.Equal("U+1F600", u.Composing);
        Assert.Equal("😀", u.Input(" ", 0));
        Assert.True(u.Done);
    }

    [Theory]
    [InlineData("vieetj", "việt")]
    [InlineData("tieengs", "tiếng")]
    [InlineData("Nguyeenx", "Nguyễn")]
    [InlineData("nguwowif", "người")]
    [InlineData("hoaf", "hòa")]
    [InlineData("ddi", "đi")]
    [InlineData("quas", "quá")]
    [InlineData("gias", "giá")]
    [InlineData("bass", "bas")]    // tone key twice: literal
    [InlineData("tosz", "to")]     // z removes the tone
    [InlineData("aaa", "aa")]      // mark key again: undo
    public void Telex(string keys, string expected) => Assert.Equal(expected, Type(Make("telex"), keys));

    [Fact]
    public void Vni() => Assert.Equal("Việt Nam", Type(Make("vni"), "Vie65t Nam"));

    [Theory]
    [InlineData("nihongo", "にほんご")]
    [InlineData("kka", "っか")]
    [InlineData("matcha", "まっちゃ")]
    [InlineData("konnichiha", "こんにちは")]
    [InlineData("kanji", "かんじ")]
    [InlineData("kyou", "きょう")]
    [InlineData("shinbun", "しんぶん")]
    [InlineData("xa", "ぁ")]
    [InlineData("ltsu", "っ")]
    [InlineData("ra-men", "らーめん")]
    [InlineData("nn", "ん")]
    [InlineData("jaa", "じゃあ")]
    public void RomajiToHiragana(string romaji, string kana) => Assert.Equal(kana, Type(Make("translit:romaji-hiragana"), romaji));

    [Fact]
    public void RomajiToKatakana() => Assert.Equal("コーヒー", Type(Make("translit:romaji-katakana"), "ko-hi-"));

    [Fact]
    public void RomajiShowsPendingN()
    {
        var t = Make("translit:romaji-hiragana");
        Type(t, "kan", flush: false);
        Assert.Equal("かn", t.Composing);
        Assert.Equal("かん", t.Flush());
    }

    static ConversionDictionary Skk(string text) => ConversionDictionary.ParseSkk(text);

    [Fact]
    public void KanaKanjiConvertsSegmentBySegment()
    {
        var kk = new KanaKanji(Skk(";; comment\nにほん /日本/二本;two sticks/\nご /語/五/\nおおきi /大き/\n"));
        Type(kk, "にほんご", flush: false);
        kk.Convert();
        Assert.Equal("日本語", kk.Composing);
        Assert.Equal(["日本", "二本", "にほん", "ニホン"], kk.Candidates);
        Assert.Equal("日本", kk.Pick(0));
        Assert.Equal("語", kk.Composing);
        Assert.Equal("語", kk.Flush());
        Assert.Equal(0, Skk("おおきi /大き/\n").Count); // okuri-ari skipped
    }

    [Fact]
    public void KanaKanjiPrefersTheLongestReading()
    {
        var kk = new KanaKanji(Skk("にほん /日本/\nご /語/\nにほんご /日本語/\n"));
        Type(kk, "にほんご", flush: false);
        Assert.Equal("", kk.Input(" ", 0)); // space converts
        Assert.Equal("日本語", kk.Composing);
    }

    [Fact]
    public void KanaKanjiCyclesCandidatesWithKanaFallbacks()
    {
        var kk = new KanaKanji(Skk("かんじ /漢字/感じ/\n"));
        Type(kk, "かんじ", flush: false);
        var seen = new List<string>();
        for (int i = 0; i < 5; i++) { kk.Convert(); seen.Add(kk.Composing); }
        Assert.Equal(["漢字", "感じ", "かんじ", "カンジ", "漢字"], seen);
        Assert.True(kk.Backspace()); // cancels conversion
        Assert.Equal("かんじ", kk.Composing);
    }

    [Fact]
    public void KanaKanjiUnknownReadingFallsBackToKana()
    {
        var kk = new KanaKanji(Skk("かんじ /漢字/\n"));
        Type(kk, "ぬぬ", flush: false);
        Assert.Equal(["ぬぬ", "ヌヌ"], kk.Candidates);
        Assert.Equal("ヌヌ", kk.Pick(1));
    }

    [Fact]
    public void KanaKanjiLearnsPicks()
    {
        var dict = Skk("かんじ /漢字/感じ/\n");
        var kk = new KanaKanji(dict);
        Type(kk, "かんじ", flush: false);
        Assert.Equal("感じ", kk.Pick(1));
        Assert.Equal("感じ", dict.Lookup("かんじ")[0]);
    }

    [Fact]
    public void BundledJapaneseRomajiToKanji()
    {
        var kk = Make("kanakanji:romaji-hiragana", "ja");
        Type(kk, "nihongo", flush: false);
        Assert.Equal("にほんご", kk.Composing);
        kk.Input(" ", 0);
        Assert.Equal("日本語", kk.Composing);
        Assert.Equal("日本語", kk.Flush());
    }

    [Fact]
    public void BundledPinyinZhuyinCangjie()
    {
        Assert.Equal("中国", Type(Make("pinyin", "zh"), "zhongguo "));
        Assert.Equal("你好", Type(Make("pinyin", "zh"), "nihao "));
        Assert.Equal("中国", Type(Make("zhuyin", "zh-TW"), "ㄓㄨㄥㄍㄨㄛ "));
        Assert.Equal("我", Type(Make("cangjie", "zh-TW"), "hqi "));
        var py = Make("pinyin", "zh");
        Type(py, "zhong", flush: false);
        Assert.Equal("中", py.Candidates[0]);
    }

    [Fact]
    public void CedictAndTsvParsers()
    {
        var d = ConversionDictionary.ParseCedict("# header\n中國 中国 [Zhong1 guo2] /China/\n綠 绿 [lu:4] /green/\n");
        Assert.Equal(["中国"], d.Lookup("zhongguo"));
        Assert.Equal(["绿"], d.Lookup("lv"));
        var t = ConversionDictionary.ParseTsv("a\tB\t20\na\tA\t10\nb\tC\n");
        Assert.Equal(["A", "B"], t.Lookup("a"));
    }

    [Fact]
    public void KanaCycle()
    {
        Assert.Equal('が', Kana.Cycle('か'));
        Assert.Equal('か', Kana.Cycle('が'));
        Assert.Equal("ばぱは", string.Concat(Kana.Cycle('は'), Kana.Cycle('ば'), Kana.Cycle('ぱ')));
        Assert.Equal("っづつ", string.Concat(Kana.Cycle('つ'), Kana.Cycle('っ'), Kana.Cycle('づ')));
        Assert.Equal('ガ', Kana.Cycle('カ'));
        Assert.Equal('x', Kana.Cycle('x'));
        Assert.Equal("カタカナ", Kana.ToKatakana("かたかな"));
    }

    [Fact]
    public void Amharic() => Assert.Equal("ሰላም", Type(Make("translit:sera-am", "am"), "selam"));
}

public class MorseShiftTests
{
    static string Typed(IEnumerable<Effect> fx) => string.Concat(fx.OfType<Commit>().Select(c => c.Text));

    [Fact]
    public void ShiftCapitalizesTheNextLetterAndCapsLockEveryLetter()
    {
        var kb = new KeyboardState([Json.BuiltinLayout("morse")], new Settings(), _ => null, _ => null);
        kb.StartInput(false);
        var fx = new List<Effect>();
        void Code(string code, long at) { foreach (var c in code) fx.AddRange(kb.Do(new TextAction(c.ToString()))); fx.AddRange(kb.Tick(at)); }

        fx.AddRange(kb.Do(new ShiftAction()));
        Code(".-", 10_000);                          // A
        Assert.False(kb.Shift);                      // one-shot, used by the letter, not the dots
        Code(".-", 20_000);                          // a
        fx.AddRange(kb.Do(new CapsLockAction()));
        Code("-...", 30_000); Code("-...", 40_000);  // B B
        fx.AddRange(kb.Do(new SpaceAction()));
        Assert.Equal("AaBB ", Typed(fx));
        Assert.True(kb.Caps);
    }

    [Fact]
    public void SpaceDoesNotUseUpShift()
    {
        var kb = new KeyboardState([Json.BuiltinLayout("morse")], new Settings(), _ => null, _ => null);
        kb.StartInput(false);
        kb.Do(new ShiftAction());
        kb.Do(new SpaceAction());
        Assert.True(kb.Shift);
    }
}

using Keeb.Core;

public class DictionaryTests
{
    static readonly Geometry Qwerty = new(Json.BuiltinLayout("qwerty"), "base", 1000, 400);
    static readonly Func<char, char, bool> Adj = Qwerty.Adjacent;

    [Fact]
    public void WeightedDistance()
    {
        Assert.Equal(0, Dictionary.Distance("the", "the"));
        Assert.Equal(0.7f, Dictionary.Distance("teh", "the"), 3);          // transposition
        Assert.Equal(0.1f, Dictionary.Distance("cafe", "café"), 3);        // accent only
        Assert.Equal(1f, Dictionary.Distance("cat", "cats"), 3);
        Assert.True(Dictionary.Distance("cst", "cat", Adj) < Dictionary.Distance("cmt", "cat", Adj)); // s is next to a
        Assert.Equal(1f, Dictionary.Distance("cst", "cat"), 3);            // without a keyboard it's a plain substitution
        Assert.Equal(0.7f, Dictionary.Distance("teh", "the", max: 0.8f), 3); // a bound above the answer changes nothing
        Assert.Equal(float.PositiveInfinity, Dictionary.Distance("xyzzy", "the", max: 2)); // far words stop early
    }

    [Fact]
    public void ParsesAndCompletesByPrefixIgnoringAccents()
    {
        var d = Dictionary.Parse("# comment\ncafé\t50\ncafeteria\t10\ncab\t30\nzebra 5\n", "fr");
        Assert.Equal(4, d.Count);
        Assert.Equal(["café", "cafeteria"], d.Complete("cafe").Select(x => x.Word));
        Assert.Equal(["café", "cab", "cafeteria"], d.Complete("CA").Select(x => x.Word));
        Assert.Empty(d.Complete("x"));
        Assert.True(d.Contains("Café"));
        Assert.False(d.Contains("cafe"));
    }

    [Fact]
    public void BundledEnglishAutocorrectsTehAndRevertsOnBackspace()
    {
        var kb = new KeyboardState([Json.BuiltinLayout("qwerty")], new Settings());
        kb.Geometry = Qwerty;
        kb.Do(new TextAction("t"));
        kb.Do(new TextAction("e"));
        var fx = kb.Do(new TextAction("h"));
        Assert.Contains(new SetComposing("teh"), fx);
        var strip = Assert.Single(fx.OfType<Suggestions>(), s => s.Words.Count > 0);
        Assert.Equal("the", strip.Words[strip.Highlight]);

        fx = kb.Do(new SpaceAction());
        Assert.Equal("the ", Assert.Single(fx.OfType<Commit>()).Text);

        fx = kb.Do(new BackspaceAction());
        Assert.Contains(new DeleteText(4), fx);
        Assert.Contains(new SetComposing("teh"), fx);

        fx = kb.Do(new SpaceAction()); // learned: no second correction
        Assert.Equal("teh ", Assert.Single(fx.OfType<Commit>()).Text);
        Assert.DoesNotContain(kb.Do(new BackspaceAction()), e => e is DeleteText);
    }

    [Fact]
    public void RevertOnlyRightAfterTheCorrection()
    {
        var s = new Suggest(Json.BuiltinDictionary("en")!) { Adjacent = Adj };
        Assert.Equal("the", s.WordEnded("teh", autocorrect: true));
        s.ForgetRevert();
        Assert.Null(s.TakeRevert());
        Assert.Equal("teh", s.WordEnded("teh", autocorrect: false));
        Assert.Null(s.TakeRevert());
        Assert.Equal("hello", s.WordEnded("hello", autocorrect: true));
        Assert.Null(s.TakeRevert());
    }

    [Fact]
    public void KeepsKnownWordsAndCase()
    {
        var s = new Suggest(Json.BuiltinDictionary("en")!) { Adjacent = Adj };
        Assert.Null(s.Correction("then"));
        Assert.Equal("The", s.Correction("Teh"));
        Assert.Contains("the", s.For("th"));
        Assert.Equal(3, s.For("th").Count);
    }

    [Fact]
    public void CafeSuggestsCafe()
    {
        var d = Json.BuiltinDictionary("en")!;
        if (!d.Contains("café")) d.Add("café", 50_000);
        var s = new Suggest(d) { Adjacent = Adj };
        Assert.Contains("café", s.For("cafe"));
    }

    [Fact]
    public void CorrectionsSeeLearningAfterTheSameQuery()
    {
        var d = Dictionary.Parse("the\t1000", "en");
        var s = new Suggest(d);
        Assert.Equal("the", s.Correction("thw"));
        d.Learn("thq", 100_000); // a new rival near "thw": the cached scan must not hide it
        Assert.Equal("thq", s.Correction("thw"));
    }

    [Fact]
    public void NoAutocorrectForNoSpaceLanguages()
    {
        var d = Dictionary.Parse("ภาษา\t100\n", "th");
        var s = new Suggest(d);
        Assert.NotNull(s.Correction("ภาษ"));
        Assert.Equal("ภาษ", s.WordEnded("ภาษ", autocorrect: true));
        Assert.True(Words.IsNoSpaceLanguage("ja-JP"));
        Assert.True(Words.IsNoSpaceLanguage("zh"));
        Assert.False(Words.IsNoSpaceLanguage("en-US"));
    }

    [Fact]
    public void TurkishCasing()
    {
        Assert.Equal("İ", Words.Upper("i", "tr"));
        Assert.Equal("ı", Words.Lower("I", "tr"));
        Assert.Equal("I", Words.Upper("i", "en"));
        Assert.Equal("istanbul", Words.Fold("İstanbul", "tr"));
        var d = Dictionary.Parse("istanbul\t10\n", "tr");
        Assert.True(d.Contains("İstanbul"));
    }

    [Fact]
    public void WordBoundariesAreUnicode()
    {
        Assert.Equal("café", Words.LastWord("hello café"));
        Assert.Equal("мир", Words.LastWord("привет, мир"));
        Assert.Equal("don't", Words.LastWord("I don't"));
        Assert.Equal("", Words.LastWord("done."));
        Assert.Equal("über", Words.LastWord("(über"));
        Assert.Equal("café", Words.LastWord("a café")); // combining acute
        Assert.Equal("नमस्ते", Words.LastWord("hi नमस्ते"));           // virama and matras are marks
        Assert.True(Words.IsWordChar('ж'));
        Assert.False(Words.IsWordChar('-'));
    }

    [Fact]
    public void FoldKeepsHangulAndStandaloneMarks()
    {
        Assert.Equal("한국", Words.Fold("한국"));
        Assert.Equal("नमस्ते", Words.Fold("नमस्ते"));
        Assert.Equal("uber", Words.Fold("Über"));
    }

    [Fact]
    public void LearningAddsUserWords()
    {
        var d = Dictionary.Parse("hello\t100\n", "en");
        Assert.False(d.Contains("keeb"));
        d.Learn("keeb"); // once: only noted, so a one-off typo is never suggested back
        Assert.False(d.Contains("keeb"));
        Assert.True(d.SeenOnce("keeb"));
        Assert.Empty(d.Complete("kee"));
        d.Learn("Keeb"); // twice: learned, with both uses
        Assert.True(d.Contains("keeb"));
        Assert.False(d.SeenOnce("keeb"));
        Assert.Equal(2, d.UserWords["keeb"]);
        Assert.Contains("keeb", d.ExportUserWords().ToLowerInvariant());
        d.Learn("hello"); // a listed word counts from its first use
        Assert.Equal(1, d.UserWords["hello"]);
        d.Learn("zap", confirmed: true); // the user said so (picked it, undid its autocorrect)
        Assert.True(d.Contains("zap"));
        var d2 = Dictionary.Parse("", "en");
        d2.ImportUserWords(d.ExportUserWords());
        Assert.True(d2.Contains("keeb"));
    }

    [Fact]
    public void BilingualMergeNormalizesFrequency()
    {
        var en = Dictionary.Parse("the\t1000000\nhouse\t1000\n", "en");
        var de = Dictionary.Parse("das\t10\nhaus\t1\n", "de");
        var both = Dictionary.Merge(en, de);
        Assert.True(both.Contains("haus") && both.Contains("house"));
        Assert.True(both.Frequency("das") > both.Frequency("house")); // "das" is as common in German as "the" in English
    }

    [Fact]
    public void AospCombinedFormat()
    {
        var d = Dictionary.ParseAospCombined("""
            dictionary=main:es,locale=es,description=x,date=1,version=18
             word=de,f=225
              bigram=este,f=1
             word=la, f=216
             word=gilipollas,f=100,possibly_offensive=true
             word=dunno,f=0
            """, "es");
        Assert.Equal(2, d.Count);
        Assert.True(d.Frequency("de") > d.Frequency("la"));
    }

    [Theory]
    [InlineData("en", "the")]
    [InlineData("de", "und")]
    [InlineData("ru", "что")]
    [InlineData("es", "que")]
    [InlineData("hi", "है")]
    [InlineData("sr", "је")]
    [InlineData("th", "ที่")]
    public void BundledDictionariesLoad(string lang, string common)
    {
        var d = Json.BuiltinDictionary(lang)!;
        Assert.True(d.Count >= 5000, $"{lang}: {d.Count}");
        Assert.True(d.Contains(common));
    }
}

public class LearnedSuggestionTests
{
    [Fact]
    public void LearnedWordComesBackForItsPrefixOverFrequentNearMisses()
    {
        var d = Dictionary.Parse("for\t100000\nor\t90000\nof\t80000", "en");
        var s = new Suggest(d);
        Assert.DoesNotContain("zorbly", s.For("zor"));
        d.Learn("zorbly");
        Assert.DoesNotContain("zorbly", s.For("zor")); // typed once isn't enough
        d.Learn("zorbly");
        Assert.Contains("zorbly", s.For("zor"));
    }

    [Fact]
    public void NextWordPairsRankLearnedFirst()
    {
        var d = Dictionary.Parse("good\t100\nmorning\t50\nnight\t40\nluck\t30\n", "en");
        d.ImportPairs("good\tmorning\t3\ngood\tnight\t2\ngood\tluck\t1\n");
        Assert.Equal(["morning", "night", "luck"], d.Next("Good"));
        d.LearnPair("good", "luck");
        Assert.Equal("luck", d.Next("good")[0]);
        Assert.Empty(d.Next("night"));

        var copy = Dictionary.Parse("", "en");
        copy.ImportPairs(d.ExportUserPairs(), learned: true);
        Assert.Equal(["luck"], copy.Next("good"));
    }

    [Fact]
    public void AospBigramsBecomePairs()
    {
        var d = Dictionary.ParseAospCombined(
            " word=der,f=254\n  bigram=Welt,f=3\n  bigram=Stadt,f=1\n  bigram=Ukraine,f=2\n word=Welt,f=200\n word=Stadt,f=190\n", "de");
        Assert.Equal(["Welt", "Stadt"], d.Next("der")); // Ukraine isn't listed, so it isn't predicted
        Assert.Equal(3, d.Count);
    }

    [Fact]
    public void BundledPairsLoad() => Assert.Contains("Welt", Json.BuiltinDictionary("de")!.Next("der"));

    [Fact]
    public void BilingualLearningIsKept()
    {
        var en = Dictionary.Parse("good\t10\n", "en");
        var both = Dictionary.Merge(en, Dictionary.Parse("gut\t10\n", "de"));
        both.Learn("keeb");
        both.Learn("keeb");
        both.LearnPair("good", "keeb");
        Assert.Equal(2, en.UserWords["keeb"]); // the main list is the one the app saves
        Assert.Equal(["keeb"], en.Next("good"));
    }

    [Fact]
    public void ForgetALearnedWord()
    {
        var d = Dictionary.Parse("good\t10\ngoodness\t5\n", "en");
        d.Learn("goodd", confirmed: true);
        d.LearnPair("good", "goodd");
        d.Learn("good");
        Assert.Contains(d.Complete("good"), c => c.Word == "goodd");
        Assert.True(d.Forget("goodd"));
        Assert.DoesNotContain(d.Complete("good"), c => c.Word == "goodd"); // unlisted: gone completely
        Assert.Empty(d.Next("good"));
        Assert.True(d.Forget("good"));
        Assert.True(d.Contains("good")); // listed: stays, just unlearned
        Assert.False(d.Forget("goodness")); // never learned
    }

    [Fact]
    public void TrieWalkFindsExactlyWhatAFullScanFinds()
    {
        var de = Json.BuiltinDictionary("de")!;
        var geo = new Geometry(Json.BuiltinLayout("qwertz"), "base", 400, 200);
        var adjacent = geo.Adjacent;
        var rnd = new Random(3);
        var words = de.All.Select(w => w.Word).ToList();
        for (int n = 0; n < 100; n++)
        {
            var w = Words.Lower(words[rnd.Next(words.Count)], "de").ToCharArray().ToList();
            for (int e = rnd.Next(1, 3); e > 0 && w.Count > 1; e--) // one or two typos
            {
                int i = rnd.Next(w.Count - 1);
                switch (rnd.Next(4))
                {
                    case 0: w[i] = (char)('a' + rnd.Next(26)); break;
                    case 1: w.RemoveAt(i); break;
                    case 2: w.Insert(i, (char)('a' + rnd.Next(26))); break;
                    default: (w[i], w[i + 1]) = (w[i + 1], w[i]); break;
                }
            }
            var typed = new string([.. w]);
            var scan = de.Entries.Where(x => Dictionary.Distance(typed, x.Lower, adjacent, 2) <= 2).Select(x => x.Lower).ToHashSet();
            var walk = de.Near(typed, 2, geo.AdjacentFolded).Where(x => Dictionary.Distance(typed, x.Lower, adjacent, 2) <= 2).Select(x => x.Lower).ToHashSet();
            Assert.True(scan.SetEquals(walk), $"{typed}: scan {string.Join(",", scan.Except(walk))} walk {string.Join(",", walk.Except(scan))}");
        }
    }
}

public class AutocorrectTuningTests
{
    static readonly Layout L = Json.BuiltinLayout("qwerty");
    static Key Text(string t) => L.Layers[0].Rows.SelectMany(r => r.Keys).First(k => k.Tap is TextAction a && a.Text == t);
    static Key Space => L.Layers[0].Rows.SelectMany(r => r.Keys).First(k => k.Tap is SpaceAction);

    static string TypeWord(KeyboardState kb, string w)
    {
        var fx = new List<Effect>();
        foreach (var c in w) fx.AddRange(kb.Handle(new(GestureKind.Tap, 1, Text(c.ToString()), 0) { Final = true }));
        fx.AddRange(kb.Handle(new(GestureKind.Tap, 1, Space, 0) { Final = true }));
        return string.Concat(fx.OfType<Commit>().Select(c => c.Text));
    }

    static KeyboardState New(Settings s) => new([L], s, lang => Dictionary.Parse("the\t1000\nthen\t300\nhello\t100\n", lang), _ => null);

    [Fact]
    public void NeverCorrectLeavesTheWordAlone()
    {
        Assert.Equal("the ", TypeWord(New(new Settings()), "teh"));
        Assert.Equal("teh ", TypeWord(New(new Settings { NeverCorrect = ["Teh"] }), "teh"));
    }

    [Fact]
    public void StrengthSetsHowSureAutocorrectMustBe()
    {
        Assert.Equal(0.85f, Suggest.ThresholdFor(Strength.Mild));
        Assert.True(Suggest.ThresholdFor(Strength.Strong) < Suggest.ThresholdFor(Strength.Normal));
        var kb = New(new Settings { AutocorrectStrength = Strength.Mild });
        Assert.Equal(0.85f, kb.Suggest!.Threshold);
        kb.Settings = new Settings { AutocorrectStrength = Strength.Strong };
        Assert.Equal(0.4f, kb.Suggest!.Threshold);
    }
}

public class EnglishPredictionTests
{
    [Fact]
    public void BundledEnglishPredictsTheNextWord()
    {
        var en = Json.BuiltinDictionary("en")!;
        Assert.Contains("think", en.Next("i"));
        Assert.Contains("can", en.Next("you"));
    }
}

public class LearningLimitTests
{
    [Fact]
    public void OldOneOffWordsGoFirst()
    {
        var d = Json.BuiltinDictionary("en")!;
        int listed = d.Count;
        d.Learn("keebword", 5); // used a lot
        for (int i = 0; i < 120; i++) d.Learn($"zz{i:D3}x", confirmed: true); // one-offs, oldest first
        d.LearnPair("the", "zz000x");
        Assert.True(d.TrimLearned(maxNewWords: 100));
        Assert.True(d.IsLearned("keebword"));
        Assert.False(d.IsLearned("zz000x")); // the oldest one-off
        Assert.False(d.Contains("zz000x"));
        Assert.Empty(d.Complete("zz000")); // out of the trie too
        Assert.DoesNotContain("zz000x", d.Next("the", 200));
        Assert.True(d.IsLearned("zz119x")); // the newest stay
        Assert.Equal(listed + 90, d.Count); // down to 90%, so it doesn't trim on every save
        Assert.True(d.Contains("the")); // listed words are never touched
        Assert.False(d.TrimLearned(maxNewWords: 100)); // under the limit now
    }

    [Fact]
    public void PairsAreCappedPerWordAndInAll()
    {
        var d = Json.BuiltinDictionary("en")!;
        for (int i = 0; i < 300; i++) { d.Learn($"w{i}", confirmed: true); d.LearnPair("the", $"w{i}"); }
        d.LearnPair("the", "w7", 10);
        d.TrimLearned(maxPerWord: 50);
        var next = d.Next("the", 1000);
        Assert.Equal("w7", next[0]);
        Assert.True(d.UserPairCount <= 50);
        for (int i = 0; i < 300; i++) { d.Learn($"p{i}", confirmed: true); d.LearnPair($"p{i}", "the"); }
        d.TrimLearned(maxPairs: 100);
        Assert.Equal(90, d.UserPairCount);
        Assert.Equal("w7", d.Next("the", 1)[0]); // the strongest pair is kept
    }

    [Fact]
    public void RecencySurvivesASaveAndLoad()
    {
        var d = Json.BuiltinDictionary("en")!;
        foreach (var w in new[] { "zzc", "zza", "zzb" }) d.Learn(w, confirmed: true);
        d.Learn("zzc"); // zzc again: count 2, and the most recent
        d.Learn("zzb"); // and zzb: both now at 2, zzb the latest
        var copy = Json.BuiltinDictionary("en")!;
        copy.ImportUserWords(d.ExportUserWords());
        copy.TrimLearned(maxNewWords: 2); // keeps one: of the two used twice, the more recent
        Assert.True(copy.IsLearned("zzb"));
        Assert.False(copy.IsLearned("zzc"));
        Assert.False(copy.IsLearned("zza"));
    }

    [Fact]
    public void DroppedWordsLeaveNoBranchesBehind()
    {
        var d = Json.BuiltinDictionary("en")!;
        int nodes = d.NodeCount();
        for (int i = 0; i < 500; i++) d.Learn($"qx{i}zv", confirmed: true);
        d.Learn("theqzz", confirmed: true); // shares "the" with listed words
        Assert.True(d.NodeCount() > nodes);
        d.Forget("theqzz");
        d.TrimLearned(maxNewWords: 0);
        Assert.Equal(nodes, d.NodeCount()); // back to just the list's
        Assert.True(d.Contains("the"));
        Assert.Contains("the", d.Complete("th").Select(c => c.Word));
    }

    [Fact]
    public void WordsTypedOnceMakeNoPairsAndWaitAcrossSessions()
    {
        var d = Dictionary.Parse("good\t10\n", "en");
        d.Learn("zib");
        d.LearnPair("good", "zib"); // zib isn't learned yet: no pair
        Assert.Empty(d.Next("good"));
        var later = Dictionary.Parse("good\t10\n", "en"); // the keyboard restarted
        later.ImportSeenOnce(d.ExportSeenOnce());
        later.Learn("zib"); // the second time, in a later session
        Assert.True(later.Contains("zib"));
        later.LearnPair("good", "zib");
        Assert.Equal(["zib"], later.Next("good"));
        later.Learn("zob");
        Assert.True(later.Forget("zob") is false && !later.SeenOnce("zob")); // forgetting clears the note too
    }

    [Fact]
    public void WordsTypedOnceAreCapped()
    {
        var d = Dictionary.Parse("", "en");
        for (int i = 0; i <= Dictionary.MaxSeenOnce; i++) d.Learn($"w{i}");
        Assert.False(d.SeenOnce("w0")); // the oldest went
        Assert.True(d.SeenOnce($"w{Dictionary.MaxSeenOnce}"));
    }
}

public class BilingualTrimTests
{
    [Fact]
    public void TheMergedDictionaryIsKeptWithinTheLimitsToo()
    {
        var en = Dictionary.Parse("good\t10\n", "en");
        var de = Dictionary.Parse("gut\t10\n", "de");
        var kb = new KeyboardState([Json.LoadLayout("""{"name":"t","language":"en","layers":[{"id":"base","rows":["ab"]}]}""")],
            new Settings { BilingualWith = "de" }, lang => lang == "en" ? en : de, _ => null);
        var merged = kb.Suggest!.Dictionary;
        Assert.NotSame(en, merged);
        for (int i = 0; i < Dictionary.MaxNewWords + 500; i++) merged.Learn($"zq{i}", confirmed: true);
        kb.TrimLearned();
        Assert.True(merged.UserWords.Count <= Dictionary.MaxNewWords);
        Assert.True(en.UserWords.Count > Dictionary.MaxNewWords); // the saved one is trimmed when it's saved
    }
}

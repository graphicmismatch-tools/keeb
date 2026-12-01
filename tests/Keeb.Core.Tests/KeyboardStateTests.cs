using Keeb.Core;

public class KeyboardStateTests
{
    static readonly Layout Layered = Json.LoadLayout("""
        {"name":"layered","language":"en","layers":[
          {"id":"base","rows":[{"keys":["ab",
            {"id":"mo","tap":{"type":"layer","mode":"MO","target":"sym"}},
            {"id":"tg","tap":{"type":"layer","mode":"TG","target":"sym"}},
            {"id":"osl","tap":{"type":"layer","mode":"OSL","target":"sym"}},
            {"tap":{"type":"shift"}}, {"tap":{"type":"space"}}, {"tap":{"type":"backspace"}}, {"tap":{"type":"enter"}},
            {"tap":{"type":"nextLayout"}}]}]},
          {"id":"sym","rows":[{"keys":["12", {"tap":{"type":"layer","mode":"TO","target":"base"}}]}]}
        ]}
        """);

    // No dictionaries: typing commits straight away.
    static KeyboardState New(params Layout[] layouts) => new(layouts.Length == 0 ? [Layered] : layouts, new Settings(), _ => null, _ => null);

    static Key K(Layout l, string name) => l.Layers.SelectMany(x => x.Rows).SelectMany(r => r.Keys).First(k => k.Name == name);

    static string Committed(IEnumerable<Effect> fx) => string.Concat(fx.OfType<Commit>().Select(c => c.Text));

    [Fact]
    public void MomentaryLayerWhileHeld()
    {
        var kb = New();
        var fx = kb.Handle(new(GestureKind.Press, 1, K(Layered, "mo"), 0));
        Assert.Contains(new ShowLayout(0, "sym"), fx);
        Assert.Equal("sym", kb.Layer.Id);
        kb.Handle(new(GestureKind.Press, 2, K(Layered, "1"), 10));
        Assert.Equal("1", Committed(kb.Handle(new(GestureKind.Tap, 2, K(Layered, "1"), 20) { Final = true })));
        Assert.Equal("sym", kb.Layer.Id);
        fx = kb.Handle(new(GestureKind.Tap, 1, K(Layered, "mo"), 30) { Final = true });
        Assert.Contains(new ShowLayout(0, "base"), fx);
        Assert.Equal("base", kb.Layer.Id);
    }

    [Fact]
    public void ToggleLayer()
    {
        var kb = New();
        kb.Do(new LayerAction(LayerMode.TG, "sym"));
        Assert.Equal("sym", kb.Layer.Id);
        kb.Do(new TextAction("1"));
        Assert.Equal("sym", kb.Layer.Id);
        kb.Do(new LayerAction(LayerMode.TG, "sym"));
        Assert.Equal("base", kb.Layer.Id);
        kb.Do(new LayerAction(LayerMode.TG, "sym"));
        kb.Do(new LayerAction(LayerMode.TO, "base"));
        Assert.Equal("base", kb.Layer.Id);
    }

    [Fact]
    public void OneShotLayerLastsOneKey()
    {
        var kb = New();
        kb.Do(new LayerAction(LayerMode.OSL, "sym"));
        Assert.Equal("sym", kb.Layer.Id);
        var fx = kb.Do(new TextAction("2"));
        Assert.Equal("2", Committed(fx));
        Assert.Contains(new ShowLayout(0, "base"), fx);
        Assert.Equal("base", kb.Layer.Id);
    }

    [Fact]
    public void ShiftIsOneShotCapsSticks()
    {
        var kb = New();
        kb.Do(new ShiftAction());
        Assert.Equal("B", kb.LabelFor(K(Layered, "b")));
        Assert.Equal("A", Committed(kb.Do(new TextAction("a"))));
        Assert.Equal("a", Committed(kb.Do(new TextAction("a"))));
        kb.Do(new CapsLockAction());
        Assert.Equal("AB", Committed(kb.Do(new TextAction("a"))) + Committed(kb.Do(new TextAction("b"))));
        kb.Do(new CapsLockAction());
        Assert.Equal("a", Committed(kb.Do(new TextAction("a"))));
    }

    [Fact]
    public void DoubleTapShiftIsCaps()
    {
        var kb = New();
        var shift = K(Layered, "ShiftAction");
        kb.Handle(new(GestureKind.Tap, 1, shift, 1000) { Final = true });
        kb.Handle(new(GestureKind.Tap, 1, shift, 1200) { Final = true });
        Assert.True(kb.Caps);
        kb.Handle(new(GestureKind.Tap, 1, shift, 3000) { Final = true });
        Assert.False(kb.Caps);
        Assert.False(kb.Shift);
    }

    [Fact]
    public void TurkishShiftUsesTheLayoutLanguage()
    {
        var kb = New(Json.BuiltinLayout("tr"));
        kb.Do(new ShiftAction());
        Assert.Equal("İ", Committed(kb.Do(new TextAction("i"))));
        kb.Do(new ShiftAction());
        Assert.Equal("I", Committed(kb.Do(new TextAction("ı"))));
    }

    [Fact]
    public void OneShotModifierSendsAKey()
    {
        var kb = New();
        kb.Do(new ModifierAction(Mods.Ctrl));
        Assert.Contains(new SendKey("c", Mods.Ctrl), kb.Do(new TextAction("c")));
        Assert.Equal("c", Committed(kb.Do(new TextAction("c"))));
        Assert.Contains(new SendKey("Left", Mods.None), kb.Do(new KeyCodeAction(KeyCode.Left)));
    }

    [Fact]
    public void NextLayoutCyclesEnabledLayouts()
    {
        var kb = new KeyboardState([Layered, Json.BuiltinLayout("ru"), Json.BuiltinLayout("el")],
            new Settings { EnabledLayouts = ["layered", "el"] }, _ => null, _ => null);
        Assert.Contains(new ShowLayout(2, "base"), kb.Do(new NextLayoutAction()));
        Assert.Equal("el", kb.Layout.Name);
        kb.Do(new NextLayoutAction());
        Assert.Equal("layered", kb.Layout.Name);
    }

    [Fact]
    public void MacroAndToggleFeature()
    {
        var kb = New();
        Assert.Equal("ab", Committed(kb.Do(new MacroAction([new TextAction("a"), new TextAction("b")]))));
        var fx = kb.Do(new ToggleFeatureAction(Feature.Swipe));
        Assert.False(kb.Settings.Swipe);
        Assert.Contains(fx, e => e is SettingsChanged);
    }

    [Fact]
    public void UnicodeHexEntry()
    {
        var kb = New();
        kb.Do(new UnicodeHexAction());
        foreach (var c in "1F600") kb.Do(new TextAction(c.ToString()));
        Assert.Equal("😀", Committed(kb.Do(new SpaceAction())));
        Assert.Equal("a", Committed(kb.Do(new TextAction("a")))); // back to normal
    }

    [Fact]
    public void BackspaceWithNothingComposingDeletesInTheEditor()
    {
        var kb = New();
        Assert.Contains(new DeleteBackward(), kb.Do(new BackspaceAction()));
    }

    [Fact]
    public void EffectiveSettingsForSensitiveFields()
    {
        var s = new Settings { EnabledLayouts = ["a"] };
        var e = s.Effective(inputIsSensitive: true);
        Assert.False(e.Suggestions);
        Assert.False(e.Autocorrect);
        Assert.False(e.Learning);
        Assert.True(e.Flick);
        Assert.True(s.Suggestions);
        e.EnabledLayouts.Add("b");
        Assert.Single(s.EnabledLayouts);
        Assert.True(s.Effective(false).Suggestions);

        var kb = new KeyboardState([Json.BuiltinLayout("qwerty")], new Settings());
        kb.StartInput(inputIsSensitive: true);
        foreach (var c in "teh") Assert.DoesNotContain(kb.Do(new TextAction(c.ToString())), f => f is SetComposing);
        Assert.Equal(" ", Committed(kb.Do(new SpaceAction())));
    }

    [Fact]
    public void KanaCycleOnTheComposingKana()
    {
        var kb = new KeyboardState([Json.BuiltinLayout("ja-hiragana-flick")], new Settings(), _ => null,
            _ => Keeb.Core.Composers.ConversionDictionary.ParseSkk("かんじ /漢字/\n"));
        kb.Do(new TextAction("か"));
        Assert.Contains(new SetComposing("が"), kb.Do(new KanaCycleAction()));
        Assert.Contains(new SetComposing("か"), kb.Do(new KanaCycleAction()));
    }

    [Fact]
    public void DictionariesAreLoadedOnceAndLearningSurvivesLayoutSwitches()
    {
        int loads = 0;
        var kb = new KeyboardState([Json.BuiltinLayout("ja-hiragana-flick"), Layered], new Settings(), _ => null,
            _ => { loads++; return Keeb.Core.Composers.ConversionDictionary.ParseSkk("かんじ /漢字/感じ/\n"); });
        var dict = ((Keeb.Core.Composers.KanaKanji)kb.Composer!).Dictionary;
        foreach (var c in "かんじ") kb.Do(new TextAction(c.ToString()));
        Assert.Equal("感じ", Committed(kb.PickSuggestion(1)));
        kb.Do(new NextLayoutAction());
        kb.Do(new NextLayoutAction());
        Assert.Equal("ja-hiragana-flick", kb.Layout.Name);
        Assert.Same(dict, ((Keeb.Core.Composers.KanaKanji)kb.Composer!).Dictionary);
        Assert.Equal(1, loads);
        foreach (var c in "かんじ") kb.Do(new TextAction(c.ToString()));
        Assert.Equal("感じ", kb.CurrentSuggestions[0]);
    }

    [Fact]
    public void FlickLayoutsTypeCapitalsByCircleAndFlickBack()
    {
        var kb = new KeyboardState([Json.BuiltinLayout("flickboard-en")], new Settings { Suggestions = false, Autocorrect = false });
        var o = kb.Layout.Layers[0].Rows.SelectMany(r => r.Keys).Single(k => k.Tap == new TextAction("o"));
        string composing = "";
        void Do(GestureKind kind, FlickDir dir = default) =>
            composing = kb.Handle(new(kind, 1, o, 0) { Dir = dir, Final = true }).OfType<SetComposing>().Last().Text;
        kb.Do(new TextAction("x")); // past the sentence start, so plain letters stay lower case
        Do(GestureKind.Flick, FlickDir.N);
        Do(GestureKind.ReturnFlick, FlickDir.N);
        Do(GestureKind.Circle);
        Do(GestureKind.Tap);
        Assert.Equal("xuUOo", composing);
    }

    [Fact]
    public void AutoCapsShiftsOnceAndNeverOverridesTheUser()
    {
        var kb = New();
        Assert.Contains(new Redraw(), kb.CapsHint(true));
        Assert.True(kb.Shift);
        Assert.Equal("A", Committed(kb.Do(new TextAction("a"))));
        Assert.False(kb.Shift);
        kb.CapsHint(false);
        Assert.Equal("b", Committed(kb.Do(new TextAction("b"))));

        kb.CapsHint(true);
        kb.CapsHint(false); // cursor moved mid-sentence: the automatic shift goes away
        Assert.False(kb.Shift);

        kb.Do(new ShiftAction()); // the user's own shift stays
        kb.CapsHint(false);
        Assert.True(kb.Shift);

        var off = New();
        off.Settings = new Settings { AutoCaps = false };
        off.CapsHint(true);
        Assert.False(off.Shift);
    }

    [Fact]
    public void AutoCapsSkipsComposers()
    {
        var kb = New(Json.BuiltinLayout("hi"));
        kb.CapsHint(true);
        Assert.NotNull(kb.Composer); // ITRANS: "A" is आ, not a capital
        Assert.False(kb.Shift);
    }

    static KeyboardState WithWords() =>
        new([Layered], new Settings(), l => Dictionary.Parse("hello\t100\nhelp\t50\n", l), _ => null);

    static string Typed(IEnumerable<Effect> fx, string before)
    {
        foreach (var e in fx)
            before = e switch
            {
                DeleteText d => before[..^d.Length],
                Commit c => before + c.Text,
                _ => before,
            };
        return before;
    }

    [Fact]
    public void DoubleSpaceTypesAPeriod()
    {
        var kb = New(); // no dictionary: letters commit straight away
        kb.Handle(new(GestureKind.Tap, 1, K(Layered, "a"), 0) { Final = true });
        string text = Typed(kb.Handle(new(GestureKind.Tap, 1, Space, 100) { Final = true }), "a");
        text = Typed(kb.Handle(new(GestureKind.Tap, 1, Space, 300) { Final = true }), text);
        Assert.Equal("a. ", text);
        text = Typed(kb.Handle(new(GestureKind.Tap, 1, Space, 500) { Final = true }), text);
        Assert.Equal("a.  ", text); // no second period

        var slow = New();
        slow.Handle(new(GestureKind.Tap, 1, K(Layered, "a"), 0) { Final = true });
        slow.Handle(new(GestureKind.Tap, 1, Space, 100) { Final = true });
        Assert.Equal(" ", Committed(slow.Handle(new(GestureKind.Tap, 1, Space, 5000) { Final = true })));
    }

    static Key Space => Layered.Layers[0].Rows[0].Keys.First(k => k.Tap is SpaceAction);

    [Fact]
    public void PunctuationAfterASuggestionTakesItsSpace()
    {
        var kb = WithWords();
        foreach (var c in "hel") kb.Do(new TextAction(c.ToString()));
        int i = kb.CurrentSuggestions.ToList().IndexOf("hello");
        string text = Typed(kb.PickSuggestion(i), "");
        Assert.Equal("hello ", text);
        text = Typed(kb.Do(new TextAction(".")), text);
        Assert.Equal("hello. ", text);
        Assert.Empty(kb.Do(new SpaceAction()).OfType<Commit>()); // the space is already there

        kb.Do(new UtilAction(Util.Paste)); // unknown text now: never delete blindly
        Assert.DoesNotContain(kb.Do(new TextAction(",")), e => e is DeleteText);
    }

    [Fact]
    public void ScreenReaderDescriptions()
    {
        var kb = New();
        Assert.Equal("a", kb.Describe(K(Layered, "a")));
        Assert.Equal("Shift", kb.Describe(new ShiftAction()));
        kb.Do(new ShiftAction());
        Assert.Equal("Shift on", kb.Describe(new ShiftAction()));
        Assert.Equal("A", kb.Describe(K(Layered, "a")));
        Assert.Equal("Delete", kb.Describe(new BackspaceAction()));
        Assert.Equal("Paste plain", kb.Describe(new UtilAction(Util.PastePlain)));
        Assert.Equal("Page up", kb.Describe(new KeyCodeAction(KeyCode.PageUp)));
        Assert.Equal("?123", kb.Describe(new Key { Label = "?123", Tap = new LayerAction(LayerMode.TO, "symbols") }));
        Assert.Equal("symbols keys", kb.Describe(new LayerAction(LayerMode.TO, "symbols")));
    }

    [Fact]
    public void PredictsAndLearnsTheNextWord()
    {
        var dict = Dictionary.Parse("good\t100\nmorning\t50\nnight\t40\n", "en");
        dict.ImportPairs("good\tmorning\t2\ngood\tnight\t1\n");
        var kb = new KeyboardState([Layered], new Settings(), _ => dict, _ => null);
        foreach (var c in "good") kb.Do(new TextAction(c.ToString()));
        var fx = kb.Do(new SpaceAction());
        Assert.Equal(["morning", "night"], Assert.Single(fx.OfType<Suggestions>()).Words);
        Assert.Equal("night ", Committed(kb.PickSuggestion(1))); // picks chain: learns good→night
        Assert.Equal("night", dict.Next("good")[0]);

        Assert.Empty(kb.CurrentSuggestions); // nothing is known to follow "night"

        foreach (var c in "good") kb.Do(new TextAction(c.ToString()));
        kb.Do(new SpaceAction());
        kb.Do(new ShiftAction()); // shift keeps the strip
        Assert.Equal(["night", "morning"], kb.CurrentSuggestions);
        Assert.Contains(kb.Do(new TextAction(".")), e => e is Suggestions { Words.Count: 0 }); // punctuation clears it
    }

    [Fact]
    public void NoPredictionsInSensitiveFields()
    {
        var dict = Dictionary.Parse("good\t100\nmorning\t50\n", "en");
        dict.ImportPairs("good\tmorning\t1\n");
        var kb = new KeyboardState([Layered], new Settings(), _ => dict, _ => null);
        kb.StartInput(inputIsSensitive: true);
        foreach (var c in "good") kb.Do(new TextAction(c.ToString()));
        Assert.DoesNotContain(kb.Do(new SpaceAction()), e => e is Suggestions { Words.Count: > 0 });
        Assert.Equal(["morning"], dict.Next("good")); // and nothing learned
    }

    static string Composing(IEnumerable<Effect>? fx) => fx!.OfType<SetComposing>().Last().Text;

    [Fact]
    public void HardwareKeysGoThroughTheLayoutsComposer()
    {
        var ko = New(Json.BuiltinLayout("ko"));
        Assert.Equal("ㄱ", Composing(ko.HardwareKey("r"))); // R sits where ㄱ is
        Assert.Equal("가", Composing(ko.HardwareKey("k")));
        Assert.Contains(ko.HardwareKey("\n")!, e => e is FinishComposing); // enter keeps 가 as typed
        Assert.Equal("ㄲ", Composing(ko.HardwareKey("R"))); // shift layer
        Assert.NotNull(ko.HardwareKey("\b"));
        Assert.Null(ko.HardwareKey("\b")); // nothing composing: the app deletes

        var hi = New(Json.BuiltinLayout("hi"));
        foreach (var c in "namaste") hi.HardwareKey(c.ToString());
        Assert.Equal("नमस्ते ", Committed(hi.HardwareKey(" ")!));

        Assert.Null(New().HardwareKey("a")); // no composer
        Assert.Null(New(Json.BuiltinLayout("ja-hiragana-flick")).HardwareKey("a")); // rows don't line up
    }

    [Fact]
    public void EmailAndUrlFieldsSwapTheComma()
    {
        var qwerty = Json.BuiltinLayout("qwerty");
        var comma = qwerty.Layers[0].Rows.SelectMany(r => r.Keys).First(k => k.Tap is TextAction { Text: "," });
        var kb = New(qwerty);
        kb.StartInput(false, FieldKind.Email);
        Assert.Equal("@", kb.LabelFor(comma));
        Assert.Equal("@", Committed(kb.Handle(new(GestureKind.Tap, 1, comma, 0) { Final = true })));
        Assert.False(kb.Effective.Autocorrect);
        kb.StartInput(false, FieldKind.Url);
        Assert.Equal("/", kb.LabelFor(comma));
        kb.StartInput(false);
        Assert.Equal(",", kb.LabelFor(comma));
        Assert.True(kb.Effective.Autocorrect);
    }

    [Fact]
    public void NewWordsAreLearnedTheSecondTimeTheyreTyped()
    {
        var dict = Dictionary.Parse("hello\t100\nworld\t90\n", "en");
        var kb = new KeyboardState([Layered], new Settings { [Feature.Autocorrect] = false }, _ => dict, _ => null);
        void Type(string w) { foreach (var c in w) kb.Do(new TextAction(c.ToString())); kb.Do(new SpaceAction()); }
        List<string> After(string prefix) { foreach (var c in prefix) kb.Do(new TextAction(c.ToString())); var s = kb.CurrentSuggestions.ToList(); kb.Do(new SpaceAction()); return s; }
        Type("zorblax");
        Assert.DoesNotContain("zorblax", After("zor")); // typed once: a typo, maybe
        Type("zorblax");
        Assert.Contains("zorblax", After("zor")); // twice: a word
    }

    [Fact]
    public void UndoingAnAutocorrectLearnsTheWordAtOnce()
    {
        var dict = Dictionary.Parse("hello\t100\n", "en");
        var kb = new KeyboardState([Layered], new Settings(), _ => dict, _ => null);
        foreach (var c in "helo") kb.Do(new TextAction(c.ToString()));
        kb.Do(new SpaceAction()); // corrected to hello
        kb.Do(new BackspaceAction()); // undone: the user meant "helo"
        Assert.True(dict.IsLearned("helo"));
    }

    [Fact]
    public void LongPressForgetsALearnedSuggestion()
    {
        var dict = Dictionary.Parse("hello\t100\n", "en");
        dict.Learn("helo");
        dict.Learn("helo");
        var kb = new KeyboardState([Layered], new Settings(), _ => dict, _ => null);
        foreach (var c in "hel") kb.Do(new TextAction(c.ToString()));
        int i = kb.CurrentSuggestions.ToList().IndexOf("helo");
        Assert.True(i >= 0);
        Assert.Equal("helo", kb.ForgetSuggestion(i).Forgotten);
        Assert.DoesNotContain("helo", kb.CurrentSuggestions);
        Assert.Null(kb.ForgetSuggestion(kb.CurrentSuggestions.ToList().IndexOf("hello")).Forgotten); // listed words stay
    }

    [Fact]
    public void ReopensTheWordBeforeTheCursor()
    {
        var kb = new KeyboardState([Layered], new Settings(), l => Dictionary.Parse("world\t100\nwould\t90\n", l), _ => null);
        var fx = kb.Resume("the wrold", spaceAfter: true);
        Assert.Contains(new MarkComposing(5), fx);
        Assert.Equal("wrold", kb.Word);
        Assert.Contains("world", kb.CurrentSuggestions);
        fx = kb.PickSuggestion(kb.CurrentSuggestions.ToList().IndexOf("world"));
        Assert.Equal("world", Committed(fx)); // the space is already there: step over it
        Assert.Contains(new MoveCursor(1), fx);

        Assert.Empty(kb.Resume("the ", false)); // no word before the cursor
        Assert.Empty(New().Resume("the wrold", false)); // no dictionary, nothing to suggest
    }

    [Fact]
    public void ClipboardHistory()
    {
        var kb = New();
        kb.AddClip("first", 0);
        kb.AddClip("second", 10);
        kb.AddClip("first", 20); // copied again: moves to the front
        Assert.Equal(["first", "second"], kb.ClipItems().Select(c => c.Text));
        Assert.Equal("second", Committed(kb.PasteClip("second"))); // pasted as is: no space, not learned

        kb.Tick(KeyboardState.ClipMs + 30); // an hour later
        Assert.Empty(kb.ClipItems());

        var password = New();
        password.AddClip("secret", 0);
        password.StartInput(inputIsSensitive: true);
        Assert.Empty(password.ClipItems());

        var off = New();
        off.Settings = new Settings { Clipboard = false };
        off.AddClip("nope", 0);
        off.Settings = new Settings();
        Assert.Empty(off.ClipItems()); // never kept
    }

    [Fact]
    public void EmojiPagesReplaceTheEmojiLayer()
    {
        var qwerty = Json.BuiltinLayout("qwerty");
        int before = qwerty.Find("emoji")!.Rows.Sum(r => r.Keys.Count);
        var expanded = Emoji.Expand(qwerty);
        Assert.NotSame(qwerty, expanded);
        Assert.Equal(before, qwerty.Find("emoji")!.Rows.Sum(r => r.Keys.Count)); // the original is untouched
        var first = expanded.Find("emoji")!; // recent (favorites until something's typed), then every category, scrolling
        Assert.Equal(Emoji.Favorites[0], ((TextAction)first.Rows[1].Keys[0].Tap).Text); // row 0 is the tabs
        Assert.True(Emoji.IsRecentPage(first));
        var smileys = first.Scroll!.Sections[1];
        Assert.Equal("😀", ((TextAction)first.Rows[first.Scroll.From + (int)smileys.At].Keys[0].Tap).Text);
        var panel = new[] { first, expanded.Find(Emoji.EmoticonsId)! };
        Assert.DoesNotContain(expanded.Layers, l => l.Id.StartsWith("emoji-") || l.Id.StartsWith(Emoji.EmoticonsId + "-")); // one page each, no more
        Assert.All(panel, l =>
        {
            var area = l.Scroll!;
            Assert.Equal((1, l.Rows.Count - 2, (float)Emoji.RowsPerPage), (area.From, area.Count, area.Visible)); // everything between tabs and bottom scrolls, four rows show
            Assert.Equal(Emoji.PerRow, l.Rows[^1].Keys.Sum(k => k.Width), 3); // the bottom row spans the page
            Assert.Equal(Emoji.PerRow, l.Rows[0].Keys.Sum(k => k.Width), 3); // and so do the tabs
            Assert.Single(l.Rows[0].Keys, k => k.Highlight); // the first section's tab
            Assert.Equal(area.Sections.Select(x => x.Tab), l.Rows[0].Keys.Where(k => k.ScrollTo is not null));
            Assert.Equal(area.Sections.Select(x => x.At).Order(), area.Sections.Select(x => x.At)); // in order
            // Full rows, except the last of each section.
            var lastRows = area.Sections.Select(x => (int)x.At - 1).Skip(1).Append(area.Count - 1).Select(i => l.Rows[area.From + i]).ToHashSet();
            Assert.All(l.Rows.Skip(1).SkipLast(1), r => Assert.True(lastRows.Contains(r) || Math.Abs(r.Keys.Sum(k => k.Width) - Emoji.PerRow) < 0.01));
            // Gboard's bar: ABC, emoji, GIF, emoticons (the open one underlined), backspace.
            Assert.Contains(l.Rows[^1].Keys, k => k.Tap is UtilAction { Util: Util.Gifs });
            Assert.Contains(l.Rows[^1].Keys, k => k.Tap is LayerAction { Target: Emoji.EmoticonsId });
            Assert.Single(l.Rows[^1].Keys, k => k.Highlight);
            Assert.All(l.Rows.Skip(1).SkipLast(1).SelectMany(r => r.Keys), k => Assert.True(k.Flat)); // a bare grid, like Gboard's
        });
        Assert.Contains(first.Rows[0].Keys, k => k.Tap is UtilAction { Util: Util.EmojiSearch } && k.IconName == "search");
        Assert.Equal("sentiment_satisfied", first.Rows[0].Keys.First(k => k.Label == "Smileys & Emotion").IconName); // outline category icons
        var all = panel.SelectMany(l => l.Rows.Skip(1).SkipLast(1)).SelectMany(r => r.Keys).ToList();
        Assert.Equal(Emoji.All.Count + Emoji.Favorites.Length + Emoji.Emoticons.Sum(e => e.Faces.Length), all.Count);
        Assert.Contains(all, k => k.Tap is TextAction { Text: "¯\\_(ツ)_/¯" });
        Assert.Equal(5, all.First(k => k.Tap is TextAction { Text: "👍" }).LongPress.Count); // skin tones
        // Every page link goes to a page that exists.
        Assert.All(expanded.Layers.SelectMany(l => l.Rows).SelectMany(r => r.Keys).Select(k => k.Tap).OfType<LayerAction>(),
            a => Assert.NotNull(expanded.Find(a.Target)));
        Assert.DoesNotContain(Emoji.Expand(qwerty, e => e != "😀").Find("emoji")!.Rows.SelectMany(r => r.Keys), k => k.Tap is TextAction { Text: "😀" });
        Assert.All(expanded.Find(Emoji.EmoticonsId)!.Rows[1].Keys, k => Assert.Equal(1.8f, k.Width, 3)); // classic: five to a row
        var kaomoji = panel[1].Rows[^2].Keys;
        Assert.All(kaomoji, k => Assert.Equal(3, k.Width)); // the longer faces: three to a row, a third of the page each
    }

    [Fact]
    public void EmojiSuggestionForAnEnglishWord()
    {
        var kb = new KeyboardState([Layered], new Settings(), l => Dictionary.Parse("pizza\t100\n", l), _ => null);
        foreach (var c in "pizza") kb.Do(new TextAction(c.ToString()));
        int i = kb.CurrentSuggestions.ToList().IndexOf("🍕");
        Assert.True(i >= 0);
        Assert.Equal("🍕 ", Committed(kb.PickSuggestion(i)));
        Assert.False(kb.Suggest!.Dictionary.Contains("🍕")); // not learned as a word
    }

    [Fact]
    public void SpaceAfterAReopenedWordInsertsAWord()
    {
        // "hello world", tap after "hello", type " big": "hello big world", and "hello" isn't autocorrected.
        var kb = new KeyboardState([Layered], new Settings(), l => Dictionary.Parse("help\t1000\nbig\t50\n", l), _ => null);
        kb.Resume("helo", spaceAfter: true);
        var fx = kb.Do(new SpaceAction());
        Assert.Equal("helo ", Committed(fx));
        Assert.DoesNotContain(fx, e => e is MoveCursor);
        foreach (var c in "big") kb.Do(new TextAction(c.ToString()));
        Assert.Equal("big ", Committed(kb.Do(new SpaceAction()))); // the next word is ordinary again

        var th = new KeyboardState([Json.BuiltinLayout("th")], new Settings(), l => Dictionary.Parse("ภาษา\t1\n", l), _ => null);
        Assert.Empty(th.Resume("ภาษาไทย", false)); // no spaces between words: no word to reopen
    }

    [Fact]
    public void PreloadLoadsEachDictionaryOnce()
    {
        int loads = 0;
        var kb = new KeyboardState([Layered, Json.BuiltinLayout("qwertz")], new Settings(),
            l => { Interlocked.Increment(ref loads); Thread.Sleep(20); return Dictionary.Parse("x\t1\n", l); }, _ => null);
        Parallel.Invoke(kb.Preload, kb.Preload, () => kb.Do(new NextLayoutAction()));
        Assert.Equal(2, loads); // en and de, however many threads asked
        Assert.Equal("qwertz", kb.Layout.Name);
    }

    [Fact]
    public void RecordedMacroSurvivesARestart()
    {
        var settings = new Settings();
        var kb = new KeyboardState([Layered], settings, _ => null, _ => null);
        kb.Do(new UtilAction(Util.MacroRecord));
        kb.Do(new TextAction("a"));
        kb.Do(new TextAction("@"));
        kb.Do(new EnterAction());
        Assert.Contains(kb.Do(new UtilAction(Util.MacroRecord)), e => e is SettingsChanged);
        Assert.Equal(["a", "@@", "@enter"], settings.Macro);

        var restarted = new KeyboardState([Layered], Json.LoadSettings(Json.Save(settings)), _ => null, _ => null);
        var fx = restarted.Do(new UtilAction(Util.MacroPlay));
        Assert.Equal("a@", Committed(fx));
        Assert.Contains(fx, e => e is Enter);

        var pw = new KeyboardState([Layered], new Settings(), _ => null, _ => null);
        pw.StartInput(inputIsSensitive: true);
        pw.Do(new UtilAction(Util.MacroRecord));
        pw.Do(new TextAction("s"));
        pw.Do(new UtilAction(Util.MacroRecord));
        Assert.Empty(pw.Settings.Macro); // typed in a password field: never saved
        Assert.Equal("s", Committed(pw.Do(new UtilAction(Util.MacroPlay)))); // but still plays

        // Started in a password field, stopped in a normal one: still never saved.
        var across = new KeyboardState([Layered], new Settings(), _ => null, _ => null);
        across.StartInput(inputIsSensitive: true);
        across.Do(new UtilAction(Util.MacroRecord));
        across.Do(new TextAction("p"));
        across.StartInput(inputIsSensitive: false);
        across.Do(new TextAction("x"));
        across.Do(new UtilAction(Util.MacroRecord));
        Assert.Empty(across.Settings.Macro);

        var incognito = new KeyboardState([Layered], new Settings(), _ => null, _ => null) { Incognito = true };
        incognito.Do(new UtilAction(Util.MacroRecord));
        incognito.Do(new TextAction("i"));
        incognito.Do(new UtilAction(Util.MacroRecord));
        Assert.Empty(incognito.Settings.Macro);
    }

    [Fact]
    public void TextShortcutsOfferTheirPhrase()
    {
        var settings = new Settings { Shortcuts = { ["brb"] = "be right back" } };
        var kb = new KeyboardState([Layered], settings, l => Dictionary.Parse("bread\t100\n", l), _ => null);
        foreach (var c in "brb") kb.Do(new TextAction(c.ToString()));
        Assert.Equal("be right back", kb.CurrentSuggestions[0]);
        Assert.Equal("be right back ", Committed(kb.PickSuggestion(0)));
        foreach (var c in "Brb") kb.Do(new TextAction(c.ToString()));
        Assert.Equal("Be right back", kb.CurrentSuggestions[0]); // follows a capital, e.g. from auto-caps
        Assert.False(kb.Suggest!.Dictionary.Contains("be right back")); // a phrase isn't learned as a word
    }

    [Fact]
    public void OneHandedKeyCyclesOffLeftRightAndSaves()
    {
        var kb = new KeyboardState([Layered], new Settings(), _ => null, _ => null);
        var sides = Enumerable.Range(0, 3).Select(_ => Assert.Single(kb.Do(ActionSyntax.Parse("@onehanded")).OfType<SettingsChanged>()).Settings.OneHanded);
        Assert.Equal([Hand.Left, Hand.Right, Hand.Off], sides);
    }

    [Fact]
    public void IncognitoLearnsNothingUntilOff()
    {
        var dict = Dictionary.Parse("hello\t10\n", "en");
        var kb = new KeyboardState([Layered], new Settings(), _ => dict, _ => null);
        kb.Do(new UtilAction(Util.Incognito));
        Assert.Equal(kb.Layout.Name, kb.LabelFor(new SpaceAction())); // the incognito mark is an icon the shell draws
        foreach (var c in "zorblax") kb.Do(new TextAction(c.ToString()));
        kb.Do(new SpaceAction());
        kb.AddClip("secret", 0);
        Assert.False(dict.Contains("zorblax"));
        Assert.Empty(kb.ClipItems());
        kb.StartInput(false); // a new field: still incognito
        Assert.False(kb.Effective.Learning);
        kb.Do(new UtilAction(Util.Incognito));
        Assert.True(kb.Effective.Learning);
    }

    [Fact]
    public void AShortcutKeyIsNotAutocorrected()
    {
        var settings = new Settings { Shortcuts = { ["brb"] = "be right back" } };
        var kb = new KeyboardState([Layered], settings, l => Dictionary.Parse("bra\t1000\nbrb\t0\n", l), _ => null);
        foreach (var c in "brb") kb.Do(new TextAction(c.ToString()));
        Assert.Equal("brb ", Committed(kb.Do(new SpaceAction())));
    }
}

public class SelectTests
{
    static readonly Layout L = Json.BuiltinLayout("qwerty");
    static Key K(string name) => L.Layers[0].Rows.SelectMany(r => r.Keys).First(k => k.Tap.GetType().Name == name);

    [Fact]
    public void ShiftAndSpaceDragSelects()
    {
        var kb = new KeyboardState([L], new Settings(), _ => null, _ => null);
        var (shift, space) = (K("ShiftAction"), K("SpaceAction"));
        kb.Handle(new(GestureKind.Tap, 1, shift, 0) { Final = true });
        Assert.True(kb.Shift);
        var fx = kb.Handle(new(GestureKind.SpaceTrackpad, 2, space, 10) { Steps = -3 });
        Assert.Contains(new MoveCursor(-3, true), fx);
        fx = kb.Handle(new(GestureKind.Release, 2, space, 20) { Final = true });
        Assert.False(kb.Shift); // used up, like a typed capital
        Assert.Contains(new MoveCursor(2), kb.Handle(new(GestureKind.SpaceTrackpad, 3, space, 30) { Steps = 2 }));
    }

    [Fact]
    public void SentenceStartShiftOnlyMoves()
    {
        var kb = new KeyboardState([L], new Settings(), _ => null, _ => null);
        kb.CapsHint(true);
        Assert.True(kb.Shift);
        Assert.Contains(new MoveCursor(1), kb.Handle(new(GestureKind.SpaceTrackpad, 2, K("SpaceAction"), 10) { Steps = 1 }));
    }
}

public class EchoTests
{
    static readonly Layout L = Json.BuiltinLayout("qwerty");
    static Key K(string t) => L.Layers[0].Rows.SelectMany(r => r.Keys).First(k => t == " " ? k.Tap is SpaceAction : k.Tap is TextAction a && a.Text == t);
    static List<Effect> Type(KeyboardState kb, string s) => [.. s.SelectMany(c => kb.Handle(new(GestureKind.Tap, 1, K(c.ToString()), 0) { Final = true }))];

    [Fact]
    public void SaysCharactersOrWords()
    {
        var chars = new KeyboardState([L], new Settings { Echo = Echo.Characters }, _ => null, _ => null);
        Assert.Equal(["h", "i"], Type(chars, "hi").OfType<Speak>().Select(s => s.Text));
        var words = new KeyboardState([L], new Settings { Echo = Echo.Words }, l => Dictionary.Parse("hi\t10\n", l), _ => null);
        Assert.Equal(["hi"], Type(words, "hi ").OfType<Speak>().Select(s => s.Text));
        Assert.Empty(Type(new KeyboardState([L], new Settings(), _ => null, _ => null), "hi").OfType<Speak>());
    }

    [Fact]
    public void NeverInPasswordFields()
    {
        var kb = new KeyboardState([L], new Settings { Echo = Echo.Characters }, _ => null, _ => null);
        kb.StartInput(inputIsSensitive: true);
        Assert.Empty(Type(kb, "pw").OfType<Speak>());
    }
}

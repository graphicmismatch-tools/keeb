using Keeb.Core;

public class UtilityTests
{
    static readonly Layout Pad = Json.LoadLayout("""{"name":"p","language":"en","layers":[{"id":"base","rows":["ab"]}]}""");
    static KeyboardState New() { var kb = new KeyboardState([Pad], new Settings(), _ => null, _ => null); kb.StartInput(false); return kb; }
    static string Typed(KeyboardState kb, params KeyAction[] actions) =>
        string.Concat(actions.SelectMany(kb.Do).OfType<Commit>().Select(c => c.Text));
    static KeyAction T(string s) => new TextAction(s);
    static KeyAction U(Util u) => new UtilAction(u);

    [Fact]
    public void ClipboardAndMediaGoToThePlatform()
    {
        var kb = New();
        foreach (var u in new[] { Util.Cut, Util.Copy, Util.Paste, Util.SelectAll, Util.Undo, Util.Redo, Util.MediaPlayPause, Util.VolumeUp, Util.HideKeyboard })
            Assert.Contains(new Utility(u), kb.Do(U(u)));
    }

    [Fact]
    public void WordMovesAreCtrlArrows()
    {
        var kb = New();
        Assert.Contains(new SendKey("Left", Mods.Ctrl), kb.Do(U(Util.WordLeft)));
        Assert.Contains(new DeleteWordsBackward(1), kb.Do(U(Util.DeleteWord)));
    }

    [Fact]
    public void CapsWordLastsUntilTheWordEnds()
    {
        var kb = New();
        kb.Do(U(Util.CapsWord));
        Assert.True(kb.CapsWord);
        Assert.Equal("AB_1", Typed(kb, T("a"), T("b"), T("_"), T("1")));
        Assert.Equal("A", kb.LabelFor(T("a")));
        Assert.Equal(" a", Typed(kb, new SpaceAction(), T("a"))); // space ends it
        Assert.False(kb.CapsWord);
    }

    [Fact]
    public void RepeatReplaysTheLastKey()
    {
        var kb = New();
        Assert.Equal("aaa", Typed(kb, T("a"), U(Util.Repeat), U(Util.Repeat)));
        Assert.Contains(new Utility(Util.Copy), kb.Do(U(Util.Copy)).Concat(kb.Do(U(Util.Repeat))));
    }

    [Fact]
    public void DynamicMacroRecordsAndPlays()
    {
        var kb = New();
        kb.Do(U(Util.MacroRecord));
        Assert.True(kb.Recording);
        Assert.Equal("ab", Typed(kb, T("a"), T("b")));
        kb.Do(U(Util.MacroRecord));
        Assert.False(kb.Recording);
        Assert.Equal("abab", Typed(kb, U(Util.MacroPlay), U(Util.MacroPlay)));
    }

    [Theory]
    [InlineData("@copy", Util.Copy)] [InlineData("@SelectAll", Util.SelectAll)] [InlineData("@capsword", Util.CapsWord)]
    [InlineData("@mediaplaypause", Util.MediaPlayPause)]
    public void Syntax(string text, Util u)
    {
        Assert.Equal(new UtilAction(u), ActionSyntax.Parse(text));
        Assert.Equal(text.ToLowerInvariant(), ActionSyntax.Format(new UtilAction(u)));
        Assert.Equal(new UtilAction(u), Json.LoadLayout(Json.Save(new Layout { Name = "x", Layers = [new() { Rows = [new() { Keys = [new() { Tap = new UtilAction(u) }] }] }] })).Layers[0].Rows[0].Keys[0].Tap);
    }

    [Fact]
    public void CaseCycle()
    {
        Assert.Equal("HELLO WORLD", Words.CycleCase("hello world", "en"));
        Assert.Equal("Hello World", Words.CycleCase("HELLO WORLD", "en"));
        Assert.Equal("hello world", Words.CycleCase("Hello World", "en"));
        Assert.Equal("İSTANBUL", Words.CycleCase("istanbul", "tr"));
    }
}

public class PinnedClipTests
{
    static KeyboardState New(Settings? s = null) => new([Json.BuiltinLayout("qwerty")], s ?? new Settings(), _ => null, _ => null);

    [Fact]
    public void TheClipboardKeyOpensThePanel() =>
        Assert.Contains(new Utility(Util.Clipboard), New().Do(new UtilAction(Util.Clipboard)));

    [Fact]
    public void PinnedClipsComeFirstAndOutliveTheHistory()
    {
        var kb = New();
        kb.AddClip("one", 0);
        kb.AddClip("two", 1);
        Assert.Equal([("two", false), ("one", false)], kb.ClipItems());
        kb.TogglePin("one");
        Assert.Equal(["one"], kb.Pinned);
        Assert.Equal([("one", true), ("two", false)], kb.ClipItems());
        Assert.Contains(new Commit("two"), kb.PasteClip("two"));

        // History off (or empty): pins still show.
        var later = New(new Settings { Clipboard = false });
        later.Pinned = ["one"];
        later.AddClip("ignored", 0);
        Assert.Equal([("one", true)], later.ClipItems());
        later.TogglePin("one"); // unpin
        Assert.Empty(later.Pinned);
    }

    [Fact]
    public void DeleteAndClear()
    {
        var kb = New();
        kb.AddClip("a", 0);
        kb.AddClip("b", 1);
        kb.TogglePin("b");
        Assert.True(kb.DeleteClip("b")); // a pin went: save
        Assert.False(kb.DeleteClip("a"));
        Assert.Empty(kb.ClipItems());
        kb.AddClip("c", 2);
        kb.TogglePin("c");
        kb.ClearClips();
        Assert.Equal([("c", true)], kb.ClipItems()); // pins stay
    }

    [Fact]
    public void NoPinsInPasswordFields()
    {
        var kb = New();
        kb.Pinned = ["secret"];
        kb.StartInput(inputIsSensitive: true);
        Assert.Empty(kb.ClipItems());
    }
}

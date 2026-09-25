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

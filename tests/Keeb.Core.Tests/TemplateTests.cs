using Keeb.Core;

public class TemplateTests
{
    static readonly DateTime When = new(2026, 11, 28, 14, 5, 0);

    [Fact]
    public void ExpandsPlaceholders()
    {
        var us = Words.Culture("en-US"); // ICU puts a narrow no-break space before PM
        Assert.Equal(($"11/28/2026 {When.ToString("t", us)}", 0), Template.Expand("{date} {time}", When, "en-US", null));
        Assert.Equal(("28.11.2026", 0), Template.Expand("{date}", When, "de", null));
        Assert.Equal(("Hi , bye", 5), Template.Expand("Hi {cursor}, bye", When, "en", null));
        Assert.Equal(("see x!", 0), Template.Expand("see {Clipboard}!", When, "en", "x"));
        Assert.Equal(("{date} {nope}", 0), Template.Expand("{{date} {nope}", When, "en", null));
    }

    static readonly Layout L = Json.BuiltinLayout("qwerty");
    static Key Text(string t) => L.Layers[0].Rows.SelectMany(r => r.Keys).First(k => k.Tap is TextAction a && a.Text == t);

    [Fact]
    public void ShortcutWithACursor()
    {
        var s = new Settings { Shortcuts = { ["sig"] = "Best, {cursor}\n— R" } };
        var kb = new KeyboardState([L], s, lang => Dictionary.Parse("hello\t1\n", lang), _ => null) { Clock = () => When };
        foreach (var c in "sig") kb.Handle(new(GestureKind.Tap, 1, Text(c.ToString()), 0) { Final = true });
        Assert.Equal("Best, \n— R", kb.CurrentSuggestions[0]);
        var fx = kb.PickSuggestion(0);
        Assert.Contains(new Commit("Best, \n— R "), fx);
        Assert.Contains(new MoveCursor(-5), fx); // before "\n— R "
    }

    [Fact]
    public void MacroTextExpands()
    {
        var kb = new KeyboardState([L], new Settings(), _ => null, _ => null) { Clock = () => When };
        var fx = kb.Do(ActionSyntax.Parse("@macro:{date}|@enter"));
        Assert.Contains(new Commit(When.ToString("d", Words.Culture("en"))), fx);
        Assert.Contains(fx, e => e is Enter);
    }
}

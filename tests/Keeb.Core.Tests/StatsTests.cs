using Keeb.Core;

public class StatsTests
{
    static readonly Layout L = Json.BuiltinLayout("qwerty");
    static Key K(string t) => L.Layers[0].Rows.SelectMany(r => r.Keys).First(k => t == " " ? k.Tap is SpaceAction : k.Tap is TextAction a && a.Text == t);

    static void Type(KeyboardState kb, string text, ref long ms)
    {
        foreach (var c in text)
        {
            var key = K(c.ToString());
            kb.Handle(new(GestureKind.Press, 1, key, ms));
            kb.Handle(new(GestureKind.Tap, 1, key, ms + 50) { Final = true });
            ms += 200;
        }
    }

    static KeyboardState New() => new([L], new Settings(), lang => Dictionary.Parse("the\t1000\nhello\t500\n", lang), _ => null);

    [Fact]
    public void CountsWordsTimeCorrectionsAndPicks()
    {
        var kb = New();
        long ms = 0;
        Type(kb, "teh ", ref ms);
        ms += 60_000; // a long pause isn't typing time
        Type(kb, "hel", ref ms);
        kb.PickSuggestion(kb.CurrentSuggestions.ToList().IndexOf("hello"));
        var s = kb.Stats;
        Assert.Equal(2, s.Words);
        Assert.Equal(1, s.Corrections);
        Assert.Equal(1, s.Picked);
        Assert.Equal(2, s.Saved); // "lo"
        Assert.Equal(5 * 200, s.TypingMs); // 4 + 3 presses: 5 gaps under 5 s, the pause not counted
        Assert.Equal("the hello ".Length, s.Characters);
        Assert.True(s.Wpm > 0);
        Assert.Equal(2, Json.LoadStats(Json.Save(s)).Words);
    }

    [Fact]
    public void NothingIsCountedInPasswordFields()
    {
        var kb = New();
        kb.StartInput(inputIsSensitive: true);
        long ms = 0;
        Type(kb, "hello ", ref ms);
        Assert.Equal(0, kb.Stats.Words + kb.Stats.Characters + kb.Stats.TypingMs);
    }
}

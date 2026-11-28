using Keeb.Core;

public class NumberRowTests
{
    [Fact]
    public void AddsDigitsAboveLetterLayersOnly()
    {
        var qwerty = Json.BuiltinLayout("qwerty");
        var with = NumberRow.Add(qwerty);
        Assert.NotSame(qwerty, with);
        var top = with.Layers[0].Rows[0];
        Assert.Equal("1234567890", string.Concat(top.Keys.Select(k => ((TextAction)k.Tap).Text)));
        Assert.Equal(NumberRow.Height, top.Height);
        Assert.Equal(qwerty.Layers[0].Rows.Count + 1, with.Layers[0].Rows.Count);
        Assert.True(NumberRow.Adds(qwerty));
        // Symbol layers already have digits; the original is untouched.
        foreach (var layer in with.Layers.Where(l => l.Rows.SelectMany(r => r.Keys).Any(k => k.Tap is TextAction { Text: "5" }) && l != with.Layers[0]))
            Assert.Equal(qwerty.Find(layer.Id)!.Rows.Count, layer.Rows.Count);
        Assert.DoesNotContain(qwerty.Layers[0].Rows[0].Keys, k => k.Tap is TextAction { Text: "1" });
    }

    [Theory]
    [InlineData("thumbkey-en")]
    [InlineData("t9")]
    [InlineData("numpad")]
    [InlineData("ja-hiragana-flick")]
    public void LeavesLayoutsWithoutALetterRowAlone(string name)
    {
        var layout = Json.BuiltinLayout(name);
        Assert.Same(layout, NumberRow.Add(layout));
    }

    [Fact]
    public void TheDigitsType()
    {
        var kb = new KeyboardState([NumberRow.Add(Json.BuiltinLayout("qwerty"))], new Settings());
        var geo = new Geometry(kb.Layout, "base", 1000, 500);
        var seven = geo.Keys.First(k => k.Key.Tap is TextAction { Text: "7" });
        Assert.Equal(0, seven.Row);
        var fx = kb.Handle(new Gesture(GestureKind.Tap, 0, seven.Key, 0) { Final = true });
        Assert.Contains(new Commit("7"), fx);
    }
}

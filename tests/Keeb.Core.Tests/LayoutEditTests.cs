using Keeb.Core;

public class LayoutEditTests
{
    static Layout Two() => Json.LoadLayout("""
        {"name":"t","layers":[
          {"id":"base","rows":["abc","de",{"keys":[{"tap":{"type":"layer","mode":"MO","target":"fn"}},
             {"tap":{"type":"macro","actions":[{"type":"layer","mode":"TO","target":"fn"}]}}]}]},
          {"id":"fn","rows":["12"]}],
         "combos":[{"keys":["a","b"],"action":{"type":"layer","mode":"TG","target":"fn"}}]}
        """);

    static string Row(Layer l, int r) => string.Concat(l.Rows[r].Keys.Select(k => (k.Tap as TextAction)?.Text ?? "_"));

    [Fact]
    public void MoveWithinAndAcrossRows()
    {
        var l = Two(); var b = l.Layers[0];
        Key K(string s) => b.Rows.SelectMany(r => r.Keys).First(k => k.Tap is TextAction t && t.Text == s);
        Assert.True(LayoutEdit.Move(b, K("a"), K("c"), after: true));
        Assert.Equal("bca", Row(b, 0));
        Assert.True(LayoutEdit.Move(b, K("d"), K("b"), after: false));
        Assert.Equal("dbca", Row(b, 0));
        Assert.Equal("e", Row(b, 1));
        Assert.False(LayoutEdit.Move(b, K("e"), K("e"), true));
        Assert.True(LayoutEdit.MoveToRow(b, K("d"), 1));
        Assert.Equal("ed", Row(b, 1));
    }

    [Fact]
    public void InsertDuplicateDelete()
    {
        var l = Two(); var b = l.Layers[0];
        var a = b.Rows[0].Keys[0];
        LayoutEdit.InsertKey(b, a, after: false);
        Assert.Equal("?abc", Row(b, 0));
        var copy = LayoutEdit.Duplicate(b, a);
        Assert.NotSame(a, copy);
        Assert.Equal("?aabc", Row(b, 0));
        LayoutEdit.DeleteKey(b, copy);
        Assert.Equal("?abc", Row(b, 0));
        LayoutEdit.InsertRow(b, 0);
        Assert.Equal(4, b.Rows.Count);
    }

    [Fact]
    public void RenameLayerUpdatesEveryReference()
    {
        var l = Two();
        LayoutEdit.RenameLayer(l, "fn", "func");
        Assert.Empty(l.Validate());
        Assert.All(l.AllActions().OfType<LayerAction>(), a => Assert.Equal("func", a.Target));
        Assert.Equal(3, l.AllActions().OfType<LayerAction>().Count()); // tap, inside the macro, combo
        Assert.Throws<ArgumentException>(() => LayoutEdit.RenameLayer(l, "func", "base"));
    }

    [Fact]
    public void DeleteLayerLeavesAValidLayout()
    {
        var l = Two();
        LayoutEdit.DeleteLayer(l, "fn");
        Assert.Single(l.Layers);
        Assert.Empty(l.Validate());
        Assert.Throws<ArgumentException>(() => LayoutEdit.DeleteLayer(l, "base"));
        LayoutEdit.AddLayer(l, "nav");
        Assert.Empty(l.Validate());
        Assert.Throws<ArgumentException>(() => LayoutEdit.AddLayer(l, "nav"));
    }

    [Fact]
    public void PaletteCoversEveryUtilityAndLayer()
    {
        var l = Two();
        var all = Keycodes.For(l).SelectMany(g => g.Actions).ToList();
        foreach (var u in Enum.GetValues<Util>()) Assert.Contains(new UtilAction(u), all);
        Assert.Contains(new LayerAction(LayerMode.OSL, "fn"), all);
        // Every palette entry has a label or an icon somewhere to show.
        var kb = new KeyboardState([l], new Settings(), _ => null, _ => null);
        Assert.All(all, a => Assert.True(kb.LabelFor(a).Length > 0 || a is SpaceAction or NoneAction, a.ToString()));
    }
}

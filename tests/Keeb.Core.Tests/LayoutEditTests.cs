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
    public void LandscapeLayers()
    {
        var l = Two();
        var land = LayoutEdit.AddLandscape(l, "base");
        land.Rows[0] = new Row { Keys = [Key.Plain("x"), Key.Plain("y")] };
        Assert.Equal("abc", Row(new Geometry(l, "base", 300, 100).Layer, 0));                    // portrait unchanged
        Assert.Equal("xy", Row(new Geometry(l, "base", 300, 100, landscape: true).Layer, 0));   // own landscape rows
        Assert.Equal("12", Row(new Geometry(l, "fn", 300, 100, landscape: true).Layer, 0));     // none: portrait rows

        // It saves, loads, and inherits through base like layers do (a null row keeps the base's).
        var child = Json.LoadLayout("""{"name":"c","base":"t","landscape":[{"id":"base","rows":[null,"zz"]}]}""", _ => l);
        Assert.Equal("xy", Row(child.Find("base", true)!, 0));
        Assert.Equal("zz", Row(child.Find("base", true)!, 1));

        LayoutEdit.AddLandscape(l, "fn");
        LayoutEdit.RenameLayer(l, "fn", "num");
        Assert.NotNull(l.Landscape!.Find(x => x.Id == "num"));
        LayoutEdit.DeleteLayer(l, "num");
        Assert.Null(l.Landscape!.Find(x => x.Id == "num"));
        Assert.Empty(l.Validate());
        l.Landscape.Add(new Layer { Id = "ghost" });
        Assert.Contains("landscape layer 'ghost' has no portrait layer", l.Validate());
        LayoutEdit.RemoveLandscape(l, "ghost");
        LayoutEdit.RemoveLandscape(l, "base");
        Assert.Null(l.Landscape);
        Assert.DoesNotContain("landscape", Json.Save(l)); // layouts without one save as before
    }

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

public class ResizeTests
{
    [Theory]
    [InlineData(1, 0.6f, 1.5f)]   // snaps to quarters
    [InlineData(1, 0.1f, 1f)]     // a small wobble keeps the width
    [InlineData(1.5f, -5, 0.25f)] // never narrower than a quarter
    [InlineData(19, 5, 20f)]      // or wider than 20
    public void ResizeWidthSnapsAndClamps(float start, float drag, float expected) =>
        Assert.Equal(expected, LayoutEdit.ResizeWidth(start, drag));
}

using Keeb.Core;

public class KleAndOverrideTests
{
    const string Raw = """
        ["~\n`","!\n1","@\n2",{w:2},"Backspace"],
        [{w:1.5},"Tab","Q","W",{x:0.5},"E"],
        [{w:6.25},""]
        """;

    [Fact]
    public void ImportsKleRawData()
    {
        var l = Kle.Import(Raw, "mine");
        Assert.Equal("mine", l.Name);
        var rows = l.Layers[0].Rows;
        Assert.Equal(3, rows.Count);
        Assert.Equal(new TextAction("`"), rows[0].Keys[0].Tap);
        Assert.Equal("!", l.Shifted["1"]);
        Assert.Equal(new BackspaceAction(), rows[0].Keys[3].Tap);
        Assert.Equal(2, rows[0].Keys[3].Width);
        Assert.Equal(new KeyCodeAction(KeyCode.Tab), rows[1].Keys[0].Tap);
        Assert.Equal(1.5f, rows[1].Keys[0].Width);
        Assert.Equal(new TextAction("q"), rows[1].Keys[1].Tap);
        Assert.True(rows[1].Keys[3].IsSpacer); // the x gap
        Assert.Equal(new SpaceAction(), rows[2].Keys[0].Tap);
        Assert.Empty(l.Validate());
        Assert.Equal(Json.Save(l), Json.Save(Json.LoadLayout(Json.Save(l)))); // and it saves
    }

    [Fact]
    public void ImportsDownloadedKleJson()
    {
        var l = Kle.Import("""[{"name":"x"},["A","B"],[{"w":2},"Shift"]]""");
        Assert.Equal(2, l.Layers[0].Rows.Count);
        Assert.Equal(new ShiftAction(), l.Layers[0].Rows[1].Keys[0].Tap);
        Assert.Single(Kle.Import("""["A","B"]""").Layers[0].Rows);
        Assert.Throws<FormatException>(() => Kle.Import("[]"));
    }

    [Fact]
    public void OverrideKeepsOnlyWhatChanged()
    {
        var qwerty = Json.BuiltinLayout("qwerty");
        var mine = Json.BuiltinLayout("qwerty");
        mine.Name = "my-qwerty";
        mine.Layers[0].Rows[0] = new Row { Keys = KeyListConverterProxy("qwertzuiop") };
        mine.Accents["z"] = "ž";
        mine.Shifted[","] = ";";
        var over = LayoutEdit.AsOverride(mine, qwerty, "qwerty")!;
        Assert.Equal("qwerty", over.Base);
        var layer = Assert.Single(over.Layers);
        Assert.Equal("base", layer.Id);
        Assert.NotNull(layer.Rows[0]);
        Assert.Single(layer.Rows); // trailing unchanged rows are left out
        Assert.Equal(["z"], over.Accents.Keys);
        Assert.Equal(Json.Save(mine), Json.Save(Json.LoadLayout(Json.Save(over))));

        var dropped = Json.BuiltinLayout("qwerty");
        dropped.Layers.RemoveAt(dropped.Layers.Count - 1);
        Assert.Null(LayoutEdit.AsOverride(dropped, qwerty, "qwerty"));
    }

    static List<Key> KeyListConverterProxy(string s) => [.. Words.Graphemes(s).Select(Key.Plain)];
}

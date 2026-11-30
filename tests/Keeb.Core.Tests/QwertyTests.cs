using Keeb.Core;

/// <summary>qwerty follows Gboard's arrangement; qwerty-numbers adds its number row.</summary>
public class QwertyTests
{
    static readonly Layout Q = Json.BuiltinLayout("qwerty");
    static Key Key(Layout l, string layer, string text) => l.Find(layer)!.Rows.SelectMany(r => r.Keys).First(k => k.Tap is TextAction t && t.Text == text);
    static string Texts(IEnumerable<KeyAction> a) => string.Concat(a.OfType<TextAction>().Select(t => t.Text));

    [Fact]
    public void LettersHoldDigitsAndSymbolsThenAccents()
    {
        Assert.Equal("1", Texts(Q.LongPressFor(Key(Q, "base", "q"))));
        Assert.StartsWith("3è", Texts(Q.LongPressFor(Key(Q, "base", "e"))));
        Assert.StartsWith("@à", Texts(Q.LongPressFor(Key(Q, "base", "a"))));
        Assert.Equal("?", Texts(Q.LongPressFor(Key(Q, "base", "m"))));
        Assert.All(Q.Layers[0].Rows.Take(3).SelectMany(r => r.Keys).Where(k => k.Tap is TextAction), k => Assert.True(k.Swipeable)); // swipe still works
    }

    [Fact]
    public void ALanguageOnTopKeepsItsAccents()
    {
        var pl = Json.BuiltinLayout("pl"); // inherits qwerty's letter rows, brings its own accents
        Assert.Equal('3', Texts(pl.LongPressFor(Key(pl, "base", "e")))[0]);
        Assert.Contains("ę", Texts(pl.LongPressFor(Key(pl, "base", "e"))));
    }

    [Theory]
    [InlineData("qwerty")]
    [InlineData("qwertz")]
    [InlineData("ru")]
    [InlineData("zh-pinyin")]
    public void BottomRowIsGboards(string name)
    {
        var bottom = Json.BuiltinLayout(name).Layers[0].Rows[^1].Keys.Select(k => k.Tap).ToList();
        Assert.IsType<LayerAction>(bottom[0]); // ?123
        Assert.IsType<TextAction>(bottom[1]); // comma (the language's own)
        Assert.IsType<NextLayoutAction>(bottom[2]);
        Assert.IsType<SpaceAction>(bottom[3]);
        Assert.IsType<EnterAction>(bottom[^1]);
    }

    [Fact]
    public void SymbolPages()
    {
        Assert.Equal("1234567890", Texts(Q.Find("symbols")!.Rows[0].Keys.Select(k => k.Tap)));
        Assert.Equal("@#$_&-+()/", Texts(Q.Find("symbols")!.Rows[1].Keys.Select(k => k.Tap)));
        Assert.Equal("£¢€¥^°={}\\", Texts(Q.Find("symbols2")!.Rows[1].Keys.Select(k => k.Tap)));
    }

    [Fact]
    public void NumberRowVariant()
    {
        var n = Json.BuiltinLayout("qwerty-numbers");
        var rows = n.Layers[0].Rows;
        Assert.Equal(5, rows.Count);
        Assert.Equal("1234567890", Texts(rows[0].Keys.Select(k => k.Tap)));
        Assert.Equal(NumberRow.Height, rows[0].Height);
        Assert.Empty(n.LongPressFor(Key(n, "base", "q"))); // the digits are on the row now
        Assert.Equal("@", Texts(n.LongPressFor(Key(n, "base", "a"))[..1]));
        Assert.Same(n, NumberRow.Add(n)); // the setting doesn't add a second one
        Assert.Equal(Q.Find("symbols")!.Rows.Count, n.Find("symbols")!.Rows.Count); // the rest is qwerty's
    }
}

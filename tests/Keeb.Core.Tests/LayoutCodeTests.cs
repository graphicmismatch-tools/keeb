using Keeb.Core;

public class LayoutCodeTests
{
    [Theory]
    [InlineData("qwerty")]
    [InlineData("thumbkey-en")]
    [InlineData("ja-hiragana-flick")]
    public void RoundTripsInAnyOrder(string name)
    {
        var layout = Json.BuiltinLayout(name);
        var parts = LayoutCode.Encode(layout);
        Assert.All(parts, p => Assert.True(p.Length <= LayoutCode.PartChars + 30));
        var shuffled = parts.AsEnumerable().Reverse().Append(parts[0]).Append("https://example.com"); // a repeat and a stranger
        Assert.Equal(Json.Save(layout), Json.Save(LayoutCode.Decode(shuffled)));
    }

    [Fact]
    public void SaysWhatIsMissingOrMixed()
    {
        var a = LayoutCode.Encode(Json.BuiltinLayout("thumbkey-en"), 300);
        Assert.True(a.Count >= 3);
        var e = Assert.Throws<FormatException>(() => LayoutCode.Decode(a.Skip(1)));
        Assert.Contains($"missing code 1 of {a.Count}", e.Message);
        var b = LayoutCode.Encode(Json.BuiltinLayout("qwerty"), 300);
        Assert.Throws<FormatException>(() => LayoutCode.Decode([a[0], b[1]]));
        Assert.Throws<FormatException>(() => LayoutCode.Decode(["hello"]));
    }

    [Fact]
    public void BuiltInsNeedFewCodes()
    {
        foreach (var name in Json.BuiltinLayoutNames)
            Assert.True(LayoutCode.Encode(Json.BuiltinLayout(name)).Count <= 12, name);
    }
}

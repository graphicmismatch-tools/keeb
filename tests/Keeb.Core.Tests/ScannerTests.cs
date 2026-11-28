using Keeb.Core;

public class ScannerTests
{
    static readonly Geometry Geo = new(Json.BuiltinLayout("qwerty"), "base", 1000, 400);

    [Fact]
    public void RowThenKey()
    {
        var s = new Scanner(Geo);
        Assert.Null(s.Row);
        Assert.Equal(0, s.Highlight!.Value.Y);
        s.Step(); // second row
        Assert.Null(s.Press());
        Assert.Equal(1, s.Row);
        s.Step(); s.Step(); // a, s, d
        Assert.Equal(new TextAction("d"), s.Press()!.Tap);
        Assert.Null(s.Row); // back to rows, from the top
        Assert.Equal(0, s.Highlight!.Value.Y);
    }

    [Fact]
    public void AnUntouchedRowGoesBackToRows()
    {
        var s = new Scanner(Geo);
        s.Press(); // the q row: 10 keys
        for (int i = 0; i < 10 * Scanner.Loops; i++) s.Step();
        Assert.Null(s.Row);
    }

    [Fact]
    public void ANewLayerStartsOver()
    {
        var s = new Scanner(Geo);
        s.Step(); s.Press();
        s.Geometry = new Geometry(Geo.Layout, "symbols", 1000, 400);
        Assert.Null(s.Row);
        Assert.Equal(0, s.Highlight!.Value.Y);
    }
}

using Keeb.Core;
using Keeb.Render;

public class IconTests
{
    public static TheoryData<string> Names => [.. Icons.Paths.Keys];

    [Theory, MemberData(nameof(Names))]
    public void ParsesInsideItsBox(string name)
    {
        // Every end and control point (a curve stays inside its control hull) must lie in the 960 box.
        var pts = Icons.Path(name)!.Points.ToList();
        float l = pts.Min(p => p.X), r = pts.Max(p => p.X), t = pts.Min(p => p.Y), b = pts.Max(p => p.Y);
        Assert.True(r - l > 100 && b - t > 100, $"{name}: {l},{t}..{r},{b}");
        Assert.True(l >= -1 && r <= 961 && t >= -961 && b <= 1, $"{name}: {l},{t}..{r},{b}");
    }

    [Fact]
    public void SpecialKeysHaveIcons()
    {
        foreach (KeyAction a in new KeyAction[] { new ShiftAction(), new BackspaceAction(), new EnterAction(), new NextLayoutAction(), new LayerAction(LayerMode.TO, "emoji") })
            Assert.NotNull(Icons.Path(Icons.For(a)!));
        Assert.Equal("keyboard_capslock_fill", Icons.For(new ShiftAction(), shift: true, caps: true));
        Assert.Null(Icons.For(new TextAction("a")));
    }

    [Fact]
    public void EveryUtilityHasAnIconOrLabel()
    {
        foreach (var u in Enum.GetValues<Util>())
        {
            var name = Icons.For(new UtilAction(u), recording: true, capsWord: true);
            if (name is not null) Assert.NotNull(Icons.Path(name));
            else Assert.False(string.IsNullOrEmpty(KeyboardState.UtilLabel(u)));
        }
    }
}

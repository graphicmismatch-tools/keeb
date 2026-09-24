using Keeb.Core;

namespace Keeb.Core.Tests;

public class ActionSyntaxTests
{
    [Theory]
    [InlineData("a")] [InlineData("ß")] [InlineData("@@home")] [InlineData("@shift")] [InlineData("@mo:symbols")]
    [InlineData("@osl:nav")] [InlineData("@key:Left")] [InlineData("@mod:Ctrl")] [InlineData("@toggle:Swipe")]
    [InlineData("@macro:h|i|@enter")] [InlineData("@kana")] [InlineData("@none")]
    public void RoundTrips(string s) => Assert.Equal(s, ActionSyntax.Format(ActionSyntax.Parse(s)));

    [Fact]
    public void ParsesToTheRightActions()
    {
        Assert.Equal(new TextAction("@home"), ActionSyntax.Parse("@@home"));
        Assert.Equal(new LayerAction(LayerMode.TG, "sym"), ActionSyntax.Parse("@TG:sym"));
        Assert.IsType<NoneAction>(ActionSyntax.Parse(""));
        Assert.Throws<FormatException>(() => ActionSyntax.Parse("@nope"));
        Assert.Throws<FormatException>(() => ActionSyntax.Parse("@mo:"));
    }

    [Fact]
    public void Behaviors()
    {
        var mt = Assert.IsType<ModTap>(ActionSyntax.ParseBehavior("@modtap:@mo:nav:250"));
        Assert.Equal(new LayerAction(LayerMode.MO, "nav"), mt.Hold);
        Assert.Equal(250, mt.TermMs);
        Assert.Equal(new LayerAction(LayerMode.MO, "nav"), Assert.IsType<ModTap>(ActionSyntax.ParseBehavior("@modtap:@mo:nav")).Hold);
        var td = Assert.IsType<TapDance>(ActionSyntax.ParseBehavior("@dance:a|b|@enter"));
        Assert.Equal(3, td.Actions.Count);
        Assert.Equal("@dance:a|b|@enter", ActionSyntax.FormatBehavior(td));
        Assert.Null(ActionSyntax.ParseBehavior(" "));
    }

    [Fact]
    public void FlickZones()
    {
        var z = ActionSyntax.ParseZones("n=45-135 E=-45-45")!;
        Assert.Equal(new FlickZone(315, 45), z[FlickDir.E]);
        Assert.Equal("N=45-135 E=315-45", ActionSyntax.FormatZones(z));
        Assert.Null(ActionSyntax.ParseZones("  "));
        Assert.Throws<FormatException>(() => ActionSyntax.ParseZones("N=45"));
        Assert.Throws<FormatException>(() => ActionSyntax.ParseZones("Return=0-90"));
    }
}

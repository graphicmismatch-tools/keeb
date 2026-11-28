using Keeb.Core;

public class AppProfileTests
{
    static Settings WithProfile() => new()
    {
        AppProfiles = { ["com.termux"] = new AppProfile { Layout = "colemak-dh", Features = { [Feature.Autocorrect] = false, [Feature.AutoCaps] = false } } },
    };

    [Fact]
    public void ProfileOverridesTheSwitchesButNotPrivacy()
    {
        var s = WithProfile();
        s.Learning = false;
        s.AppProfiles["com.termux"].Features[Feature.Learning] = true;
        Assert.False(s.Effective(false, "com.termux").Autocorrect);
        Assert.True(s.Effective(false, "com.other").Autocorrect);
        Assert.True(s.Effective(false, "com.termux").Learning);
        Assert.False(s.Effective(true, "com.termux").Learning); // a password field is private whatever the profile says
    }

    [Fact]
    public void SurvivesJson()
    {
        var back = Json.LoadSettings(Json.Save(WithProfile())).AppProfiles["com.termux"];
        Assert.Equal("colemak-dh", back.Layout);
        Assert.False(back.Features[Feature.AutoCaps]);
    }

    [Fact]
    public void SwitchesLayoutInTheAppAndBackAfter()
    {
        var kb = new KeyboardState([Json.BuiltinLayout("qwerty"), Json.BuiltinLayout("colemak-dh")], WithProfile(), _ => null, _ => null);
        Assert.Contains(new ShowLayout(1, "base"), kb.StartInput(false, FieldKind.Text, "com.termux"));
        Assert.Equal("colemak-dh", kb.Layout.Name);
        Assert.False(kb.Effective.AutoCaps);
        kb.StartInput(false, FieldKind.Text, "com.termux"); // still there
        Assert.Equal("colemak-dh", kb.Layout.Name);
        kb.StartInput(false, FieldKind.Text, "com.chat");
        Assert.Equal("qwerty", kb.Layout.Name);
        Assert.True(kb.Effective.AutoCaps);
    }
}

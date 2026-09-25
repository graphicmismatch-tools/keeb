using Keeb.Core;
using Theme = Keeb.Core.Theme;

namespace Keeb.App;

/// <summary>Pushes the chosen keeb theme into the app's DynamicResources (see Styles.xaml), so settings match the keyboard.</summary>
public static class Look
{
    public static Theme Current { get; private set; } = Themes.Dark;

    public static bool SystemDark => Application.Current?.RequestedTheme == AppTheme.Dark;

    public static void Apply(Settings s)
    {
        var t = Current = Themes.From(s, SystemDark);
        var r = Application.Current!.Resources;
        r["PageBg"] = C(t.Background);
        r["CardBg"] = C(t.Key);
        r["Divider"] = C(t.ModKey);
        r["TextColor"] = C(t.Text);
        r["MutedText"] = C(t.HintText);
        r["Accent"] = C(t.Accent);
        r["AccentText"] = C(t.Accent);
        r["OnAccent"] = C(t.OnAccent);
#if ANDROID
        if (Platform.CurrentActivity?.Window is { } w)
        {
            bool lightBg = Themes.Contrast(t.Background, "#FF000000") > Themes.Contrast(t.Background, "#FFFFFFFF");
#pragma warning disable CA1422 // ignored on Android 15+ edge-to-edge, where the page color shows through instead
            w.SetStatusBarColor(Android.Graphics.Color.ParseColor(t.Background));
            w.SetNavigationBarColor(Android.Graphics.Color.ParseColor(t.Background));
#pragma warning restore CA1422
            var bg = Android.Graphics.Color.ParseColor(t.Background);
            w.DecorView?.SetBackgroundColor(bg);
            // Android 15+ is edge-to-edge: MAUI's AppBarLayout paints the status-bar strip with ?colorPrimary. Recolor it.
            Paint(w.DecorView, bg);
            if (AndroidX.Core.View.WindowCompat.GetInsetsController(w, w.DecorView!) is { } bars)
                (bars.AppearanceLightStatusBars, bars.AppearanceLightNavigationBars) = (lightBg, lightBg);
        }
#endif
    }

#if ANDROID
    static void Paint(Android.Views.View? v, Android.Graphics.Color bg)
    {
        if (v is Google.Android.Material.AppBar.AppBarLayout bar) bar.SetBackgroundColor(bg);
        if (v is Android.Views.ViewGroup g)
            for (int i = 0; i < g.ChildCount; i++) Paint(g.GetChildAt(i), bg);
    }
#endif

    public static Color C(string hex) => Color.FromArgb(hex);
}

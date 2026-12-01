using Keeb.Render;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using MPath = Microsoft.Maui.Controls.Shapes.Path;

namespace Keeb.App;

/// <summary>The few building blocks every page uses, so they all look alike. Colors come from Styles.xaml.</summary>
public static class UI
{
    /// <summary>A Material Symbols icon from Keeb.Render.Icons as a vector shape, filled with the text color.</summary>
    public static MPath Icon(string name, double size = 24, string colorKey = "TextColor")
    {
        var path = new MPath { Data = ToGeometry(Icons.Path(name)!), Aspect = Stretch.Uniform, WidthRequest = size, HeightRequest = size };
        path.SetDynamicResource(Shape.FillProperty, colorKey);
        return path;
    }

    static PathGeometry ToGeometry(PathF p)
    {
        var g = new PathGeometry();
        PathFigure? fig = null;
        int pt = 0;
        foreach (var op in p.SegmentTypes)
        {
            switch (op)
            {
                case PathOperation.Move:
                    fig = new PathFigure { StartPoint = P(p[pt++]) };
                    g.Figures.Add(fig);
                    break;
                case PathOperation.Line: fig!.Segments.Add(new LineSegment(P(p[pt++]))); break;
                case PathOperation.Quad: fig!.Segments.Add(new QuadraticBezierSegment(P(p[pt]), P(p[pt + 1]))); pt += 2; break;
                case PathOperation.Cubic: fig!.Segments.Add(new BezierSegment(P(p[pt]), P(p[pt + 1]), P(p[pt + 2]))); pt += 3; break;
                case PathOperation.Close: fig!.IsClosed = true; break;
            }
        }
        return g;
        static Point P(PointF f) => new(f.X, f.Y);
    }

    public static Border Card(params View[] children)
    {
        var stack = new VerticalStackLayout { Spacing = 4 };
        foreach (var c in children) stack.Add(c);
        return new Border { StyleClass = ["card"], Content = stack };
    }

    public static Label Header(string text) => new() { Text = text.ToUpperInvariant(), StyleClass = ["header"] };
    public static Label Muted(string text) => new() { Text = text, StyleClass = ["muted"] };
    /// <summary>A muted line led by an icon, where the icon says what the line is about (the globe key, a check).</summary>
    public static Grid IconLine(string icon, string text, string colorKey = "MutedText")
    {
        var g = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star)], ColumnSpacing = 8 };
        var i = Icon(icon, 18, colorKey);
        i.VerticalOptions = LayoutOptions.Start;
        i.Margin = new(0, 1, 0, 0);
        g.Add(i, 0);
        g.Add(Muted(text), 1);
        return g;
    }

    public static BoxView Divider() => new() { StyleClass = ["divider"], Margin = new(0, 4) };

    /// <summary>Title with an optional explanation under it, and a control on the right.</summary>
    public static Grid Row(string title, string? subtitle, View control, string? icon = null)
    {
        var g = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 14, MinimumHeightRequest = 56, Padding = new(0, 6) };
        if (icon is not null) g.Add(Icon(icon), 0);
        var text = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { new Label { Text = title } } };
        if (subtitle is not null) text.Add(Muted(subtitle));
        g.Add(text, 1);
        control.VerticalOptions = LayoutOptions.Center;
        g.Add(control, 2);
        return g;
    }

    public static Grid Toggle(string title, string? subtitle, bool on, Action<bool> changed, string? icon = null)
    {
        var sw = new Switch { IsToggled = on };
        sw.Toggled += (_, e) => changed(e.Value);
        var row = Row(title, subtitle, sw, icon);
        Tap(row, () => sw.IsToggled = !sw.IsToggled); // the whole row is the target, not just the switch
        SemanticProperties.SetDescription(sw, title);
        return row;
    }

    /// <summary>A tappable row that opens something: icon, title, subtitle, chevron.</summary>
    public static Grid Nav(string icon, string title, string? subtitle, Func<Task> open)
    {
        var row = Row(title, subtitle, Icon("chevron_right", 24, "MutedText"), icon);
        Tap(row, open);
        return row;
    }

    public static Button Primary(string text, Func<Task> click) { var b = new Button { Text = text }; b.Clicked += async (_, _) => await click(); return b; }
    public static Button Flat(string text, Func<Task> click) { var b = new Button { Text = text, StyleClass = ["flat"] }; b.Clicked += async (_, _) => await click(); return b; }
    public static Button Flat(string text, Action click) => Flat(text, () => { click(); return Task.CompletedTask; });

    /// <summary>A 48dp touch target around an icon, with a spoken description.</summary>
    public static View IconButton(string icon, string description, Func<Task> click)
    {
        var box = new Border { StrokeThickness = 0, BackgroundColor = Colors.Transparent, WidthRequest = 48, HeightRequest = 48, Content = Icon(icon), StrokeShape = new RoundRectangle { CornerRadius = 24 } };
        SemanticProperties.SetDescription(box, description);
        Tap(box, click);
        return box;
    }

    public static void Tap(View v, Func<Task> action)
    {
        var t = new TapGestureRecognizer();
        t.Tapped += async (_, _) => await action();
        v.GestureRecognizers.Add(t);
    }

    public static void Tap(View v, Action action) => Tap(v, () => { action(); return Task.CompletedTask; });

    /// <summary>
    /// A themed bottom sheet of choices (the native action sheet ignores the app theme and greys its items).
    /// Returns the chosen label, or null when dismissed.
    /// </summary>
    public static async Task<string?> Choose(INavigation nav, string title, params (string Icon, string Label)[] options)
    {
        var done = new TaskCompletionSource<string?>();
        var list = new VerticalStackLayout { Spacing = 0 };
        list.Add(new Label { Text = title, FontAttributes = FontAttributes.Bold, FontSize = 18, Margin = new(0, 8, 0, 8) });
        var sheet = new ContentPage { BackgroundColor = Color.FromRgba(0, 0, 0, 0.5) };
        async Task Close(string? choice) { if (done.TrySetResult(choice)) await nav.PopModalAsync(false); }
        foreach (var (icon, label) in options)
        {
            var row = Row(label, null, new ContentView(), icon);
            Tap(row, () => Close(label));
            list.Add(row);
        }
        var card = new Border { StyleClass = ["card"], Padding = new(20, 12, 20, 24), Content = list, VerticalOptions = LayoutOptions.End, Margin = new(8) };
        var backdrop = new Grid { Children = { card } };
        Tap(backdrop, () => Close(null));
        Tap(card, () => { }); // taps on the sheet itself don't dismiss
        sheet.Content = backdrop;
        sheet.Disappearing += (_, _) => done.TrySetResult(null); // back button
        await nav.PushModalAsync(sheet, false);
        return await done.Task;
    }

    /// <summary>
    /// Long-pressing the view explains it (Keeb.Core.Help, the same text as the web editor), and TalkBack reads the
    /// explanation as the view's hint. Use it on buttons, labels, pickers and on a field's container (an entry keeps its
    /// own long-press for selecting text; its label and the space around it explain it).
    /// </summary>
    public static T Help<T>(this T view, string id) where T : View
    {
        var topic = Keeb.Core.Help.Get(id);
        SemanticProperties.SetHint(view, topic.Text);
#if ANDROID
        Android.Views.View? attached = null;
        void Attach()
        {
            if (view.Handler?.PlatformView is not Android.Views.View v || v == attached) return;
            attached = v;
            v.LongClickable = true;
            v.LongClick += (_, e) =>
            {
                e.Handled = true;
                v.PerformHapticFeedback(Android.Views.FeedbackConstants.LongPress);
                _ = Explain(topic);
            };
        }
        view.HandlerChanged += (_, _) => Attach();
        Attach();
#endif
        return view;
    }

    /// <summary>Shows a help topic in a themed bottom sheet over whatever page is open.</summary>
    public static Task Explain(string id) => Explain(Keeb.Core.Help.Get(id));

    static bool explaining;
    static async Task Explain(Keeb.Core.Help.Topic topic)
    {
        if (explaining || Application.Current?.Windows.FirstOrDefault()?.Page is not { } root) return;
        explaining = true;
        try
        {
            var nav = (root as NavigationPage)?.CurrentPage?.Navigation ?? root.Navigation;
            var done = new TaskCompletionSource();
            var sheet = new ContentPage { BackgroundColor = Color.FromRgba(0, 0, 0, 0.5) };
            async Task Close() { if (done.TrySetResult()) await nav.PopModalAsync(false); }
            var card = new Border
            {
                StyleClass = ["card"], Padding = new(20, 16, 20, 20), VerticalOptions = LayoutOptions.End, Margin = new(8),
                Content = new VerticalStackLayout
                {
                    Spacing = 8,
                    Children =
                    {
                        new HorizontalStackLayout { Spacing = 10, Children = { Icon("info", 22, "Accent"), new Label { Text = topic.Title, FontAttributes = FontAttributes.Bold, FontSize = 18, VerticalOptions = LayoutOptions.Center } } },
                        new Label { Text = topic.Text, FontSize = 16 },
                        Flat("Got it", Close),
                    },
                },
            };
            var backdrop = new Grid { Children = { card } };
            Tap(backdrop, Close);
            sheet.Content = backdrop;
            sheet.Disappearing += (_, _) => done.TrySetResult();
            await nav.PushModalAsync(sheet, false);
            await done.Task;
        }
        finally { explaining = false; }
    }

    public static Color Hex(string hex) { try { return Color.FromArgb(hex); } catch { return Colors.Transparent; } }
}

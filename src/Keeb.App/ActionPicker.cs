using Keeb.Core;
using Layout = Keeb.Core.Layout;

namespace Keeb.App;

/// <summary>
/// Picks what a key does without typing action syntax: every action keeb has, grouped like the web editor's palette
/// (Keycodes), each with what it does (Help.Explain). Anything else can still be typed at the top.
/// </summary>
public static class ActionPicker
{
    public enum Outcome { Cancelled, Picked, Cleared }

    /// <param name="canClear">Offer "None" for an optional slot (a flick, the circle): Outcome.Cleared.</param>
    public static async Task<(Outcome Outcome, KeyAction? Action)> Pick(INavigation nav, Layout layout, string title, KeyAction? current = null, bool canClear = false)
    {
        var done = new TaskCompletionSource<(Outcome, KeyAction?)>();
        var page = new ContentPage { Title = title };
        var names = new KeyboardState([layout], new Settings(), _ => null, _ => null);
        var groups = Keycodes.For(layout);

        async Task Finish(Outcome o, KeyAction? a) { if (done.TrySetResult((o, a))) await nav.PopAsync(); }

        // Typed: anything the lists don't have (a word, an emoji, a macro).
        var typed = new Entry { Placeholder = "Type one: é, :-), @macro:h|i|@enter", Text = current is null ? "" : ActionSyntax.Format(current), FontFamily = "monospace", HorizontalOptions = LayoutOptions.Fill };
        async Task UseTyped()
        {
            var text = (typed.Text ?? "").Trim();
            if (text.Length == 0) return;
            try { await Finish(Outcome.Picked, ActionSyntax.Parse(text)); }
            catch (Exception e) { await page.DisplayAlertAsync("That isn't an action", e.Message, "OK"); }
        }
        typed.Completed += async (_, _) => await UseTyped();
        var typedRow = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8 };
        typedRow.Add(typed, 0);
        typedRow.Add(UI.Flat("Use", UseTyped).Help("custom-action"), 1);

        var list = new VerticalStackLayout { Spacing = 0 };
        var tabs = new HorizontalStackLayout { Spacing = 6 };
        var tabButtons = new List<Button>();
        void Show(int g)
        {
            for (int i = 0; i < tabButtons.Count; i++) tabButtons[i].StyleClass = i == g ? [] : ["flat"];
            list.Clear();
            foreach (var a in groups[g].Actions)
            {
                var action = a;
                var name = names.Describe(a) is { Length: > 0 } d ? d : ActionSyntax.Format(a);
                if (a is LayerAction l) name = $"{l.Target} ({l.Mode})";
                var text = new VerticalStackLayout
                {
                    VerticalOptions = LayoutOptions.Center,
                    Children =
                    {
                        new Label { Text = name, FontAttributes = FontAttributes.Bold },
                        UI.Muted(Help.Explain(a)),
                        new Label { Text = ActionSyntax.Format(a), FontFamily = "monospace", FontSize = 12, Opacity = 0.7 },
                    },
                };
                var row = new Grid { Padding = new(4, 8), MinimumHeightRequest = 56, Children = { text } };
                SemanticProperties.SetDescription(row, $"{name}. {Help.Explain(a)}");
                UI.Tap(row, () => Finish(Outcome.Picked, action));
                list.Add(row);
                list.Add(UI.Divider());
            }
        }
        for (int g = 0; g < groups.Count; g++)
        {
            int index = g;
            var b = new Button { Text = groups[g].Group, Padding = new(14, 0) };
            b.Clicked += (_, _) => Show(index);
            tabButtons.Add(b);
            tabs.Add(b);
        }
        // Start where the current action is listed.
        int start = current is null ? 0 : Math.Max(0, groups.ToList().FindIndex(x => x.Actions.Any(a => ActionSyntax.Format(a) == ActionSyntax.Format(current))));
        Show(start);

        var top = new VerticalStackLayout { Spacing = 8, Padding = new(16, 12, 16, 4) };
        top.Add(UI.Muted("Tap an action, or type one below. Long-press for help.").Help("pick"));
        top.Add(typedRow);
        if (canClear) top.Add(UI.Flat("None (clear this)", () => Finish(Outcome.Cleared, null)));
        top.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = tabs, HorizontalScrollBarVisibility = ScrollBarVisibility.Never });

        var grid = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)] };
        grid.Add(top, 0, 0);
        var scroll = new ScrollView { Content = new VerticalStackLayout { Padding = new(16, 0, 16, 24), Children = { list } } };
        grid.Add(scroll, 0, 1);
        page.Content = grid;
        page.Disappearing += (_, _) => done.TrySetResult((Outcome.Cancelled, null));
        await nav.PushAsync(page);
        return await done.Task;
    }
}

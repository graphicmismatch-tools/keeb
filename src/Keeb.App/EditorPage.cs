using Keeb.Core;
using Keeb.Render;
using Layout = Keeb.Core.Layout;
using CPoint = Keeb.Core.Point;

namespace Keeb.App;

/// <summary>
/// Visual layout editor (the VIA part): a live preview drawn by the same KeyboardDrawable as the IME.
/// Tap a key to edit it, drag it to move it (within or across rows). Every action is typed in ActionSyntax
/// ("a", "@shift", "@mo:symbols" …). Undo is a stack of JSON snapshots. The JSON page edits everything else.
/// </summary>
public sealed class EditorPage : ContentPage
{
    Layout layout;
    string layerId;
    readonly Stack<string> undo = new();
    readonly KeyboardDrawable drawable = new() { KeyPreview = false };
    readonly GraphicsView preview;
    readonly Picker layers = new() { Title = "Layer" };
    readonly VerticalStackLayout inspector = new() { Spacing = 6 };
    Key? selected;
    // Drag state.
    CPoint? downAt;
    bool dragging;

    public EditorPage(string name)
    {
        layout = MainPage.Store.Layout(name) ?? throw new ArgumentException(name);
        layerId = layout.Layers[0].Id;
        Title = name;
        ToolbarItems.Add(new ToolbarItem("Undo", null, Undo));
        ToolbarItems.Add(new ToolbarItem("JSON", null, async () => await EditJson()));
        ToolbarItems.Add(new ToolbarItem("Save", null, async () => await Save()));

        preview = new GraphicsView { Drawable = drawable, HeightRequest = 280 };
        preview.SizeChanged += (_, _) => Redraw();
        preview.StartInteraction += (_, e) => { downAt = P(e.Touches[0]); dragging = false; };
        preview.DragInteraction += (_, e) =>
        {
            if (downAt is not { } start || drawable.Geometry?.HitTest(start) is not { } box) return;
            var at = P(e.Touches[0]);
            if (!dragging && (at - start).Length < 12) return;
            dragging = true;
            drawable.Dragging = (box.Key, at);
            preview.Invalidate();
        };
        preview.EndInteraction += (_, e) =>
        {
            var at = P(e.Touches[0]);
            if (dragging && drawable.Dragging is { } drag) Drop(drag.Key, at);
            else if (drawable.Geometry?.HitTest(at) is { } box) Select(box.Key);
            (downAt, dragging, drawable.Dragging) = (null, false, null);
            Redraw();
        };
        preview.CancelInteraction += (_, _) => { (downAt, dragging, drawable.Dragging) = (null, false, null); Redraw(); };

        layers.SelectedIndexChanged += (_, _) =>
        {
            if (layers.SelectedItem is string id && id != layerId) { layerId = id; Select(null); }
        };

        Content = new Grid
        {
            RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star)],
            Children =
            {
                Wrap(layers, Btn("+ layer", AddLayer), Btn("− layer", DeleteLayer), Btn("Layout…", EditLayoutProps), Btn("Theme…", EditTheme)),
                Place(preview, 1),
                Place(new ScrollView { Content = new VerticalStackLayout { Padding = 12, Children = { inspector } } }, 2),
            },
        };
        RefreshLayers();
        Select(null);
    }

    static CPoint P(PointF p) => new(p.X, p.Y);
    static View Place(View v, int row) { Grid.SetRow(v, row); return v; }

    // ---- Model helpers ----

    Layer Layer => layout.Find(layerId) ?? layout.Layers[0];

    (Row row, int index)? Locate(Key key)
    {
        foreach (var row in Layer.Rows)
            if (row.Keys.IndexOf(key) is var i and >= 0) return (row, i);
        return null;
    }

    void Change(Action edit)
    {
        undo.Push(Json.Save(layout));
        try { edit(); }
        catch (Exception e)
        {
            Restore(undo.Pop()); // the inspector's closures point at the old objects; rebuild it on the restored ones
            _ = DisplayAlertAsync("Invalid", e.Message, "OK");
        }
        Redraw();
    }

    void Undo() { if (undo.Count > 0) Restore(undo.Pop()); }

    /// <summary>Reload a snapshot, keeping the same key slot selected.</summary>
    void Restore(string json)
    {
        var slot = selected is not null && Locate(selected) is { } loc ? (Layer.Rows.IndexOf(loc.row), loc.index) : ((int, int)?)null;
        layout = Json.LoadLayout(json);
        RefreshLayers();
        Select(slot is var (r, k) && r < Layer.Rows.Count && k < Layer.Rows[r].Keys.Count ? Layer.Rows[r].Keys[k] : null);
    }

    void Redraw()
    {
        if (preview.Width > 0 && layout.Find(layerId) is not null)
            drawable.Geometry = new Geometry(layout, layerId, (float)preview.Width, (float)preview.Height);
        drawable.Selected = selected;
        preview.Invalidate();
    }

    void RefreshLayers()
    {
        if (layout.Find(layerId) is null) layerId = layout.Layers[0].Id;
        layers.ItemsSource = layout.Layers.Select(l => l.Id).ToList();
        layers.SelectedItem = layerId;
    }

    void Drop(Key key, CPoint at)
    {
        if (drawable.Geometry?.HitTest(at) is not { } target || target.Key == key) return;
        Change(() =>
        {
            var (from, i) = Locate(key)!.Value;
            from.Keys.RemoveAt(i);
            var row = Layer.Rows[target.Row];
            int j = row.Keys.IndexOf(target.Key);
            row.Keys.Insert(at.X > target.Rect.Center.X ? j + 1 : j, key);
        });
        Select(key);
    }

    // ---- Inspector ----

    void Select(Key? key)
    {
        selected = key;
        inspector.Clear();
        Redraw();
        if (key is null || Locate(key) is not var (row, _))
        {
            inspector.Add(new Label { Text = "Tap a key to edit it. Drag a key to move it.\n\nActions: plain text types itself; " + string.Join("  ", ActionSyntax.Examples) });
            inspector.Add(Btn("+ row at bottom", () => Change(() => Layer.Rows.Add(new Row { Keys = [Key.Plain("a")] }))));
            return;
        }

        inspector.Add(Field("Tap", ActionSyntax.Format(key.Tap), s => key.Tap = ActionSyntax.Parse(s)));
        inspector.Add(Field("Label (blank = from tap)", key.Label ?? "", s => key.Label = s.Length == 0 ? null : s));
        inspector.Add(Field("Width", key.Width.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), s => key.Width = Math.Clamp(float.Parse(s, System.Globalization.CultureInfo.InvariantCulture), 0.1f, 20)));
        inspector.Add(Field("Long-press (space separated)", string.Join(' ', key.LongPress.Select(ActionSyntax.Format)),
            s => key.LongPress = [.. s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(ActionSyntax.Parse)]));
        inspector.Add(Field("Behavior (@modtap:@mo:nav:200, @dance:a|b)", ActionSyntax.FormatBehavior(key.Behavior), s => key.Behavior = ActionSyntax.ParseBehavior(s)));
        inspector.Add(Field("Id (for combos/leader)", key.Id ?? "", s => key.Id = s.Length == 0 ? null : s));

        var swipe = new Switch { IsToggled = key.Swipeable };
        swipe.Toggled += (_, e) => Change(() => key.Swipeable = e.Value);
        inspector.Add(Wrap(new Label { Text = "Swipeable", VerticalOptions = LayoutOptions.Center }, swipe));

        // Flick directions laid out where you'd flick them; the middle is out-and-back (Return).
        inspector.Add(new Label { Text = "Flick (center = out and back)", FontAttributes = FontAttributes.Bold });
        var grid = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star), new(GridLength.Star)], RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto)] };
        FlickDir[] cells = [FlickDir.NW, FlickDir.N, FlickDir.NE, FlickDir.W, FlickDir.Return, FlickDir.E, FlickDir.SW, FlickDir.S, FlickDir.SE];
        for (int c = 0; c < 9; c++)
        {
            var dir = cells[c];
            var entry = new Entry { Placeholder = dir.ToString(), Text = key.Flick.TryGetValue(dir, out var a) ? ActionSyntax.Format(a) : "" };
            OnDone(entry, s => { if (s.Length == 0) key.Flick.Remove(dir); else key.Flick[dir] = ActionSyntax.Parse(s); });
            grid.Add(entry, c % 3, c / 3);
        }
        inspector.Add(grid);
        inspector.Add(Field("Flick angles for this key (blank = layout's). Degrees, 0 = east, counter-clockwise: N=45-135 E=315-45",
            ActionSyntax.FormatZones(key.FlickZones), s => key.FlickZones = ActionSyntax.ParseZones(s)));

        inspector.Add(Field("Row height", row.Height.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), s => row.Height = Math.Clamp(float.Parse(s, System.Globalization.CultureInfo.InvariantCulture), 0.2f, 5)));
        inspector.Add(Wrap(
            Btn("+ key ←", () => Insert(0)), Btn("+ key →", () => Insert(1)), Btn("Delete key", () => Change(() => { Locate(key)!.Value.row.Keys.Remove(key); selected = null; }))));
        inspector.Add(Wrap(
            Btn("+ row ↑", () => AddRow(0)), Btn("+ row ↓", () => AddRow(1)), Btn("Delete row", () => Change(() => { Layer.Rows.Remove(row); selected = null; }))));

        void Insert(int after) => Change(() => { var (r, i) = Locate(key)!.Value; r.Keys.Insert(i + after, Key.Plain("?")); });
        void AddRow(int after) => Change(() => Layer.Rows.Insert(Layer.Rows.IndexOf(row) + after, new Row { Keys = [Key.Plain("?")] }));
    }

    View Field(string label, string value, Action<string> set)
    {
        var entry = new Entry { Text = value };
        OnDone(entry, set);
        return new VerticalStackLayout { Children = { new Label { Text = label, FontSize = 12 }, entry } };
    }

    void OnDone(Entry entry, Action<string> set)
    {
        string last = entry.Text ?? "";
        void Commit()
        {
            var text = entry.Text ?? "";
            if (text == last) return;
            last = text;
            Change(() => set(text));
        }
        entry.Completed += (_, _) => Commit();
        entry.Unfocused += (_, _) => Commit();
    }

    // ---- Layers, layout properties, theme, JSON ----

    async Task AddLayer()
    {
        var id = await DisplayPromptAsync("New layer", "Id (e.g. fn, nav)");
        if (string.IsNullOrWhiteSpace(id) || layout.Find(id) is not null) return;
        Change(() => layout.Layers.Add(new Layer { Id = id.Trim(), Rows = [new Row { Keys = [Key.Plain("?"), new Key { Tap = new LayerAction(LayerMode.TO, layout.Layers[0].Id), Label = "⏎", Width = 1.5f }] }] }));
        layerId = id.Trim();
        RefreshLayers();
        Select(null);
    }

    async Task DeleteLayer()
    {
        if (Layer == layout.Layers[0]) { await DisplayAlertAsync("Base layer", "The first layer can't be deleted.", "OK"); return; }
        if (!await DisplayAlertAsync("Delete layer?", layerId, "Delete", "Cancel")) return;
        Change(() => layout.Layers.Remove(Layer));
        RefreshLayers();
        Select(null);
    }

    async Task EditLayoutProps()
    {
        var page = new ContentPage { Title = "Layout" };
        var stack = new VerticalStackLayout { Padding = 16, Spacing = 6 };
        stack.Add(Field("Language (BCP-47)", layout.Language, s => layout.Language = s.Trim()));
        stack.Add(Field("Composer (hangul, telex, translit:itrans-hi@bn, kanakanji, pinyin, …)", layout.Composer ?? "", s => layout.Composer = s.Length == 0 ? null : s.Trim()));
        stack.Add(Field("Flick angles for all keys (blank = eight 45° sectors): N=45-135 E=315-45 S=225-315 W=135-225",
            ActionSyntax.FormatZones(layout.FlickZones), s => layout.FlickZones = ActionSyntax.ParseZones(s)));
        stack.Add(Field("Font", layout.Font ?? "", s => layout.Font = s.Length == 0 ? null : s));
        stack.Add(Field("Accents (space separated: e=éèê a=àáâ)", string.Join(" ", layout.Accents.Select(kv => $"{kv.Key}={kv.Value}")),
            s => layout.Accents = s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1])));
        page.Content = new ScrollView { Content = stack };
        await Navigation.PushAsync(page);
    }

    async Task EditTheme()
    {
        var theme = layout.Theme ??= new Theme();
        var page = new ContentPage { Title = "Theme" };
        var stack = new VerticalStackLayout { Padding = 16, Spacing = 6 };
        foreach (var prop in typeof(Theme).GetProperties())
        {
            var swatch = new BoxView { WidthRequest = 32, HeightRequest = 32, Color = SafeColor((string)prop.GetValue(theme)!) };
            var entry = new Entry { Text = (string)prop.GetValue(theme)!, WidthRequest = 140 };
            OnDone(entry, s => { _ = Color.FromArgb(s); prop.SetValue(theme, s); swatch.Color = SafeColor(s); });
            stack.Add(Wrap(new Label { Text = prop.Name, WidthRequest = 110, VerticalOptions = LayoutOptions.Center }, entry, swatch));
        }
        page.Content = new ScrollView { Content = stack };
        await Navigation.PushAsync(page);
    }

    static Color SafeColor(string hex) { try { return Color.FromArgb(hex); } catch { return Colors.Transparent; } }

    async Task EditJson()
    {
        var editor = new Editor { Text = Json.Save(layout), AutoSize = EditorAutoSizeOption.TextChanges, FontFamily = "monospace", FontSize = 12 };
        var page = new ContentPage { Title = "JSON" };
        page.ToolbarItems.Add(new ToolbarItem("Apply", null, async () =>
        {
            try
            {
                var parsed = Json.LoadLayout(editor.Text ?? "", MainPage.Store.Layout);
                if (parsed.Validate() is [_, ..] errors) throw new FormatException(string.Join("\n", errors));
                undo.Push(Json.Save(layout));
                layout = parsed;
                RefreshLayers();
                Select(null);
                await Navigation.PopAsync();
            }
            catch (Exception e) { await page.DisplayAlertAsync("Invalid layout", e.Message, "OK"); }
        }));
        page.Content = new ScrollView { Content = editor };
        await Navigation.PushAsync(page);
    }

    async Task Save()
    {
        if (layout.Validate() is [_, ..] errors) { await DisplayAlertAsync("Can't save", string.Join("\n", errors), "OK"); return; }
        layout.Name = Title;
        MainPage.Store.Save(layout);
        await DisplayAlertAsync("Saved", "The keyboard picks it up next time it opens.", "OK");
    }

    // ---- UI bits ----

    static Button Btn(string text, Action onClick) { var b = new Button { Text = text, Padding = new(8, 0) }; b.Clicked += (_, _) => onClick(); return b; }
    static Button Btn(string text, Func<Task> onClick) { var b = new Button { Text = text, Padding = new(8, 0) }; b.Clicked += async (_, _) => await onClick(); return b; }
    static FlexLayout Wrap(params View[] views)
    {
        var f = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.Center };
        foreach (var v in views) { v.Margin = new(0, 0, 6, 6); f.Add(v); }
        return f;
    }
}

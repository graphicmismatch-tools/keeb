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
    bool landscape; // editing the landscape version of the layer (Layout.Landscape)
    readonly Stack<string> undo = new();
    readonly KeyboardDrawable drawable = new() { KeyPreview = false };
    readonly GraphicsView preview;
    readonly Picker layers = new() { Title = "Layer" };
    readonly Picker orientation = new() { Title = "Orientation", ItemsSource = new[] { "Portrait", "Landscape" }, SelectedIndex = 0 };
    readonly VerticalStackLayout inspector = new() { Spacing = 6 };
    Key? selected;
    // Drag state.
    CPoint? downAt;
    bool dragging;
    (Key Key, float StartWidth, float Unit, float StartX)? resizing; // dragging the selected key's right edge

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
        preview.StartInteraction += (_, e) =>
        {
            (downAt, dragging) = (P(e.Touches[0]), false);
            if (!UsesPortrait && selected is { } sel && drawable.Geometry is { } geo && geo.Keys.FirstOrDefault(b => b.Key == sel) is { } box
                && OnRightEdge(box.Rect, downAt.Value))
            {
                undo.Push(Json.Save(layout));
                resizing = (sel, sel.Width, geo.Unit, downAt.Value.X);
            }
        };
        preview.DragInteraction += (_, e) =>
        {
            if (resizing is { } rs)
            {
                rs.Key.Width = LayoutEdit.ResizeWidth(rs.StartWidth, (P(e.Touches[0]).X - rs.StartX) / rs.Unit);
                Redraw();
                return;
            }
            if (downAt is not { } start || drawable.Geometry?.HitTest(start) is not { } box) return;
            var at = P(e.Touches[0]);
            if (!dragging && (at - start).Length < 12) return;
            dragging = true;
            drawable.Dragging = (box.Key, at);
            preview.Invalidate();
        };
        preview.EndInteraction += (_, e) =>
        {
            if (resizing is { } rs)
            {
                if (rs.Key.Width == rs.StartWidth) undo.Pop(); // a tap on the handle changed nothing
                (resizing, downAt) = (null, null);
                Select(rs.Key); // refresh the Width field
                Redraw();
                return;
            }
            var at = P(e.Touches[0]);
            if (dragging && drawable.Dragging is { } drag) Drop(drag.Key, at);
            else if (drawable.Geometry?.HitTest(at) is { } box) Select(box.Key);
            (downAt, dragging, drawable.Dragging) = (null, false, null);
            Redraw();
        };
        preview.CancelInteraction += (_, _) => { (downAt, dragging, drawable.Dragging, resizing) = (null, false, null, null); Redraw(); };

        layers.SelectedIndexChanged += (_, _) =>
        {
            if (layers.SelectedItem is string id && id != layerId) { layerId = id; Select(null); }
        };
        orientation.SelectedIndexChanged += (_, _) =>
        {
            landscape = orientation.SelectedIndex == 1;
            // Keep the keyboard's shape: in landscape it is much wider than tall.
            var d = DeviceDisplay.MainDisplayInfo;
            double ratio = Math.Min(d.Width, d.Height) / Math.Max(Math.Max(d.Width, d.Height), 1);
            preview.HeightRequest = landscape ? Math.Max(120, preview.Width * 0.45 * ratio) : 280;
            Select(null);
        };

        Content = new Grid
        {
            RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star)],
            Children =
            {
                Wrap(layers, orientation, Btn("+ layer", AddLayer), Btn("− layer", DeleteLayer), Btn("Layout…", EditLayoutProps), Btn("Chords…", EditChords), Btn("Theme…", EditTheme)),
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

    Layer Layer => layout.Find(layerId, landscape) ?? layout.Layers[0];

    /// <summary>In landscape, but this layer has no landscape version: it shows its portrait keys, which aren't edited from here.</summary>
    bool UsesPortrait => landscape && layout.Landscape?.Find(l => l.Id == layerId) is null;

    (Row row, int index)? Locate(Key key) => LayoutEdit.Locate(Layer, key);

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
            drawable.Geometry = new Geometry(layout, layerId, (float)preview.Width, (float)preview.Height, landscape);
        drawable.Selected = selected;
        var settings = MainPage.Store.LoadSettings();
        drawable.Theme = Themes.Resolve(layout, settings, Look.SystemDark);
        (drawable.Margin, drawable.Padding, drawable.LabelScale) = (settings.KeyMargin, settings.KeyPadding, settings.LabelScale);
        preview.Invalidate();
    }

    void RefreshLayers()
    {
        if (layout.Find(layerId) is null) layerId = layout.Layers[0].Id;
        layers.ItemsSource = layout.Layers.Select(l => l.Id).ToList();
        layers.SelectedItem = layerId;
    }

    /// <summary>The selected key's resize handle: its right edge, a finger's width either side.</summary>
    static bool OnRightEdge(Keeb.Core.Rect r, CPoint p) => MathF.Abs(p.X - (r.X + r.W)) <= MathF.Max(14, r.W * 0.2f) && p.Y >= r.Y && p.Y < r.Y + r.H;

    void Drop(Key key, CPoint at)
    {
        if (UsesPortrait || drawable.Geometry?.HitTest(at) is not { } target || target.Key == key) return;
        Change(() => LayoutEdit.Move(Layer, key, target.Key, after: at.X > target.Rect.Center.X));
        Select(key);
    }

    // ---- Inspector ----

    void Select(Key? key)
    {
        if (UsesPortrait) key = null;
        selected = key;
        inspector.Clear();
        Redraw();
        if (UsesPortrait)
        {
            inspector.Add(new Label { Text = $"In landscape, '{layerId}' shows its portrait keys. Give it its own landscape keys to edit them separately." });
            inspector.Add(Btn("Make landscape keys (copy of portrait)", () => { Change(() => LayoutEdit.AddLandscape(layout, layerId)); Select(null); }));
            return;
        }
        if (landscape) inspector.Add(Btn("Use portrait keys in landscape", () => { Change(() => LayoutEdit.RemoveLandscape(layout, layerId)); Select(null); }));
        if (key is null || Locate(key) is not var (row, _))
        {
            inspector.Add(new Label { Text = "Tap a key to edit it. Drag a key to move it, or the selected key's right edge to change its width.\n\nActions: plain text types itself; " + string.Join("  ", ActionSyntax.Examples) });
            inspector.Add(Btn("+ row at bottom", () => Change(() => Layer.Rows.Add(new Row { Keys = [Key.Plain("a")] }))));
            return;
        }

        inspector.Add(Field("Tap", ActionSyntax.Format(key.Tap), s => key.Tap = ActionSyntax.Parse(s)));
        inspector.Add(Field("Label (blank = from tap)", key.Label ?? "", s => key.Label = s.Length == 0 ? null : s));
        inspector.Add(Field("Width", key.Width.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), s => key.Width = Math.Clamp(float.Parse(s, System.Globalization.CultureInfo.InvariantCulture), 0.1f, 20)));
        var spacing = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 8 };
        spacing.Add(Field("Margin dp (blank = layout's)", Dp(key.Margin), s => key.Margin = ParseDp(s)), 0);
        spacing.Add(Field("Padding dp (blank = layout's)", Dp(key.Padding), s => key.Padding = ParseDp(s)), 1);
        inspector.Add(spacing);
        inspector.Add(UI.Muted("Label sizes for this key, × normal (blank = layout's)"));
        inspector.Add(ScaleFields(key.LabelScale, v => key.LabelScale = v));
        inspector.Add(Field("Long-press (space separated)", string.Join(' ', key.LongPress.Select(ActionSyntax.Format)),
            s => key.LongPress = [.. s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(ActionSyntax.Parse)]));
        inspector.Add(Field("Behavior (@modtap:@mo:nav:200, @dance:a|b)", ActionSyntax.FormatBehavior(key.Behavior), s => key.Behavior = ActionSyntax.ParseBehavior(s)));
        inspector.Add(Field("Id (for combos, chords, leader)", key.Id ?? "", s => key.Id = s.Length == 0 ? null : s));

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
        inspector.Add(Field("Circle on the key (blank = tap)", key.Circle is null ? "" : ActionSyntax.Format(key.Circle), s => key.Circle = s.Length == 0 ? null : ActionSyntax.Parse(s)));
        inspector.Add(Field("Flick out and back, per direction (N=A E=B …)", ActionSyntax.FormatDirs(key.FlickBack), s => key.FlickBack = ActionSyntax.ParseDirs(s)));
        inspector.Add(Field("Long flick, per direction (N=1 E=2 …)", ActionSyntax.FormatDirs(key.LongFlick), s => key.LongFlick = ActionSyntax.ParseDirs(s)));
        inspector.Add(Field("Flick angles for this key (blank = layout's). Degrees, 0 = east, counter-clockwise: N=45-135 E=315-45",
            ActionSyntax.FormatZones(key.FlickZones), s => key.FlickZones = ActionSyntax.ParseZones(s)));

        inspector.Add(Field("Row height", row.Height.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), s => row.Height = Math.Clamp(float.Parse(s, System.Globalization.CultureInfo.InvariantCulture), 0.2f, 5)));
        inspector.Add(Wrap(
            Btn("+ key ←", () => Insert(0)), Btn("+ key →", () => Insert(1)), Btn("Duplicate", () => Change(() => LayoutEdit.Duplicate(Layer, key))), Btn("Delete key", () => Change(() => { LayoutEdit.DeleteKey(Layer, key); selected = null; }))));
        inspector.Add(Wrap(
            Btn("+ row ↑", () => AddRow(0)), Btn("+ row ↓", () => AddRow(1)), Btn("Delete row", () => Change(() => { Layer.Rows.Remove(row); selected = null; }))));

        void Insert(int after) => Change(() => LayoutEdit.InsertKey(Layer, key, after == 1));
        void AddRow(int after) => Change(() => LayoutEdit.InsertRow(Layer, Layer.Rows.IndexOf(row) + after));
    }

    View Field(string label, string value, Action<string> set)
    {
        var entry = new Entry { Text = value };
        OnDone(entry, set);
        return new VerticalStackLayout { Children = { UI.Muted(label), entry } };
    }

    static string Dp(float? v) => v?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) ?? "";
    /// <summary>Blank clears the override; otherwise dp, 0 to 40.</summary>
    static float? ParseDp(string s) => s.Trim().Length == 0 ? null : Math.Clamp(float.Parse(s, System.Globalization.CultureInfo.InvariantCulture), 0, 40);

    /// <summary>The five label-size multipliers, blank = inherit. Sets null once every part is blank.</summary>
    View ScaleFields(LabelScale? scale, Action<LabelScale?> set)
    {
        var grid = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star), new(GridLength.Star)], RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto)], ColumnSpacing = 8 };
        int i = 0;
        foreach (var (name, get, put) in LabelScale.Parts)
        {
            grid.Add(Field(name, Dp(scale is null ? null : get(scale)), s =>
            {
                var next = scale ?? new LabelScale();
                put(next, s.Trim().Length == 0 ? null : Math.Clamp(float.Parse(s.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture), LabelScale.Min, LabelScale.Max));
                scale = next.IsEmpty ? null : next;
                set(scale);
            }), i % 3, i / 3);
            i++;
        }
        return grid;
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
        Change(() => LayoutEdit.AddLayer(layout, id.Trim()));
        layerId = id.Trim();
        RefreshLayers();
        Select(null);
    }

    async Task DeleteLayer()
    {
        if (Layer == layout.Layers[0]) { await DisplayAlertAsync("Base layer", "The first layer can't be deleted.", "OK"); return; }
        if (!await DisplayAlertAsync("Delete layer?", layerId, "Delete", "Cancel")) return;
        Change(() => LayoutEdit.DeleteLayer(layout, layerId)); // references to it become None, so the layout stays valid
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
        stack.Add(Field("Key margin in dp, space around each key (blank = app setting)", Dp(layout.KeyMargin), s => layout.KeyMargin = ParseDp(s)));
        stack.Add(Field("Key padding in dp, space inside each key around its label (blank = app setting)", Dp(layout.KeyPadding), s => layout.KeyPadding = ParseDp(s)));
        stack.Add(UI.Muted("Label sizes for all keys, × normal (blank = app setting)"));
        stack.Add(ScaleFields(layout.LabelScale, v => layout.LabelScale = v));
        stack.Add(Field("Font", layout.Font ?? "", s => layout.Font = s.Length == 0 ? null : s));
        stack.Add(Field("Accents (space separated: e=éèê a=àáâ)", string.Join(" ", layout.Accents.Select(kv => $"{kv.Key}={kv.Value}")),
            s => layout.Accents = s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1])));
        page.Content = new ScrollView { Content = stack };
        await Navigation.PushAsync(page);
    }

    /// <summary>Chords as text, one per line ("d1 d2 = b"), with the key names they can use.</summary>
    async Task EditChords()
    {
        var page = new ContentPage { Title = "Chords" };
        var editor = new Editor { Text = ActionSyntax.FormatChords(layout.Chords), AutoSize = EditorAutoSizeOption.TextChanges, FontFamily = "monospace", Placeholder = "d1 d2 = b" };
        page.ToolbarItems.Add(new ToolbarItem("Apply", null, async () =>
        {
            try
            {
                var chords = ActionSyntax.ParseChords(editor.Text ?? "");
                var old = layout.Chords;
                layout.Chords = chords;
                var errors = layout.Validate();
                layout.Chords = old;
                if (errors.Count > 0) throw new FormatException(string.Join("\n", errors));
                Change(() => layout.Chords = chords);
                await Navigation.PopAsync();
            }
            catch (Exception e) { await page.DisplayAlertAsync("Invalid chords", e.Message, "OK"); }
        }));
        page.Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = 16, Spacing = 8,
                Children =
                {
                    UI.Muted("One chord per line: the keys held together, then = and what it types, e.g. \"a s = w\" or \"d1 d2 d4 = @enter\". It types when the last key lifts. A key in any chord only types through chords."),
                    UI.Muted("Keys are named by their Id, else their label or text. Give a key an Id in its inspector to use it here. Keys in this layout: " + string.Join(" ", layout.KeyNames)),
                    editor,
                },
            },
        };
        await Navigation.PushAsync(page);
    }

    async Task EditTheme()
    {
        var page = new ContentPage { Title = "Layout colors" };
        var body = new VerticalStackLayout { Padding = new(16, 8, 16, 32), Spacing = 8 };
        void Build()
        {
            body.Clear();
            if (layout.Theme is null)
            {
                body.Add(UI.Muted("This layout uses the app theme. Give it its own colors to keep them whatever theme is picked."));
                body.Add(UI.Primary("Use own colors", () => { Change(() => layout.Theme = Look.Current.Clone()); Build(); return Task.CompletedTask; }));
            }
            else
            {
                body.Add(ThemePage.Editor(layout.Theme, () => Change(() => { })));
                body.Add(UI.Flat("Use the app theme instead", () => { Change(() => layout.Theme = null); Build(); }));
            }
        }
        Build();
        page.Content = new ScrollView { Content = body };
        await Navigation.PushAsync(page);
    }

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

    static Button Btn(string text, Action onClick) { var b = UI.Flat(text, onClick); b.Padding = new(12, 0); return b; }
    static Button Btn(string text, Func<Task> onClick) { var b = UI.Flat(text, onClick); b.Padding = new(12, 0); return b; }
    static FlexLayout Wrap(params View[] views)
    {
        var f = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.Center };
        foreach (var v in views) { v.Margin = new(0, 0, 6, 6); f.Add(v); }
        return f;
    }
}

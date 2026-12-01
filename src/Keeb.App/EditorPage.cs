using Keeb.Core;
using Keeb.Render;
using Layout = Keeb.Core.Layout;
using CPoint = Keeb.Core.Point;

namespace Keeb.App;

/// <summary>
/// Visual layout editor (the VIA part): a live preview drawn by the same KeyboardDrawable as the IME. Tap a key to
/// edit it, drag it to move it (within or across rows), drag the selected key's right edge to resize it. What a key
/// does is picked from a list (ActionPicker) or typed in ActionSyntax ("a", "@shift", "@mo:symbols" …). The key's
/// settings are in sections, the rarely used ones folded. Long-press anything for a short explanation (Keeb.Core.Help,
/// the same text as the web editor). Undo and redo are stacks of JSON snapshots.
/// </summary>
public sealed class EditorPage : ContentPage
{
    Layout layout;
    string layerId;
    bool landscape; // editing the landscape version of the layer (Layout.Landscape)
    readonly Stack<string> undo = new(), redo = new();
    string saved; // the layout as last saved, to warn about leaving with changes
    readonly KeyboardDrawable drawable = new() { KeyPreview = false };
    readonly GraphicsView preview;
    readonly Picker layers = new() { Title = "Layer" };
    readonly Picker orientation = new() { Title = "Orientation", ItemsSource = new[] { "Portrait", "Landscape" }, SelectedIndex = 0 };
    readonly VerticalStackLayout inspector = new() { Spacing = 8 };
    readonly Button undoButton, redoButton;
    Key? selected;
    // Drag state.
    CPoint? downAt;
    long downMs;
    bool dragging;
    (Key Key, float StartWidth, float Unit, float StartX)? resizing; // dragging the selected key's right edge
    /// <summary>Which inspector sections are open, kept while moving between keys.</summary>
    static readonly Dictionary<string, bool> open = new() { ["Basics"] = true, ["Keys and rows"] = true };

    public EditorPage(string name)
    {
        layout = MainPage.Store.Layout(name) ?? throw new ArgumentException(name);
        saved = Json.Save(layout);
        layerId = layout.Layers[0].Id;
        Title = name;

        preview = new GraphicsView { Drawable = drawable, HeightRequest = 280 };
        SemanticProperties.SetHint(preview, Help.Get("preview").Text);
        preview.SizeChanged += (_, _) => Redraw();
        preview.StartInteraction += (_, e) =>
        {
            (downAt, dragging, downMs) = (P(e.Touches[0]), false, Environment.TickCount64);
            if (!UsesPortrait && selected is { } sel && drawable.Geometry is { } geo && geo.Keys.FirstOrDefault(b => b.Key == sel) is { } box
                && OnRightEdge(box.Rect, downAt.Value))
            {
                Snapshot();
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
                return;
            }
            var at = P(e.Touches[0]);
            bool held = !dragging && Environment.TickCount64 - downMs >= 600;
            if (dragging && drawable.Dragging is { } drag) Drop(drag.Key, at);
            else if (held) _ = UI.Explain(selected is not null && drawable.Geometry?.HitTest(at)?.Key == selected ? "resize" : "preview"); // held still: what the preview does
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

        undoButton = Btn("Undo", Undo).Help("undo");
        redoButton = Btn("Redo", Redo).Help("redo");
        var top = new VerticalStackLayout
        {
            Padding = new(12, 8, 12, 0), Spacing = 2,
            Children =
            {
                Wrap(undoButton, redoButton, UI.Primary("Save", Save).Help("save"), Btn("JSON", EditJson).Help("json")),
                Wrap(layers.Help("layer"), orientation.Help("orientation"), Btn("Add layer", AddLayer).Help("add-layer"), Btn("Delete layer", DeleteLayer).Help("delete-layer")),
                Wrap(Btn("Layout settings", EditLayoutProps).Help("layout-section"), Btn("Chords", EditChords).Help("chords"), Btn("Colors", EditTheme).Help("colors")),
            },
        };
        Content = new Grid
        {
            RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star)],
            Children =
            {
                Place(top, 0),
                Place(preview, 1),
                Place(new ScrollView { Content = new VerticalStackLayout { Padding = new(12, 8, 12, 32), Children = { inspector } } }, 2),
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

    void Snapshot() { undo.Push(Json.Save(layout)); redo.Clear(); }

    void Change(Action edit)
    {
        Snapshot();
        try { edit(); }
        catch (Exception e)
        {
            Restore(undo.Pop()); // the inspector's closures point at the old objects; rebuild it on the restored ones
            _ = DisplayAlertAsync("That didn't work", e.Message, "OK");
        }
        Redraw();
    }

    void Undo() { if (undo.Count > 0) { redo.Push(Json.Save(layout)); Restore(undo.Pop()); } }
    void Redo() { if (redo.Count > 0) { undo.Push(Json.Save(layout)); Restore(redo.Pop()); } }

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
        undoButton.IsEnabled = undo.Count > 0;
        redoButton.IsEnabled = redo.Count > 0;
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

    // ---- Leaving: don't lose changes ----

    bool Dirty => Json.Save(layout) != saved;

    protected override bool OnBackButtonPressed()
    {
        if (!Dirty) return base.OnBackButtonPressed();
        Dispatcher.Dispatch(async () =>
        {
            var choice = await UI.Choose(Navigation, "Save your changes?", ("save", "Save"), ("delete", "Discard changes"), ("close", "Keep editing"));
            if (choice == "Save" && await Save()) await Navigation.PopAsync();
            else if (choice == "Discard changes") { saved = Json.Save(layout); await Navigation.PopAsync(); }
        });
        return true;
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
            inspector.Add(Btn("Make landscape keys (copy of portrait)", () => { Change(() => LayoutEdit.AddLandscape(layout, layerId)); Select(null); }).Help("landscape-make"));
            return;
        }
        if (landscape) inspector.Add(Btn("Use portrait keys in landscape", () => { Change(() => LayoutEdit.RemoveLandscape(layout, layerId)); Select(null); }).Help("landscape-drop"));
        if (key is null || Locate(key) is not var (row, _))
        {
            inspector.Add(UI.Card(
                new Label { Text = "Editing a layout", FontAttributes = FontAttributes.Bold },
                UI.Muted("1. Tap a key to select it.\n2. Choose what it does, its label and its size below.\n3. Drag a key to move it; drag the selected key's right edge to resize it.\n4. Save. The keyboard uses it the next time it opens."),
                UI.Muted("Long-press any button or label for a short explanation.")).Help("intro"));
            inspector.Add(Btn("Add a row at the bottom", () => Change(() => Layer.Rows.Add(new Row { Keys = [Key.Plain("a")] }))).Help("add-row"));
            return;
        }

        // Basics: what it does, how it looks, how big it is.
        inspector.Add(Section("Basics", "section-basics",
            ActionField("Tap", "tap", key.Tap, a => key.Tap = a ?? new NoneAction(), canClear: false),
            UI.Muted(Help.Explain(key.Tap)),
            Field("Label (blank = from the tap)", "label", key.Label ?? "", s => key.Label = s.Length == 0 ? null : s),
            Two(Field("Width", "width", F(key.Width), s => key.Width = Math.Clamp(Num(s), 0.1f, 20), Keyboard.Numeric),
                Field("Row height", "row-height", F(row.Height), s => row.Height = Math.Clamp(Num(s), 0.2f, 5), Keyboard.Numeric)),
            LongPressField(key)));

        // Gestures: flicks laid out where you'd flick them; the middle is out-and-back (Return).
        var grid = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star), new(GridLength.Star)], RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto)], ColumnSpacing = 4, RowSpacing = 4 };
        FlickDir[] cells = [FlickDir.NW, FlickDir.N, FlickDir.NE, FlickDir.W, FlickDir.Return, FlickDir.E, FlickDir.SW, FlickDir.S, FlickDir.SE];
        for (int c = 0; c < 9; c++)
        {
            var dir = cells[c];
            var has = key.Flick.TryGetValue(dir, out var a);
            var cell = new Button { Text = has ? ActionSyntax.Format(a!) : dir == FlickDir.Return ? "↺" : Arrow(dir), StyleClass = has ? [] : ["flat"], Padding = new(4, 0), FontFamily = has ? "monospace" : null };
            SemanticProperties.SetDescription(cell, $"Flick {dir}: {(has ? ActionSyntax.Format(a!) : "nothing")}");
            cell.Clicked += async (_, _) =>
            {
                var (outcome, picked) = await ActionPicker.Pick(Navigation, layout, dir == FlickDir.Return ? "Out and back" : $"Flick {dir}", has ? a : null, canClear: true);
                if (outcome == ActionPicker.Outcome.Picked) Change(() => key.Flick[dir] = picked!);
                else if (outcome == ActionPicker.Outcome.Cleared) Change(() => key.Flick.Remove(dir));
                else return;
                Select(key);
            };
            grid.Add(cell.Help("flick"), c % 3, c / 3);
        }
        inspector.Add(Section("Gestures", "section-gestures",
            UI.Muted("Flicks: tap a direction to choose what sliding that way does. The middle is out and back.").Help("flick"),
            grid,
            ActionField("Circle (blank = tap)", "circle", key.Circle, a => key.Circle = a, canClear: true),
            Field("Out and back, per direction (N=A E=B)", "flick-back", ActionSyntax.FormatDirs(key.FlickBack), s => key.FlickBack = ActionSyntax.ParseDirs(s)),
            Field("Long flick, per direction (N=1 E=2)", "long-flick", ActionSyntax.FormatDirs(key.LongFlick), s => key.LongFlick = ActionSyntax.ParseDirs(s)),
            Field("Flick angles for this key (blank = layout's)", "key-flick-angles", ActionSyntax.FormatZones(key.FlickZones), s => key.FlickZones = ActionSyntax.ParseZones(s))));

        inspector.Add(Section("Look", "section-look",
            Two(Field("Margin dp (blank = layout's)", "key-margin", Dp(key.Margin), s => key.Margin = ParseDp(s), Keyboard.Numeric),
                Field("Padding dp (blank = layout's)", "key-padding", Dp(key.Padding), s => key.Padding = ParseDp(s), Keyboard.Numeric)),
            UI.Muted("Label sizes for this key, × normal (blank = layout's)").Help("key-label-sizes"),
            ScaleFields(key.LabelScale, v => key.LabelScale = v)));

        var swipe = new Switch { IsToggled = key.Swipeable };
        swipe.Toggled += (_, e) => Change(() => key.Swipeable = e.Value);
        inspector.Add(Section("Advanced", "section-advanced",
            Field("Hold behavior (@modtap:@mo:nav:200, @dance:a|b)", "behavior", ActionSyntax.FormatBehavior(key.Behavior), s => key.Behavior = ActionSyntax.ParseBehavior(s)),
            Field("Id (for combos, chords, leader)", "id", key.Id ?? "", s => key.Id = s.Length == 0 ? null : s),
            Wrap(new Label { Text = "Swipeable", VerticalOptions = LayoutOptions.Center }.Help("swipeable"), swipe)));

        inspector.Add(Section("Keys and rows", "section-edit",
            Wrap(Btn("Add key before", () => Insert(false)).Help("key-before"), Btn("Add key after", () => Insert(true)).Help("key-after"),
                Btn("Duplicate", () => { Change(() => selected = LayoutEdit.Duplicate(Layer, key)); Select(selected); }).Help("duplicate"),
                Btn("Delete key", () => { Change(() => LayoutEdit.DeleteKey(Layer, key)); Select(null); }).Help("delete-key")),
            Wrap(Btn("Add row above", () => AddRow(0)).Help("row-above"), Btn("Add row below", () => AddRow(1)).Help("row-below"),
                Btn("Delete row", () => { Change(() => Layer.Rows.Remove(row)); Select(null); }).Help("delete-row"))));

        void Insert(bool after) { Change(() => selected = LayoutEdit.InsertKey(Layer, key, after)); Select(selected); }
        void AddRow(int after) { Change(() => LayoutEdit.InsertRow(Layer, Layer.Rows.IndexOf(row) + after)); Select(key); }
    }

    static string Arrow(FlickDir d) => d switch
    {
        FlickDir.N => "↑", FlickDir.S => "↓", FlickDir.E => "→", FlickDir.W => "←",
        FlickDir.NE => "↗", FlickDir.NW => "↖", FlickDir.SE => "↘", FlickDir.SW => "↙", _ => "·",
    };

    /// <summary>A heading that folds its contents; whether it's open is remembered while moving between keys.</summary>
    static View Section(string title, string helpId, params View[] children)
    {
        bool isOpen = open.GetValueOrDefault(title);
        var body = new VerticalStackLayout { Spacing = 8, IsVisible = isOpen };
        foreach (var c in children) body.Add(c);
        // A button, not a tapped label: it takes both the tap (fold) and the long-press (help).
        var header = new Button { Text = (isOpen ? "▾  " : "▸  ") + title, StyleClass = ["flat"], FontAttributes = FontAttributes.Bold, FontSize = 16, BorderWidth = 0, HorizontalOptions = LayoutOptions.Fill, MinimumHeightRequest = 44, Padding = new(0) };
        header.HandlerChanged += (_, _) =>
        {
#if ANDROID
            if (header.Handler?.PlatformView is Android.Widget.Button b) b.Gravity = Android.Views.GravityFlags.Start | Android.Views.GravityFlags.CenterVertical;
#endif
        };
        header.Clicked += (_, _) =>
        {
            body.IsVisible = open[title] = !body.IsVisible;
            header.Text = (body.IsVisible ? "▾  " : "▸  ") + title;
        };
        header.Help(helpId);
        return new Border { StyleClass = ["card"], Padding = new(12, 4, 12, 10), Content = new VerticalStackLayout { Spacing = 4, Children = { header, body } } };
    }

    /// <summary>An action, typed or chosen from the list.</summary>
    View ActionField(string label, string helpId, KeyAction? value, Action<KeyAction?> set, bool canClear)
    {
        var entry = new Entry { Text = value is null ? "" : ActionSyntax.Format(value), FontFamily = "monospace" };
        OnDone(entry, s => set(s.Trim().Length == 0 ? (canClear ? null : throw new FormatException("A key needs something to do: choose one, or @none.")) : ActionSyntax.Parse(s.Trim())));
        var choose = Btn("Choose…", async () =>
        {
            var (outcome, picked) = await ActionPicker.Pick(Navigation, layout, label, value, canClear);
            if (outcome == ActionPicker.Outcome.Cancelled) return;
            Change(() => set(outcome == ActionPicker.Outcome.Cleared ? null : picked));
            Select(selected);
        }).Help("pick");
        var row = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 6 };
        row.Add(entry, 0);
        row.Add(choose, 1);
        return new VerticalStackLayout { Children = { UI.Muted(label), row } }.Help(helpId);
    }

    /// <summary>The long-press choices: typed with spaces between, or added one at a time from the list.</summary>
    View LongPressField(Key key)
    {
        var entry = new Entry { Text = string.Join(' ', key.LongPress.Select(ActionSyntax.Format)), FontFamily = "monospace" };
        OnDone(entry, s => key.LongPress = [.. s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(ActionSyntax.Parse)]);
        var add = Btn("Add…", async () =>
        {
            var (outcome, picked) = await ActionPicker.Pick(Navigation, layout, "Add a long-press choice");
            if (outcome != ActionPicker.Outcome.Picked) return;
            Change(() => key.LongPress.Add(picked!));
            Select(key);
        }).Help("pick");
        var row = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 6 };
        row.Add(entry, 0);
        row.Add(add, 1);
        return new VerticalStackLayout { Children = { UI.Muted("Long-press choices (space separated)"), row } }.Help("long-press");
    }

    View Field(string label, string helpId, string value, Action<string> set, Keyboard? keyboard = null)
    {
        var entry = new Entry { Text = value };
        if (keyboard is not null) entry.Keyboard = keyboard;
        OnDone(entry, set);
        return new VerticalStackLayout { Children = { UI.Muted(label), entry } }.Help(helpId);
    }

    static Grid Two(View a, View b)
    {
        var g = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 8 };
        g.Add(a, 0);
        g.Add(b, 1);
        return g;
    }

    static string F(float f) => f.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
    static float Num(string s) => float.Parse(s.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture);
    static string Dp(float? v) => v?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) ?? "";
    /// <summary>Blank clears the override; otherwise dp, 0 to 40.</summary>
    static float? ParseDp(string s) => s.Trim().Length == 0 ? null : Math.Clamp(Num(s), 0, 40);

    /// <summary>The five label-size multipliers, blank = inherit. Sets null once every part is blank.</summary>
    View ScaleFields(LabelScale? scale, Action<LabelScale?> set)
    {
        var grid = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star), new(GridLength.Star)], RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto)], ColumnSpacing = 8 };
        int i = 0;
        foreach (var (name, get, put) in LabelScale.Parts)
        {
            grid.Add(Field(name, "scale-" + name.ToLowerInvariant(), Dp(scale is null ? null : get(scale)), s =>
            {
                var next = scale ?? new LabelScale();
                put(next, s.Trim().Length == 0 ? null : Math.Clamp(Num(s), LabelScale.Min, LabelScale.Max));
                scale = next.IsEmpty ? null : next;
                set(scale);
            }, Keyboard.Numeric), i % 3, i / 3);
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
        var id = await DisplayPromptAsync("New layer", "A short name, like fn or nav. Keys reach it with @mo:name (while held) or @to:name.");
        if (string.IsNullOrWhiteSpace(id) || layout.Find(id.Trim()) is not null) return;
        Change(() => LayoutEdit.AddLayer(layout, id.Trim()));
        layerId = id.Trim();
        RefreshLayers();
        Select(null);
    }

    async Task DeleteLayer()
    {
        if (Layer == layout.Layers[0]) { await DisplayAlertAsync("Base layer", "The first layer can't be deleted.", "OK"); return; }
        if (!await DisplayAlertAsync($"Delete the {layerId} layer?", "Keys that switch to it will do nothing.", "Delete", "Cancel")) return;
        Change(() => LayoutEdit.DeleteLayer(layout, layerId)); // references to it become None, so the layout stays valid
        RefreshLayers();
        Select(null);
    }

    async Task EditLayoutProps()
    {
        var page = new ContentPage { Title = "Layout settings" };
        var stack = new VerticalStackLayout { Padding = 16, Spacing = 10 };
        stack.Add(UI.Muted("Long-press a setting for what it does."));
        stack.Add(Field("Language (en, de, ja…)", "language", layout.Language, s => layout.Language = s.Trim()));
        stack.Add(Field("Input method (hangul, telex, pinyin, kanakanji, translit:itrans-hi…)", "composer", layout.Composer ?? "", s => layout.Composer = s.Length == 0 ? null : s.Trim()));
        stack.Add(Field("Font (blank = the phone's)", "font", layout.Font ?? "", s => layout.Font = s.Length == 0 ? null : s));
        stack.Add(Field("Accents (space separated: e=éèê a=àáâ)", "accents", string.Join(" ", layout.Accents.Select(kv => $"{kv.Key}={kv.Value}")),
            s => layout.Accents = s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1])));
        stack.Add(Field("Shift overrides (space separated: ,=; .=:)", "shifted", string.Join(" ", layout.Shifted.Select(kv => $"{kv.Key}={kv.Value}")),
            s => layout.Shifted = s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2)).Where(p => p.Length == 2 && p[0].Length > 0 && p[1].Length > 0).ToDictionary(p => p[0], p => p[1])));
        stack.Add(Field("Flick angles (blank = eight 45° slices): N=45-135 E=315-45", "flick-angles",
            ActionSyntax.FormatZones(layout.FlickZones), s => layout.FlickZones = ActionSyntax.ParseZones(s)));
        stack.Add(Two(Field("Key margin dp (blank = app's)", "layout-margin", Dp(layout.KeyMargin), s => layout.KeyMargin = ParseDp(s), Keyboard.Numeric),
            Field("Key padding dp (blank = app's)", "layout-padding", Dp(layout.KeyPadding), s => layout.KeyPadding = ParseDp(s), Keyboard.Numeric)));
        stack.Add(UI.Muted("Label sizes for all keys, × normal (blank = app's)").Help("layout-label-sizes"));
        stack.Add(ScaleFields(layout.LabelScale, v => layout.LabelScale = v));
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
                    UI.Muted("One chord per line: the keys held together, then = and what it types, e.g. \"a s = w\" or \"d1 d2 d4 = @enter\". It types when the last key lifts. A key in any chord only types through chords.").Help("chords"),
                    UI.Muted("Keys are named by their Id, else their label or text. Give a key an Id under Advanced to use it here. Keys in this layout: " + string.Join(" ", layout.KeyNames.Take(60)) + (layout.KeyNames.Count() > 60 ? " …" : "")).Help("id"),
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
                body.Add(UI.Muted("This layout uses the app theme. Give it its own colors to keep them whatever theme is picked.").Help("colors"));
                body.Add(UI.Primary("Use own colors", () => { Change(() => layout.Theme = Look.Current.Clone()); Build(); return Task.CompletedTask; }).Help("own-colors"));
            }
            else
            {
                body.Add(ThemePage.Editor(layout.Theme, () => Change(() => { })));
                body.Add(UI.Flat("Use the app theme instead", () => { Change(() => layout.Theme = null); Build(); }).Help("follow-theme"));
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
                Snapshot();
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

    async Task<bool> Save()
    {
        if (layout.Validate() is [_, ..] errors) { await DisplayAlertAsync("Can't save yet", string.Join("\n", errors), "OK"); return false; }
        layout.Name = Title;
        MainPage.Store.Save(layout);
        saved = Json.Save(layout);
        await DisplayAlertAsync("Saved", "The keyboard picks it up next time it opens.", "OK");
        return true;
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

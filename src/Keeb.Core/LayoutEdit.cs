namespace Keeb.Core;

/// <summary>
/// The editing operations every layout editor needs (the phone app's and the web editor's), so both behave the same.
/// All mutate the layout in place; callers snapshot with Json.Save for undo.
/// </summary>
public static class LayoutEdit
{
    /// <summary>
    /// The smallest layout that, with <paramref name="baseName"/> as its base, loads as <paramref name="layout"/>: rows the
    /// same as the base's become null, layers the same are left out, and only accents, overrides, combos, chords and
    /// leaders the base lacks stay. Null when the layout can't be written that way (it drops a base row or layer).
    /// </summary>
    public static Layout? AsOverride(Layout layout, Layout baseLayout, string baseName)
    {
        var copy = Json.LoadLayout(Json.Save(layout));
        string J(Row r) => System.Text.Json.JsonSerializer.Serialize(r, KeebJsonContext.Default.Row);
        string JA(KeyAction a) => ActionSyntax.Format(a);
        List<Layer>? Diff(List<Layer> mine, List<Layer>? theirs)
        {
            var result = new List<Layer>();
            foreach (var b in theirs ?? []) if (!mine.Exists(l => l.Id == b.Id)) return null; // a dropped base layer
            foreach (var layer in mine)
            {
                if (theirs?.Find(l => l.Id == layer.Id) is not { } b) { result.Add(layer); continue; }
                if (layer.Rows.Count < b.Rows.Count) return null; // rows can't be removed by an override
                var rows = layer.Rows.Select((r, i) => i < b.Rows.Count && J(r) == J(b.Rows[i]) ? null! : r).ToList();
                while (rows.Count > 0 && rows[^1] is null) rows.RemoveAt(rows.Count - 1);
                if (rows.Count > 0) result.Add(new Layer { Id = layer.Id, Rows = rows });
            }
            return result;
        }
        if (Diff(copy.Layers, baseLayout.Layers) is not { } layers) return null;
        // Layer order comes from the base; new layers are added after, so a reordering can't be kept.
        if (!copy.Layers.Select(l => l.Id).Take(baseLayout.Layers.Count).SequenceEqual(baseLayout.Layers.Select(l => l.Id))) return null;
        List<Layer>? landscape = null;
        if (copy.Landscape is { } ls)
        {
            if (Diff(ls, baseLayout.Landscape) is not { } d) return null;
            landscape = d.Count > 0 ? d : null;
        }
        else if (baseLayout.Landscape is { Count: > 0 }) return null;
        bool Same<T>(List<T> a, List<T> b, Func<T, string> key) => a.Take(b.Count).Select(key).SequenceEqual(b.Select(key));
        string ComboKey(Combo c) => $"{string.Join(' ', c.Keys)}={JA(c.Action)}/{c.WindowMs}";
        string ChordKey(Chord c) => $"{string.Join(' ', c.Keys)}={JA(c.Action)}";
        string LeaderKey(LeaderSequence l) => $"{l.Sequence}={JA(l.Action)}";
        if (!Same(copy.Combos, baseLayout.Combos, ComboKey) || !Same(copy.Chords, baseLayout.Chords, ChordKey) || !Same(copy.Leaders, baseLayout.Leaders, LeaderKey)
            || baseLayout.Accents.Keys.Any(k => !copy.Accents.ContainsKey(k)) || baseLayout.Shifted.Keys.Any(k => !copy.Shifted.ContainsKey(k)))
            return null; // removed: an override only adds
        string? T(Theme? t) => t is null ? null : System.Text.Json.JsonSerializer.Serialize(t, KeebJsonContext.Default.Theme);
        // Fields an override can only set, not clear back to null.
        if (copy.Font is null && baseLayout.Font is not null || copy.Composer is null && baseLayout.Composer is not null || copy.Theme is null && baseLayout.Theme is not null
            || copy.KeyMargin is null && baseLayout.KeyMargin is not null || copy.KeyPadding is null && baseLayout.KeyPadding is not null
            || copy.LabelScale is null && baseLayout.LabelScale is not null
            || ActionSyntax.FormatZones(copy.FlickZones) != ActionSyntax.FormatZones(baseLayout.FlickZones)) // an override can't set these
            return null;
        return new Layout
        {
            Name = copy.Name, Language = copy.Language, Base = baseName,
            Font = copy.Font == baseLayout.Font ? null : copy.Font,
            Composer = copy.Composer == baseLayout.Composer ? null : copy.Composer,
            Theme = T(copy.Theme) == T(baseLayout.Theme) ? null : copy.Theme,
            KeyMargin = copy.KeyMargin == baseLayout.KeyMargin ? null : copy.KeyMargin,
            KeyPadding = copy.KeyPadding == baseLayout.KeyPadding ? null : copy.KeyPadding,
            LabelScale = copy.LabelScale,
            Accents = copy.Accents.Where(kv => baseLayout.Accents.GetValueOrDefault(kv.Key) != kv.Value).ToDictionary(),
            Shifted = copy.Shifted.Where(kv => baseLayout.Shifted.GetValueOrDefault(kv.Key) != kv.Value).ToDictionary(),
            Layers = layers, Landscape = landscape,
            Combos = [.. copy.Combos.Skip(baseLayout.Combos.Count)],
            Chords = [.. copy.Chords.Skip(baseLayout.Chords.Count)],
            Leaders = [.. copy.Leaders.Skip(baseLayout.Leaders.Count)],
        };
    }

    public static (Row Row, int Index)? Locate(Layer layer, Key key)
    {
        foreach (var row in layer.Rows)
            if (row.Keys.IndexOf(key) is var i and >= 0) return (row, i);
        return null;
    }

    /// <summary>Moves key before (or after) target, across rows too. No-op when either isn't in the layer.</summary>
    public static bool Move(Layer layer, Key key, Key target, bool after)
    {
        if (key == target || Locate(layer, key) is not var (from, i) || Locate(layer, target) is null) return false;
        from.Keys.RemoveAt(i);
        var (to, j) = Locate(layer, target)!.Value; // re-locate: removal may have shifted it
        to.Keys.Insert(after ? j + 1 : j, key);
        return true;
    }

    /// <summary>
    /// A key's width after dragging its right edge by <paramref name="dragUnits"/> key units from <paramref name="startWidth"/>,
    /// snapped to quarter units and kept between 0.25 and 20. Both editors' resize handles use it.
    /// </summary>
    public static float ResizeWidth(float startWidth, float dragUnits) => Math.Clamp(MathF.Round((startWidth + dragUnits) * 4) / 4, 0.25f, 20);

    /// <summary>Moves a key to the end of a row (dropping onto a row's empty space).</summary>
    public static bool MoveToRow(Layer layer, Key key, int row)
    {
        if (row < 0 || row >= layer.Rows.Count || Locate(layer, key) is not var (from, i)) return false;
        from.Keys.RemoveAt(i);
        layer.Rows[row].Keys.Add(key);
        return true;
    }

    public static Key InsertKey(Layer layer, Key beside, bool after, Key? key = null)
    {
        key ??= Key.Plain("?");
        var (row, i) = Locate(layer, beside) ?? throw new ArgumentException("key is not in this layer");
        row.Keys.Insert(after ? i + 1 : i, key);
        return key;
    }

    public static Key Duplicate(Layer layer, Key key) =>
        InsertKey(layer, key, after: true, Json.LoadLayout(Json.Save(new Layout { Layers = [new() { Rows = [new() { Keys = [key] }] }] })).Layers[0].Rows[0].Keys[0]);

    public static void DeleteKey(Layer layer, Key key)
    {
        if (Locate(layer, key) is var (row, i)) row.Keys.RemoveAt(i);
    }

    public static Row InsertRow(Layer layer, int index, Row? row = null)
    {
        row ??= new Row { Keys = [Key.Plain("?")] };
        layer.Rows.Insert(Math.Clamp(index, 0, layer.Rows.Count), row);
        return row;
    }

    public static Layer AddLayer(Layout layout, string id)
    {
        if (layout.Find(id) is not null) throw new ArgumentException($"layer '{id}' already exists");
        var back = new Key { Label = "ABC", Width = 1.5f, Tap = new LayerAction(LayerMode.TO, layout.Layers.Count > 0 ? layout.Layers[0].Id : id) };
        var layer = new Layer { Id = id, Rows = [new Row { Keys = [Key.Plain("?"), back] }] };
        layout.Layers.Add(layer);
        return layer;
    }

    /// <summary>Gives a layer its own landscape version, starting as a copy of its portrait rows. Returns the existing one if any.</summary>
    public static Layer AddLandscape(Layout layout, string id)
    {
        if (layout.Landscape?.Find(l => l.Id == id) is { } existing) return existing;
        var portrait = layout.Find(id) ?? throw new ArgumentException($"no layer '{id}'");
        var copy = Json.LoadLayout(Json.Save(new Layout { Layers = [portrait] })).Layers[0]; // deep copy
        (layout.Landscape ??= []).Add(copy);
        return copy;
    }

    /// <summary>Drops a layer's landscape version, so landscape shows the portrait rows again.</summary>
    public static void RemoveLandscape(Layout layout, string id)
    {
        layout.Landscape?.RemoveAll(l => l.Id == id);
        if (layout.Landscape is []) layout.Landscape = null;
    }

    /// <summary>Deletes a layer (never the base one) and turns every action that pointed at it into None.</summary>
    public static void DeleteLayer(Layout layout, string id)
    {
        if (layout.Layers.Count == 0 || layout.Layers[0].Id == id) throw new ArgumentException("the base layer can't be deleted");
        layout.Layers.RemoveAll(l => l.Id == id);
        layout.Landscape?.RemoveAll(l => l.Id == id);
        MapActions(layout, a => a is LayerAction l && l.Target == id ? new NoneAction() : a);
    }

    /// <summary>Renames a layer and every MO/TG/TO/OSL reference to it.</summary>
    public static void RenameLayer(Layout layout, string from, string to)
    {
        if (from == to) return;
        if (layout.Find(to) is not null) throw new ArgumentException($"layer '{to}' already exists");
        (layout.Find(from) ?? throw new ArgumentException($"no layer '{from}'")).Id = to;
        if (layout.Landscape?.Find(l => l.Id == from) is { } land) land.Id = to;
        MapActions(layout, a => a is LayerAction l && l.Target == from ? l with { Target = to } : a);
    }

    /// <summary>Rewrites every action in the layout: taps, long-press lists, flicks, circles, behaviors, macros, combos, leaders.</summary>
    public static void MapActions(Layout layout, Func<KeyAction, KeyAction> f)
    {
        KeyAction M(KeyAction a) => f(a is MacroAction m ? m with { Actions = [.. m.Actions.Select(M)] } : a);
        foreach (var key in layout.AllLayers.SelectMany(l => l.Rows).SelectMany(r => r.Keys))
        {
            key.Tap = M(key.Tap);
            key.LongPress = [.. key.LongPress.Select(M)];
            foreach (var flicks in new[] { key.Flick, key.FlickBack, key.LongFlick })
                foreach (var dir in flicks.Keys.ToList()) flicks[dir] = M(flicks[dir]);
            if (key.Circle is { } c) key.Circle = M(c);
            key.Behavior = key.Behavior switch
            {
                ModTap mt => mt with { Hold = M(mt.Hold) },
                TapDance td => td with { Actions = [.. td.Actions.Select(M)] },
                var b => b,
            };
        }
        for (int i = 0; i < layout.Combos.Count; i++) layout.Combos[i] = layout.Combos[i] with { Action = M(layout.Combos[i].Action) };
        for (int i = 0; i < layout.Chords.Count; i++) layout.Chords[i] = layout.Chords[i] with { Action = M(layout.Chords[i].Action) };
        for (int i = 0; i < layout.Leaders.Count; i++) layout.Leaders[i] = layout.Leaders[i] with { Action = M(layout.Leaders[i].Action) };
    }
}

/// <summary>A VIA-style keycode palette: every action an editor can offer, grouped. Layer actions depend on the layout.</summary>
public static class Keycodes
{
    public static IReadOnlyList<(string Group, IReadOnlyList<KeyAction> Actions)> For(Layout layout)
    {
        var basic = new List<KeyAction>();
        basic.AddRange("abcdefghijklmnopqrstuvwxyz0123456789".Select(c => (KeyAction)new TextAction(c.ToString())));
        basic.AddRange(".,?!'\"-_:;/@#$%&*()+=<>[]{}\\|~`^".Select(c => (KeyAction)new TextAction(c.ToString())));
        basic.AddRange([new SpaceAction(), new EnterAction(), new BackspaceAction(), new ShiftAction(), new CapsLockAction()]);
        var keys = Enum.GetValues<KeyCode>().Select(k => (KeyAction)new KeyCodeAction(k)).ToList();
        var layers = layout.Layers.SelectMany(l => Enum.GetValues<LayerMode>().Select(m => (KeyAction)new LayerAction(m, l.Id)))
            .Append(new NextLayoutAction()).ToList();
        Util[] editing = [Util.Cut, Util.Copy, Util.Paste, Util.PastePlain, Util.Clipboard, Util.SelectAll, Util.Undo, Util.Redo, Util.Find,
            Util.WordLeft, Util.WordRight, Util.DeleteWord, Util.DeleteWordForward, Util.CapsWord, Util.ToggleCase];
        Util[] media = [Util.MediaPlayPause, Util.MediaPrevious, Util.MediaNext, Util.VolumeDown, Util.VolumeMute, Util.VolumeUp];
        Util[] system = [Util.Repeat, Util.MacroRecord, Util.MacroPlay, Util.Incognito, Util.OneHanded, Util.EmojiSearch, Util.Gifs, Util.HideKeyboard, Util.SwitchKeyboard, Util.OpenSettings];
        var special = new List<KeyAction> { new ModifierAction(Mods.Ctrl), new ModifierAction(Mods.Alt), new ModifierAction(Mods.Meta),
            new UnicodeHexAction(), new LeaderAction(), new ConvertAction(), new KanaCycleAction(), new NoneAction() };
        special.AddRange(Enum.GetValues<Feature>().Select(f => (KeyAction)new ToggleFeatureAction(f)));
        return
        [
            ("Basic", basic), ("Keys", keys), ("Layers", layers),
            ("Editing", [.. editing.Select(u => (KeyAction)new UtilAction(u))]),
            ("Media", [.. media.Select(u => (KeyAction)new UtilAction(u))]),
            ("System", [.. system.Select(u => (KeyAction)new UtilAction(u))]),
            ("Special", special),
        ];
    }
}

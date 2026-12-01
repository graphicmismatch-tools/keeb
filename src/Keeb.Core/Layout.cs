using System.Text.Json;
using System.Text.Json.Serialization;

namespace Keeb.Core;

// Everything a keyboard is lives in this data model; the editor mutates it and Json.cs (de)serializes it.

public sealed class Layout
{
    public string Name { get; set; } = "";
    /// <summary>BCP-47 tag. Drives casing, the dictionary, and no-space autocorrect rules.</summary>
    public string Language { get; set; } = "en";
    public string? Font { get; set; }
    /// <summary>"hangul", "compose", "translit:itrans-hi", "multitap", "t9", "morse", "hex". See IComposer.Create.</summary>
    public string? Composer { get; set; }
    /// <summary>
    /// Inherit from another layout by name: its layers, theme, font, composer, key margin/padding and accents, overridden by this one.
    /// A layer with the same id replaces rows by index; a null row keeps the base row. Resolved (and cleared) on load.
    /// </summary>
    public string? Base { get; set; }
    /// <summary>This layout's own colors. Null (the norm) means the theme chosen in Settings; see Themes.Resolve.</summary>
    public Theme? Theme { get; set; }
    /// <summary>Long-press alternatives for text keys: "e": "èéêëē". They come after the key's own LongPress, if it has one.</summary>
    public Dictionary<string, string> Accents { get; set; } = [];
    /// <summary>
    /// QMK key overrides: what a text key types with Shift or caps instead of its capital, e.g. "," → ";". The key shows it
    /// while shifted.
    /// </summary>
    public Dictionary<string, string> Shifted { get; set; } = [];
    /// <summary>Layers[0] is the base layer.</summary>
    public List<Layer> Layers { get; set; } = [];
    /// <summary>
    /// Optional landscape versions of layers, matched by id: in landscape a layer listed here replaces the one in Layers.
    /// Layers without one keep their portrait rows. Layer switching still goes by Layers; only the rows differ.
    /// </summary>
    public List<Layer>? Landscape { get; set; }
    public List<Combo> Combos { get; set; } = [];
    public List<LeaderSequence> Leaders { get; set; } = [];
    /// <summary>Chorded typing (braille, ASETNIOP-style): see <see cref="Chord"/>.</summary>
    public List<Chord> Chords { get; set; } = [];
    /// <summary>Angle range of each flick direction for every key (a key's own FlickZones win). Null = eight 45° sectors.</summary>
    public Dictionary<FlickDir, FlickZone>? FlickZones { get; set; }
    /// <summary>Space around each key's face, in dp, for every key (a key's own Margin wins). Null = Settings.KeyMargin.</summary>
    public float? KeyMargin { get; set; }
    /// <summary>Space inside each key's face around its label and hints, in dp (a key's own Padding wins). Null = Settings.KeyPadding.</summary>
    public float? KeyPadding { get; set; }

    /// <summary>Label sizes for every key (a key's own LabelScale wins, part by part). Null = Settings.LabelScale.</summary>
    public LabelScale? LabelScale { get; set; }

    /// <summary>One part of the key's label scale: its own, else this layout's, else the app-wide one, else 1.</summary>
    public float ScaleFor(Key key, LabelScale? app, Func<LabelScale, float?> part) =>
        (key.LabelScale is { } k ? part(k) : null) ?? (LabelScale is { } l ? part(l) : null) ?? (app is { } a ? part(a) : null) ?? 1;

    /// <summary>The key's margin: its own, else this layout's, else the app-wide one.</summary>
    public float MarginFor(Key key, float fallback) => key.Margin ?? KeyMargin ?? fallback;
    /// <summary>The key's padding: its own, else this layout's, else the app-wide one.</summary>
    public float PaddingFor(Key key, float fallback) => key.Padding ?? KeyPadding ?? fallback;

    public Layer? Find(string id) => Layers.Find(l => l.Id == id);

    /// <summary>The layer to show: its landscape version when there is one and the keyboard is landscape.</summary>
    public Layer? Find(string id, bool landscape) => landscape && Landscape?.Find(l => l.Id == id) is { } l ? l : Find(id);

    /// <summary>Layers plus their landscape versions: everything that holds keys.</summary>
    [JsonIgnore] public IEnumerable<Layer> AllLayers => Landscape is null ? Layers : Layers.Concat(Landscape);

    /// <summary>Names a chord or combo can use (Key.Name): keys with an Id, and text keys, across all layers.</summary>
    [JsonIgnore] public IEnumerable<string> KeyNames =>
        AllLayers.SelectMany(l => l.Rows).SelectMany(r => r.Keys).Where(k => k.Id is not null || k.Tap is TextAction).Select(k => k.Name).Distinct();

    /// <summary>
    /// The key's long-press list, then its accents from <see cref="Accents"/>: a Gboard-style "3" on the e key comes first,
    /// and each language's own accents (Polish "ę") follow, even where the key itself is inherited from qwerty.
    /// </summary>
    public List<KeyAction> LongPressFor(Key key)
    {
        if (key.Tap is not TextAction t || !Accents.TryGetValue(t.Text, out var alts)) return key.LongPress;
        var accents = Words.Graphemes(alts).Select(g => (KeyAction)new TextAction(g)).Where(a => !key.LongPress.Contains(a));
        return [.. key.LongPress, .. accents];
    }

    /// <summary>Every action anywhere in the layout, nested ones included (long-press, flick, macro, behaviors, combos).</summary>
    public IEnumerable<KeyAction> AllActions()
    {
        var roots = AllLayers.SelectMany(l => l.Rows).SelectMany(r => r.Keys).SelectMany(k =>
            new[] { k.Tap }.Concat(k.LongPress).Concat(k.Flick.Values).Concat(k.FlickBack.Values).Concat(k.LongFlick.Values)
            .Concat(k.Circle is null ? [] : [k.Circle]).Concat(k.Behavior switch
            {
                ModTap m => [m.Hold],
                TapDance t => t.Actions,
                _ => [],
            }))
            .Concat(Combos.Select(c => c.Action)).Concat(Leaders.Select(l => l.Action)).Concat(Chords.Select(c => c.Action))
            .Concat(AllLayers.SelectMany(l => l.Rows).SelectMany(r => r.Keys).SelectMany(LongPressFor));
        return roots.SelectMany(Flatten);
        static IEnumerable<KeyAction> Flatten(KeyAction a) =>
            a is MacroAction m ? m.Actions.SelectMany(Flatten).Prepend(a) : [a];
    }

    /// <summary>Human-readable problems; empty means the layout is usable.</summary>
    public List<string> Validate()
    {
        var errors = new List<string>();
        if (Layers.Count == 0) errors.Add("no layers");
        foreach (var dup in Layers.GroupBy(l => l.Id).Where(g => g.Count() > 1)) errors.Add($"duplicate layer '{dup.Key}'");
        foreach (var dup in (Landscape ?? []).GroupBy(l => l.Id).Where(g => g.Count() > 1)) errors.Add($"duplicate landscape layer '{dup.Key}'");
        foreach (var l in Landscape ?? []) if (Find(l.Id) is null) errors.Add($"landscape layer '{l.Id}' has no portrait layer");
        foreach (var a in AllActions().OfType<LayerAction>())
            if (Find(a.Target) is null) errors.Add($"layer target '{a.Target}' does not exist");
        var names = AllLayers.SelectMany(l => l.Rows).SelectMany(r => r.Keys).Select(k => k.Name).ToHashSet();
        foreach (var k in Chords.SelectMany(c => c.Keys).Distinct().Where(k => !names.Contains(k)))
            errors.Add($"chord key '{k}' is not on any layer (give a key that id)");
        foreach (var dup in Chords.GroupBy(c => string.Join(' ', c.Keys.Order())).Where(g => g.Count() > 1))
            errors.Add($"chord '{dup.Key}' is listed twice");
        return errors;
    }
}

public sealed class Layer
{
    public string Id { get; set; } = "base";
    /// <summary>In JSON a row may also be a string, one plain text key per grapheme: "qwertyuiop".</summary>
    [JsonConverter(typeof(RowListConverter))]
    public List<Row> Rows { get; set; } = [];
    /// <summary>Rows that scroll under a fixed window, like the emoji pages' grid. Runtime only, never saved.</summary>
    [JsonIgnore] public ScrollArea? Scroll { get; set; }
}

/// <summary>
/// Rows From..From+Count-1 of a layer scroll: they show through a window Visible rows tall (in Row.Height units), and a
/// finger dragged up or down on them scrolls them. Sections are where each part starts, in row units from From, and
/// the tab key that jumps to it (Key.ScrollTo) and is highlighted while that part is at the top.
/// </summary>
public sealed record ScrollArea(int From, int Count, float Visible, IReadOnlyList<(float At, Key Tab)> Sections)
{
    public bool Contains(int row) => row >= From && row < From + Count;
}

public sealed class Row
{
    /// <summary>Relative weight; rows share the keyboard height in proportion.</summary>
    public float Height { get; set; } = 1;
    /// <summary>In JSON, string items expand to one plain text key per grapheme and mix with key objects.</summary>
    [JsonConverter(typeof(KeyListConverter))]
    public List<Key> Keys { get; set; } = [];
}

public sealed class Key
{
    /// <summary>Optional name for combos/leader; falls back to Label, then the tap text.</summary>
    public string? Id { get; set; }
    /// <summary>Relative width in key units. A key with no label and a None tap is a spacer.</summary>
    public float Width { get; set; } = 1;
    public string? Label { get; set; }
    public KeyAction Tap { get; set; } = new NoneAction();
    public List<KeyAction> LongPress { get; set; } = [];
    /// <summary>MessagEase-style: 8 directions plus Return (out and back in any direction).</summary>
    public Dictionary<FlickDir, KeyAction> Flick { get; set; } = [];
    /// <summary>Out in a direction and back to the start: capitals in the flick layouts. Falls back to Flick[Return], then Flick.</summary>
    public Dictionary<FlickDir, KeyAction> FlickBack { get; set; } = [];
    /// <summary>A flick well past the key (Gestures.LongFlickDistance). Directions without one flick normally.</summary>
    public Dictionary<FlickDir, KeyAction> LongFlick { get; set; } = [];
    /// <summary>Drawing a loop on the key (MessagEase: the capital of its letter). Null = a circle is a tap.</summary>
    public KeyAction? Circle { get; set; }
    public bool Swipeable { get; set; }
    public KeyBehavior? Behavior { get; set; }
    /// <summary>Per-key flick angle ranges; overrides Layout.FlickZones.</summary>
    public Dictionary<FlickDir, FlickZone>? FlickZones { get; set; }
    /// <summary>Space around this key's face in dp; overrides Layout.KeyMargin. Drawing only: the touch area is the whole cell.</summary>
    public float? Margin { get; set; }
    /// <summary>Space inside this key's face around its label in dp; overrides Layout.KeyPadding.</summary>
    public float? Padding { get; set; }
    /// <summary>This key's label sizes; overrides Layout.LabelScale part by part.</summary>
    public LabelScale? LabelScale { get; set; }

    [JsonIgnore] public string Name => Id ?? Label ?? (Tap as TextAction)?.Text ?? Tap.GetType().Name;
    /// <summary>Drawn as selected (an accent bar), like the open tab of the emoji pages. Set at runtime only, never saved.</summary>
    [JsonIgnore] public bool Highlight { get; set; }
    /// <summary>A Material Symbols icon to draw instead of the label (the label is still what TalkBack says). Runtime only.</summary>
    [JsonIgnore] public string? IconName { get; set; }
    /// <summary>No key background until pressed, like Gboard's emoji grid and tabs. Runtime only.</summary>
    [JsonIgnore] public bool Flat { get; set; }
    /// <summary>On a layer with a ScrollArea: tapping scrolls to this section (an emoji category tab). Runtime only.</summary>
    [JsonIgnore] public int? ScrollTo { get; set; }
    /// <summary>What a flick-type gesture types: the specific binding, else the fallbacks documented on each field.</summary>
    public KeyAction Resolve(GestureKind kind, FlickDir dir) => kind switch
    {
        GestureKind.Flick => Flick.GetValueOrDefault(dir) ?? Tap,
        GestureKind.ReturnFlick => FlickBack.GetValueOrDefault(dir) ?? Flick.GetValueOrDefault(FlickDir.Return) ?? Flick.GetValueOrDefault(dir) ?? Tap,
        GestureKind.LongFlick => LongFlick.GetValueOrDefault(dir) ?? Flick.GetValueOrDefault(dir) ?? Tap,
        GestureKind.Circle => Circle ?? Tap,
        _ => Tap,
    };

    [JsonIgnore] public bool HasFlicks => Flick.Count > 0 || FlickBack.Count > 0 || LongFlick.Count > 0 || Circle is not null;
    [JsonIgnore] public bool IsSpacer => Label is null && Tap is NoneAction && !HasFlicks;

    /// <summary>What a shorthand string expands to: a text key, swipeable when it's a letter.</summary>
    public static Key Plain(string grapheme) => new() { Tap = new TextAction(grapheme), Swipeable = grapheme.All(Words.IsWordChar) };

    [JsonIgnore] internal bool IsPlain => Tap is TextAction t && Id is null && Label is null && Width == 1 && LongPress.Count == 0 && FlickZones is null
        && Margin is null && Padding is null && LabelScale is null
        && !HasFlicks && Behavior is null && Words.Graphemes(t.Text).Count == 1 && Swipeable == t.Text.All(Words.IsWordChar);
}

public enum FlickDir { N, NE, E, SE, S, SW, W, NW, Return }

/// <summary>
/// Degrees counter-clockwise from east (0 = E, 90 = N, 180 = W, 270 = S), From → To going counter-clockwise,
/// so {From: 315, To: 45} is the 90° wedge around east; From == To is the whole circle. An angle in no zone is
/// not a flick (the key taps). When zones overlap, the first matching direction in N, NE, E … order wins.
/// </summary>
public sealed record FlickZone(float From, float To)
{
    public bool Contains(float deg)
    {
        float span = Norm(To - From), off = Norm(deg - From);
        return span == 0 ? true : off <= span;
    }
    public static float Norm(float deg) => ((deg % 360) + 360) % 360;
}

/// <summary>
/// Size multipliers for the text and icons drawn on keys; 1 is the normal size, which already scales with the key.
/// Null parts inherit (key → layout → Settings → 1).
/// </summary>
public sealed class LabelScale
{
    /// <summary>The main legend or icon.</summary>
    public float? Label { get; set; }
    /// <summary>The small flick characters around the legend.</summary>
    public float? Flick { get; set; }
    /// <summary>The long-press hint in the corner.</summary>
    public float? Hint { get; set; }
    /// <summary>The long-press popup's choices.</summary>
    public float? Popup { get; set; }
    /// <summary>The key preview.</summary>
    public float? Preview { get; set; }

    [JsonIgnore] public bool IsEmpty => Label is null && Flick is null && Hint is null && Popup is null && Preview is null;

    public const float Min = 0.3f, Max = 3;

    /// <summary>The parts by name, for settings screens and editors.</summary>
    public static readonly (string Name, Func<LabelScale, float?> Get, Action<LabelScale, float?> Set)[] Parts =
    [
        ("Label", s => s.Label, (s, v) => s.Label = v),
        ("Flick", s => s.Flick, (s, v) => s.Flick = v),
        ("Hint", s => s.Hint, (s, v) => s.Hint = v),
        ("Popup", s => s.Popup, (s, v) => s.Popup = v),
        ("Preview", s => s.Preview, (s, v) => s.Preview = v),
    ];
}

/// <summary>Colors as "#RRGGBB" or "#AARRGGBB".</summary>
public sealed class Theme
{
    // Defaults are the "dark" preset (Themes.Dark).
    public string Background { get; set; } = "#FF121316";
    public string Key { get; set; } = "#FF2B2D33";
    public string ModKey { get; set; } = "#FF1F2126";
    public string KeyPressed { get; set; } = "#FF4A4E57";
    public string Text { get; set; } = "#FFF5F6F7";
    public string HintText { get; set; } = "#FFB9BDC6";
    public string Accent { get; set; } = "#FF8AB4F8";
    /// <summary>Text and icons drawn on Accent (the selected popup cell).</summary>
    public string OnAccent { get; set; } = "#FF0B1B33";
    public string Popup { get; set; } = "#FF3A3D45";

    public Theme Clone() => (Theme)MemberwiseClone();
}

// ---- Actions: what a key does. Polymorphic JSON with a "type" discriminator. ----

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(TextAction), "text")]
[JsonDerivedType(typeof(KeyCodeAction), "keycode")]
[JsonDerivedType(typeof(ShiftAction), "shift")]
[JsonDerivedType(typeof(CapsLockAction), "capslock")]
[JsonDerivedType(typeof(BackspaceAction), "backspace")]
[JsonDerivedType(typeof(EnterAction), "enter")]
[JsonDerivedType(typeof(SpaceAction), "space")]
[JsonDerivedType(typeof(LayerAction), "layer")]
[JsonDerivedType(typeof(NextLayoutAction), "nextLayout")]
[JsonDerivedType(typeof(ToggleFeatureAction), "toggleFeature")]
[JsonDerivedType(typeof(ModifierAction), "modifier")]
[JsonDerivedType(typeof(MacroAction), "macro")]
[JsonDerivedType(typeof(UnicodeHexAction), "unicodeHex")]
[JsonDerivedType(typeof(LeaderAction), "leader")]
[JsonDerivedType(typeof(ConvertAction), "convert")]
[JsonDerivedType(typeof(KanaCycleAction), "kanaCycle")]
[JsonDerivedType(typeof(UtilAction), "util")]
[JsonDerivedType(typeof(NoneAction), "none")]
public abstract record KeyAction;

public sealed record TextAction(string Text) : KeyAction;
public sealed record KeyCodeAction(KeyCode Code) : KeyAction;
public sealed record ShiftAction : KeyAction;
public sealed record CapsLockAction : KeyAction;
public sealed record BackspaceAction : KeyAction;
public sealed record EnterAction : KeyAction;
public sealed record SpaceAction : KeyAction;
public sealed record LayerAction(LayerMode Mode, string Target) : KeyAction;
public sealed record NextLayoutAction : KeyAction;
public sealed record ToggleFeatureAction(Feature Feature) : KeyAction;
/// <summary>One-shot (sticky) modifier: applies to the next key.</summary>
public sealed record ModifierAction(Mods Modifier) : KeyAction;
public sealed record MacroAction(List<KeyAction> Actions) : KeyAction;
/// <summary>Toggles hex entry: type hex digits, then space/enter or this key again to commit the code point.</summary>
public sealed record UnicodeHexAction : KeyAction;
/// <summary>Starts a leader sequence (see Layout.Leaders).</summary>
public sealed record LeaderAction : KeyAction;
/// <summary>Conversion composers (kana→kanji, pinyin): start converting, or cycle the current candidate.</summary>
public sealed record ConvertAction : KeyAction;
/// <summary>The ゛゜小 key: か→が, は→ば→ぱ, つ→っ→づ on the last kana typed.</summary>
public sealed record KanaCycleAction : KeyAction;
public sealed record NoneAction : KeyAction;
/// <summary>Editing, media and keyboard utilities, after QMK's KC_CUT/KC_COPY/KC_PSTE/KC_UNDO, CW_TOGG, QK_REP, DM_REC1, KC_MPLY….</summary>
public sealed record UtilAction(Util Util) : KeyAction;

public enum Util
{
    // Editing (QMK KC_CUT, KC_COPY, KC_PSTE, KC_UNDO, KC_AGIN, KC_FIND)
    Cut, Copy, Paste, PastePlain, SelectAll, Undo, Redo, Find,
    // Word-wise movement and deletion (Ctrl+arrows, Ctrl+Backspace/Delete)
    WordLeft, WordRight, DeleteWord, DeleteWordForward,
    // Text (QMK Caps Word, and a case cycler for the selection: lower → UPPER → Title)
    CapsWord, ToggleCase,
    // QMK Repeat Key (QK_REP) and dynamic macros (DM_REC1 / DM_PLY1)
    Repeat, MacroRecord, MacroPlay,
    // Media (KC_MPLY, KC_MNXT, KC_MPRV, KC_VOLU, KC_VOLD, KC_MUTE)
    MediaPlayPause, MediaNext, MediaPrevious, VolumeUp, VolumeDown, VolumeMute,
    // The keyboard itself
    HideKeyboard, SwitchKeyboard, OpenSettings,
    // The clipboard panel: pinned and recent copies as tiles, like Gboard's
    Clipboard,
    // No learning and no clipboard history until toggled off
    Incognito,
    // Cycle Settings.OneHanded: off → left → right
    OneHanded,
    // Search emoji by name: the letters type into the search, the strip shows what matches
    EmojiSearch,
    // The GIF panel (your own GIFs, and online search when it's turned on)
    Gifs,
}

/// <summary>QMK semantics. MO: active while held. TG: toggle. TO: switch, clearing the stack. OSL: for the next key only.</summary>
public enum LayerMode { MO, TG, TO, OSL }

[Flags] public enum Mods { None = 0, Ctrl = 1, Alt = 2, Meta = 4 }

public enum KeyCode
{
    Left, Right, Up, Down, Home, End, PageUp, PageDown, Tab, Esc, Delete, Insert,
    F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,
}

// ---- Row shorthand: "qwertyuiop" in JSON is ten plain text keys. Written back compactly. ----

sealed class RowListConverter : JsonConverter<List<Row>>
{
    public override List<Row> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var rows = new List<Row>();
        if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("rows must be an array");
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            rows.Add(reader.TokenType switch
            {
                JsonTokenType.String => new Row { Keys = KeyListConverter.Expand(reader.GetString()!) },
                JsonTokenType.Null => null!, // "keep the base row"; resolved by Json.LoadLayout
                _ => JsonSerializer.Deserialize(ref reader, KeebJsonContext.Default.Row)!,
            });
        return rows;
    }

    public override void Write(Utf8JsonWriter writer, List<Row> rows, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var row in rows)
        {
            if (row is null) writer.WriteNullValue();
            else if (row.Height == 1 && row.Keys.Count > 0 && KeyListConverter.Compact(row.Keys) is [string s]) writer.WriteStringValue(s);
            else JsonSerializer.Serialize(writer, row, KeebJsonContext.Default.Row);
        }
        writer.WriteEndArray();
    }
}

sealed class KeyListConverter : JsonConverter<List<Key>>
{
    public static List<Key> Expand(string s) => [.. Words.Graphemes(s).Select(Key.Plain)];

    /// <summary>Runs of plain keys become strings, split wherever joining would merge graphemes (a lone virama key).</summary>
    public static List<object> Compact(List<Key> keys)
    {
        var items = new List<object>();
        foreach (var k in keys)
        {
            if (k.IsPlain && k.Tap is TextAction t && items is [.., string run] && Words.Graphemes(run + t.Text).Count == Words.Graphemes(run).Count + 1)
                items[^1] = run + t.Text;
            else items.Add(k.IsPlain ? ((TextAction)k.Tap).Text : k);
        }
        return items;
    }

    public override List<Key> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var keys = new List<Key>();
        if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("keys must be an array");
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            if (reader.TokenType == JsonTokenType.String) keys.AddRange(Expand(reader.GetString()!));
            else keys.Add(JsonSerializer.Deserialize(ref reader, KeebJsonContext.Default.Key)!);
        return keys;
    }

    public override void Write(Utf8JsonWriter writer, List<Key> keys, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var item in Compact(keys))
            if (item is string s) writer.WriteStringValue(s);
            else JsonSerializer.Serialize(writer, (Key)item, KeebJsonContext.Default.Key);
        writer.WriteEndArray();
    }
}

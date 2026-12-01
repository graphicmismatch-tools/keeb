namespace Keeb.Core;

/// <summary>
/// Short explanations of every layout-editor feature, shown when a control is long-pressed (the phone's editor) or held
/// down (the web editor), so both say the same thing. A sentence or two each: what it does, and the one example that
/// makes it click. <see cref="Get"/> throws for an unknown id, so a typo shows up the first time the page draws.
/// </summary>
public static class Help
{
    public sealed record Topic(string Title, string Text);

    static readonly Dictionary<string, Topic> topics = new()
    {
        // ---- Getting around ----
        ["intro"] = new("Editing a layout", "Tap a key to edit it, drag it to move it, and drag its right edge to make it wider. Long-press anything in the editor to see what it does."),
        ["preview"] = new("Preview", "The layer you're editing, drawn the way the keyboard draws it. Tap a key to select it; drag a key onto another to move it there."),
        ["drag"] = new("Moving keys", "Drag a key and drop it on the left or right half of another key to put it before or after that one, in any row."),
        ["resize"] = new("Width handle", "Drag the bar on the selected key's right edge to change its width. It snaps to quarter keys."),
        ["undo"] = new("Undo", "Takes back the last change. Every edit can be undone."),
        ["redo"] = new("Redo", "Puts back a change you undid."),
        ["save"] = new("Save", "Saves the layout. The keyboard uses it the next time it opens."),
        ["json"] = new("JSON", "The whole layout as text, keeb's file format. Edit it directly for anything the editor doesn't show; Apply checks it first."),
        ["layer"] = new("Layer", "A layout has layers: the letters, symbols, numbers… Keys switch between them. This picks the one you're editing."),
        ["orientation"] = new("Portrait / landscape", "A layer can have different keys in landscape, where the keyboard is wider. Pick Landscape to see or edit them."),
        ["landscape-make"] = new("Landscape keys", "Gives this layer its own keys in landscape, starting as a copy of the portrait ones. Until then it uses the portrait keys."),
        ["landscape-drop"] = new("Use portrait keys", "Removes this layer's landscape keys, so landscape shows the portrait ones again."),

        // ---- The key ----
        ["actions"] = new("Actions", "What a key does. Plain text types itself (a, é, :-)). Special ones start with @: @shift, @enter, @mo:nav (a layer while held), @copy, @macro:h|i|@enter. Use Choose… to pick one instead of typing it."),
        ["pick"] = new("Choose an action", "Pick what the key does from a list, grouped like a keyboard configurator: letters, keys, layers, editing, media, system, special."),
        ["tap"] = new("Tap", "What the key does when tapped. Plain text types itself; anything starting with @ is special (@shift, @mo:symbols, @paste)."),
        ["label"] = new("Label", "The text drawn on the key. Leave it blank to show what the tap does (an icon for special keys)."),
        ["width"] = new("Width", "How wide the key is, in keys: 1 is a letter key, 1.5 a shift key, 5 a space bar."),
        ["row-height"] = new("Row height", "How tall this row is compared with the others: 1 is normal, 0.8 a slim number row."),
        ["long-press"] = new("Long-press", "Choices shown when the key is held: accents, symbols, anything. Separate them with spaces: é è ê @copy."),
        ["flick"] = new("Flicks", "Slide from the key in a direction to type something else, like flick keyboards: up for a digit, left for a symbol. The middle box is out and back: slide away and return."),
        ["circle"] = new("Circle", "Draw a small loop on the key to do this (for example a capital letter). Blank: a loop is a tap."),
        ["flick-back"] = new("Out and back, per direction", "Slide one way and back again to do something different for each direction. Written N=U E=B; blank uses the middle box."),
        ["long-flick"] = new("Long flick", "A flick past the long-flick distance does this instead of the normal flick. Written N=1 E=2."),
        ["key-flick-angles"] = new("Flick angles for this key", "Which angles count as each direction on this key, in degrees (0 = right, counter-clockwise): N=60-120 leaves gaps that do nothing. Blank uses the layout's."),
        ["key-margin"] = new("Margin", "Empty space around this key, in dp. Blank uses the layout's or the app's setting."),
        ["key-padding"] = new("Padding", "Space inside this key between its edge and its label, in dp. Blank uses the layout's."),
        ["key-label-sizes"] = new("Label sizes", "How big this key's label, flick hints, long-press hint, popup and preview are, × normal. Blank uses the layout's."),
        ["scale-label"] = new("Label size", "How big the key's main label or icon is, × normal: 1.2 is a fifth bigger. Blank inherits."),
        ["scale-flick"] = new("Flick hint size", "How big the small flick labels around the key's edge are, × normal."),
        ["scale-hint"] = new("Long-press hint size", "How big the small corner hint (the first long-press choice) is, × normal."),
        ["scale-popup"] = new("Popup size", "How big the long-press choices are in their popup, × normal."),
        ["scale-preview"] = new("Preview size", "How big the letter shown above your finger is, × normal."),
        ["behavior"] = new("Hold behavior", "Something different when the key is held, QMK style: @modtap:@mo:nav:200 is a layer while held and a tap otherwise; @dance:a|b|c types a, b or c for one, two or three taps."),
        ["id"] = new("Id", "A name for the key, used by combos, chords and leader sequences. Optional: keys are otherwise named by their label or text."),
        ["swipeable"] = new("Swipeable", "Whether swipe typing can start and pass through this key. On for letters, off for most others."),
        ["key-before"] = new("Add a key before", "Inserts a new key to the left of this one."),
        ["key-after"] = new("Add a key after", "Inserts a new key to the right of this one."),
        ["duplicate"] = new("Duplicate", "Copies this key, with everything it does, right after it."),
        ["delete-key"] = new("Delete key", "Removes this key from the row."),
        ["row-above"] = new("Add a row above", "Inserts a row above this key's row, starting with one key."),
        ["row-below"] = new("Add a row below", "Inserts a row below this key's row, starting with one key."),
        ["delete-row"] = new("Delete row", "Removes this key's whole row."),
        ["add-row"] = new("Add a row", "Adds a row at the bottom of the layer, starting with one key."),
        ["section-basics"] = new("Basics", "What the key types, how it's labeled, and its size."),
        ["section-gestures"] = new("Gestures", "Flicks, circles and long flicks: what sliding on the key does."),
        ["section-look"] = new("Look", "Spacing and label sizes for this key alone."),
        ["section-advanced"] = new("Advanced", "Hold behaviors, the key's id for combos and chords, and swipe typing."),
        ["section-edit"] = new("Keys and rows", "Add, copy and remove keys and rows."),

        // ---- The palette ----
        ["palette"] = new("Palette", "Every action, grouped. Select a key, click into the field to fill (or pick it under Assign to), then click an action."),
        ["assign-to"] = new("Assign to", "Where a palette click goes on the selected key: its tap, its long-press list, its hold, its circle or one flick direction. Clicking into a field picks it too."),
        ["custom-action"] = new("Type an action", "Anything the palette doesn't list: a word, an emoji, @macro:h|i|@enter, @key:F5. Enter assigns it."),

        // ---- The layout ----
        ["layout-section"] = new("Layout", "What the layout is called, the language it types, its font and input method."),
        ["layout-look"] = new("Key look", "Spacing and label sizes for every key in the layout. Fold it away once set."),
        ["typing-extras"] = new("Typing extras", "Accents, shift overrides, flick angles, combos, chords and leader sequences: everything that isn't one key."),
        ["name"] = new("Name", "The layout's name, as it appears in keeb's list of layouts."),
        ["language"] = new("Language", "The language it types (en, de, ja…). It picks the word list for suggestions and autocorrect."),
        ["font"] = new("Font", "A font for the keys. Blank uses the phone's."),
        ["composer"] = new("Input method", "For scripts that need composing: hangul builds syllables, telex types Vietnamese, pinyin and kanakanji convert, translit:itrans-hi transliterates. Blank for none."),
        ["layout-margin"] = new("Key margin", "Empty space around every key, in dp. A key's own value wins; blank uses the app's setting."),
        ["layout-padding"] = new("Key padding", "Space inside every key around its label, in dp. Blank uses the app's setting."),
        ["layout-label-sizes"] = new("Label sizes", "How big labels, flick hints, long-press hints, popups and the key preview are on every key, × normal."),
        ["layers"] = new("Layers", "The layout's layers. The first is the base, shown when the keyboard opens. Tap one to edit it; rename it in place."),
        ["add-layer"] = new("Add layer", "Adds an empty layer. Give a key @mo:name (while held), @to:name (switch) or @osl:name (next key only) to reach it."),
        ["delete-layer"] = new("Delete layer", "Removes this layer. Keys that switched to it then do nothing."),
        ["accents"] = new("Accents", "Long-press choices for a letter on every key that types it: e=éèêë. One per line."),
        ["shifted"] = new("Shift overrides", "What a key types with Shift instead of its capital: ,=; makes Shift+comma a semicolon. One per line."),
        ["flick-angles"] = new("Flick angles", "Which angles count as each flick direction, in degrees (0 = right, counter-clockwise). Blank: eight equal 45° slices."),
        ["combos"] = new("Combos", "Keys pressed together within a moment do something else: j k = @key:Esc 60 (the window in ms is optional). One per line."),
        ["chords"] = new("Chords", "Keys held together type one thing when the last lifts, like stenography or braille: d1 d2 = b. A key used in a chord only types through chords."),
        ["leaders"] = new("Leader sequences", "Press the @leader key, then type a sequence to run its action: sig = — your name. One per line."),
        ["changes"] = new("Changes", "What differs from the built-in layout this one started from. Saved as an override, only these travel."),
        ["colors"] = new("Colors", "Give the layout its own colors, kept whatever theme is picked on the phone. The checks show whether text stays readable."),
        ["own-colors"] = new("Use own colors", "Starts this layout's own colors from the theme you're previewing."),
        ["follow-theme"] = new("Follow the theme", "Drops the layout's own colors, so it follows the theme picked on the phone."),
        ["contrast"] = new("Contrast checks", "How readable each pair of colors is. 7:1 or more for labels, 4.5:1 for hints, as on keeb's own themes."),

        // ---- The web editor's toolbar ----
        ["start-from"] = new("Start from", "Loads one of keeb's built-in layouts to change. Your edits can then be saved as just the differences."),
        ["open"] = new("Open", "Opens a keeb layout (.json), or a keyboard-layout-editor.com layout (its Raw data or JSON)."),
        ["download"] = new("Download", "Saves the whole layout as a .json file. On the phone: keeb → Layouts → Import."),
        ["download-override"] = new("Download as override", "Saves only what differs from the built-in layout, with base set: smaller, and it picks up fixes to the built-in one."),
        ["preview-theme"] = new("Preview theme", "Which of keeb's themes the preview uses. It doesn't change the layout, unless it has its own colors."),
        ["test-typing"] = new("Test typing", "Click the keys to type with them, through keeb's real keyboard logic: layers, shift, suggestions and all."),
        ["qr"] = new("QR codes", "The layout as QR codes. On the phone: keeb → Layouts → From QR pictures, and pick a photo of all of them."),
        ["layer-tabs"] = new("Layers", "Switch the layer you're editing."),
        ["shortcuts"] = new("Shortcuts", "Ctrl+Z undo, Ctrl+Y redo, Delete removes the selected key, arrow keys move between keys, Esc deselects."),
    };

    public static IReadOnlyDictionary<string, Topic> Topics => topics;

    public static Topic Get(string id) => topics.TryGetValue(id, out var t) ? t : throw new KeyNotFoundException($"no help topic '{id}'");

    /// <summary>"Title: text", for tooltips.</summary>
    public static string Line(string id) => Get(id) is var t ? $"{t.Title}: {t.Text}" : "";

    /// <summary>One line on what an action does, for the palette and the action picker.</summary>
    public static string Explain(KeyAction action) => action switch
    {
        TextAction t => $"Types {t.Text}.",
        SpaceAction => "Types a space; slide on it to move the cursor.",
        EnterAction => "Enter, or the app's action (search, send, next).",
        BackspaceAction => "Deletes back; hold to repeat, slide left to delete words.",
        ShiftAction => "Capital for the next letter; tap twice for caps lock.",
        CapsLockAction => "Caps lock on or off.",
        LayerAction { Mode: LayerMode.MO } l => $"Shows the {l.Target} layer while held.",
        LayerAction { Mode: LayerMode.TO } l => $"Switches to the {l.Target} layer.",
        LayerAction { Mode: LayerMode.TG } l => $"Turns the {l.Target} layer on or off.",
        LayerAction { Mode: LayerMode.OSL } l => $"The {l.Target} layer for the next key only.",
        NextLayoutAction => "Switches to the next enabled layout.",
        KeyCodeAction k => $"Sends the {k.Code} key, as on a physical keyboard.",
        ModifierAction m => $"{m.Modifier} for the next key (Ctrl+C and so on).",
        UnicodeHexAction => "Type a character by its hex code, then space.",
        LeaderAction => "Starts a leader sequence.",
        ConvertAction => "Converts what's typed (kana to kanji, pinyin to hanzi).",
        KanaCycleAction => "Cycles the last kana: dakuten, handakuten, small.",
        ToggleFeatureAction f => $"Turns {f.Feature} on or off.",
        NoneAction => "Does nothing.",
        MacroAction => "Runs several actions in a row.",
        UtilAction u => u.Util switch
        {
            Util.Clipboard => "Opens the clipboard panel.",
            Util.PastePlain => "Pastes without formatting.",
            Util.Repeat => "Repeats the last action.",
            Util.MacroRecord => "Starts or stops recording a macro.",
            Util.MacroPlay => "Plays the recorded macro.",
            Util.Incognito => "Stops learning and clipboard history until tapped again.",
            Util.OneHanded => "Moves the keys to one side and back.",
            Util.EmojiSearch => "Search emoji by name.",
            Util.Gifs => "Opens the GIF panel.",
            Util.HideKeyboard => "Hides the keyboard.",
            Util.SwitchKeyboard => "Switches to another keyboard app.",
            Util.OpenSettings => "Opens keeb's settings.",
            Util.CapsWord => "Capitals until the end of the word.",
            Util.ToggleCase => "Changes the case of the selection or last word.",
            Util.WordLeft or Util.WordRight => "Moves the cursor a word.",
            Util.DeleteWord or Util.DeleteWordForward => "Deletes a word.",
            _ => $"{u.Util}.",
        },
        _ => "",
    };
}

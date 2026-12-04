using System.Collections.Concurrent;
using Keeb.Core.Composers;

namespace Keeb.Core;

// ---- Effects: what the platform shell does to the editor and the UI ----

public abstract record Effect;
/// <summary>Insert text, replacing the composing region if there is one (InputConnection.commitText).</summary>
public sealed record Commit(string Text) : Effect;
/// <summary>Set the underlined composing text; "" clears it (setComposingText).</summary>
public sealed record SetComposing(string Text) : Effect;
/// <summary>Keep the composing text as typed (finishComposingText).</summary>
public sealed record FinishComposing : Effect;
/// <summary>Press delete Count times (KEYCODE_DEL), so the editor removes whole graphemes and emoji.</summary>
public sealed record DeleteBackward(int Count = 1) : Effect;
/// <summary>Delete exactly Length UTF-16 units before the cursor: text keeb committed itself (autocorrect revert).</summary>
public sealed record DeleteText(int Length) : Effect;
/// <summary>Delete Count words before the cursor (backspace drag).</summary>
public sealed record DeleteWordsBackward(int Count) : Effect;
/// <summary>A key event: a KeyCode name ("Left", "Tab", "Enter") or a single character, with modifiers.</summary>
public sealed record SendKey(string Code, Mods Mods) : Effect;
/// <summary>The Length characters before the cursor become the composing (underlined) word again.</summary>
public sealed record MarkComposing(int Length) : Effect;
/// <summary>Move the cursor by Dx characters (space-bar trackpad). Select: keep the selection's start and move its end.</summary>
public sealed record MoveCursor(int Dx, bool Select = false) : Effect;
/// <summary>The enter key: the shell performs the field's IME action or sends a newline.</summary>
public sealed record Enter : Effect;
/// <summary>The visible layout or layer changed: rebuild the Geometry and redraw.</summary>
public sealed record ShowLayout(int LayoutIndex, string LayerId) : Effect;
/// <summary>Labels changed (shift, modifiers): redraw.</summary>
public sealed record Redraw : Effect;
/// <summary>The visible layer's scrolling rows moved (KeyboardState.Scroll): rebuild the Geometry and redraw.</summary>
public sealed record Scrolled : Effect;
/// <summary>
/// The suggestion strip. Highlight is the autocorrect candidate, or -1. Clips: recent copies, which can be many and long;
/// the first Pinned of them are pinned.
/// </summary>
public sealed record Suggestions(IReadOnlyList<string> Words, int Highlight = -1, bool Clips = false, int Pinned = 0) : Effect
{
    /// <summary>Emoji search is on: what's been typed into it (the strip shows it before the matches).</summary>
    public string? Query { get; init; }
}
public sealed record SettingsChanged(Settings Settings) : Effect;
/// <summary>What the text field is for; email and web address fields get their own keys and no autocorrect.</summary>
public enum FieldKind { Text, Email, Url }

/// <summary>Say this with text-to-speech (Settings.Echo). Language: the layout's.</summary>
public sealed record Speak(string Text, string Language) : Effect;

/// <summary>Search GIFs online for this (typed on the keys from the GIF panel's search box, then enter).</summary>
public sealed record GifSearch(string Query) : Effect;

/// <summary>A utility only the platform can do: clipboard, undo, media, hiding or switching the keyboard, case of the selection.</summary>
public sealed record Utility(Util Util) : Effect;

/// <summary>
/// The keyboard's brain. Feed it Gestures (or Actions), Tick it from a timer, and apply the Effects it returns.
/// Owns the layer stack (MO/TG/TO/OSL), shift/caps, one-shot and held modifiers, the active layout, the current
/// word for suggestions and autocorrect, and the layout's composer.
/// </summary>
public sealed class KeyboardState
{
    readonly Func<string, Dictionary?> loadDictionary;
    readonly Func<string, ConversionDictionary?> loadConversion;
    // Loaded once per name and shared (Suggest, T9, conversion), so learning survives layout switches.
    // Thread-safe and loaded once each, so Preload can warm them in the background while the keyboard is used.
    readonly ConcurrentDictionary<string, Lazy<Dictionary?>> dictionaries = new();
    readonly ConcurrentDictionary<string, Lazy<ConversionDictionary?>> conversions = new();
    readonly Dictionary<string, Suggest?> suggestCache = [];
    readonly List<(string Id, LayerMode Mode)> stack = [];
    List<Effect> fx = [];
    Behaviors behaviors;
    Settings settings;
    Geometry? geometry;
    bool sensitive, swiped;
    FieldKind fieldKind;
    bool autoShift;                     // Shift was turned on by CapsHint, not by the user
    bool autoSpace;                     // the last thing typed is the space after a picked suggestion
    long now, lastShiftMs = long.MinValue / 2, lastSpaceMs = long.MinValue / 2;
    string word = "", lastCommitted = "", shownLayer = "";
    string tail = "";                   // the last few characters keeb typed, for double-space period
    string prevWord = "";               // the word before the cursor, for next-word prediction and learning pairs
    bool spaceFollows;                  // the word was reopened (Resume) and a space already comes after it
    bool predicted;                     // the strip shows next-word predictions
    bool showingClips;                  // the strip shows clipboard history
    bool selecting;                     // Shift + space drag: the cursor drag extends the selection
    string? search;                     // emoji (or GIF) search query, while searching
    bool gifSearch;                     // the search is for GIFs: enter sends it to the GIF panel
    HashSet<string>? drawable;          // the emoji on this layout's pages: search shows only what the phone can draw
    bool recentStale;                   // the recent page doesn't show the latest emoji yet
    /// <summary>RecentEmoji changed since the shell last saved the settings.</summary>
    public bool RecentChanged { get; set; }
    readonly List<(string Text, long Ms)> clips = [];
    /// <summary>Clipboard history keeps this many copies, for this long.</summary>
    public const int ClipLimit = 20, ClipMs = 3_600_000, PinLimit = 50;
    /// <summary>
    /// Pinned clips, newest first: kept until unpinned, so the shell saves them (Store.Pinned). Shown before the
    /// history by the clipboard key, even with history off, but never in password fields.
    /// </summary>
    public List<string> Pinned { get; set; } = [];
    List<string> suggestions = [];
    UnicodeHex? hex;
    Mods oneShot, held;
    KeyAction? lastAction;              // for Repeat
    List<KeyAction>? recording;         // dynamic macro being recorded
    List<KeyAction> macro = [];

    public IReadOnlyList<Layout> Layouts { get; }
    public int LayoutIndex { get; private set; }
    public Layout Layout => Layouts[LayoutIndex];
    public Layer Layer => (stack.Count > 0 ? Layout.Find(stack[^1].Id) : null) ?? Layout.Layers[0];
    public bool Shift { get; private set; }
    public bool Caps { get; private set; }
    public Mods Mods => oneShot | held;
    /// <summary>QMK Caps Word: capitals until the word ends (space, enter or punctuation other than _ and -).</summary>
    public bool CapsWord { get; private set; }
    /// <summary>
    /// Incognito (Util.Incognito): nothing is learned and no copies are kept, until it's toggled off. The shell carries
    /// it over when it rebuilds the keyboard state after a settings change.
    /// </summary>
    public bool Incognito { get => incognito; set { incognito = value; Settings = settings; } }
    bool incognito;
    bool recordedPrivately; // part of the macro being recorded was typed in a password field or incognito
    /// <summary>A dynamic macro is being recorded.</summary>
    public bool Recording => recording is not null;
    public Settings Effective { get; private set; }
    public IComposer? Composer { get; private set; }
    public Suggest? Suggest { get; private set; }
    /// <summary>The word being typed (composing) when there's no composer.</summary>
    public string Word => word;
    public IReadOnlyList<string> CurrentSuggestions => suggestions;
    /// <summary>Typing statistics; the shell loads and saves them (Store.LoadStats).</summary>
    public Stats Stats { get; set; } = new();
    bool Counting => !sensitive && !Incognito;
    long lastPressMs = long.MinValue / 2;
    /// <summary>The wall clock, for {date} and {time} in shortcuts and macros.</summary>
    public Func<DateTime> Clock { get; set; } = () => DateTime.Now;

    public KeyboardState(IReadOnlyList<Layout> layouts, Settings settings,
        Func<string, Dictionary?>? dictionaries = null, Func<string, ConversionDictionary?>? conversions = null)
    {
        if (layouts.Count == 0) throw new ArgumentException("no layouts", nameof(layouts));
        Layouts = layouts;
        this.settings = settings;
        Effective = settings.Effective(false);
        loadDictionary = dictionaries ?? Json.BuiltinDictionary;
        loadConversion = conversions ?? Json.BuiltinConversion;
        behaviors = new Behaviors(Layout);
        macro = [.. settings.Macro.Select(s => { try { return ActionSyntax.Parse(s); } catch (Exception) { return null; } }).OfType<KeyAction>()];
        Load();
    }

    /// <summary>The user's settings. Setting them re-applies the field's sensitivity.</summary>
    public Settings Settings
    {
        get => settings;
        set
        {
            settings = value;
            Effective = value.Effective(sensitive, app);
            if (Incognito) Effective.Learning = Effective.Clipboard = false;
            if (fieldKind != FieldKind.Text) Effective.Autocorrect = Effective.SmartPunctuation = Effective.Predictions = false; // "john@" isn't a typo
            behaviors.Enabled = Effective.Behaviors;
            Suggest = SuggestFor(Layout.Language); // BilingualWith may have changed
            Tune();
            WireAdjacency();
        }
    }

    /// <summary>The live geometry of the visible layer. Set it after every ShowLayout; swipe and autocorrect use it.</summary>
    public Geometry? Geometry
    {
        get => geometry;
        set { geometry = value; WireAdjacency(); }
    }

    // ---- Inputs ----

    string? app;
    int? appReturn; // the layout in use before an app profile switched to its own

    /// <summary>
    /// A new text field. Sensitive: password, no-suggestions or no-personalized-learning. App: the package name, for
    /// Settings.AppProfiles; an app with its own layout switches to it, and leaving the app switches back.
    /// </summary>
    public List<Effect> StartInput(bool inputIsSensitive, FieldKind kind = FieldKind.Text, string? app = null)
    {
        fx = [];
        sensitive = inputIsSensitive;
        fieldKind = kind;
        this.app = app;
        Settings = settings;
        int want = app is not null && settings.AppProfiles.GetValueOrDefault(app)?.Layout is { } name ? Layouts.ToList().FindIndex(l => l.Name == name) : -1;
        if (want >= 0 && want != LayoutIndex) { if (Layout.Name != "numpad") appReturn ??= LayoutIndex; SwitchLayout(want); }
        else if (want < 0 && appReturn is { } back) { appReturn = null; SwitchLayout(back); }
        fx.Clear(); // the field starts fresh below either way
        Composer?.Flush();
        (word, hex, oneShot, held, Shift, Caps, swiped, lastCommitted) = ("", null, Mods.None, Mods.None, false, false, false, "");
        (autoShift, autoSpace, tail, prevWord, predicted, search, gifSearch) = (false, false, "", "", false, null, false);
        stack.Clear();
        behaviors = new Behaviors(Layout) { Enabled = Effective.Behaviors };
        shownLayer = "";
        EmitLayer();
        SetSuggestions([]);
        return fx;
    }

    /// <summary>The cursor moved or the text changed outside keeb: keep what's composing and start fresh.</summary>
    public List<Effect> Reset()
    {
        fx = [];
        bool composing = word.Length > 0 || Composer?.Composing.Length > 0 || hex is not null;
        Composer?.Flush();
        (word, hex, swiped, lastCommitted, autoSpace, tail, prevWord, spaceFollows) = ("", null, false, "", false, "", "", false);
        if (predicted) { predicted = false; SetSuggestions([]); }
        Suggest?.ForgetRevert();
        if (composing) { fx.Add(new FinishComposing()); SetSuggestions([]); }
        return fx;
    }

    public List<Effect> Handle(Gesture g)
    {
        fx = [];
        now = g.Ms;
        var key = g.Key;
        switch (g.Kind)
        {
            case GestureKind.Press:
                if (Counting && now - lastPressMs is > 0 and < Stats.IdleMs) Stats.TypingMs += now - lastPressMs;
                lastPressMs = now;
                Run(behaviors.Press(g.Pointer, key, now));
                break;
            case GestureKind.Popup: break;
            case GestureKind.SpaceTrackpad:
                FinishAll();
                // Shift + drag on space selects (a Shift the user pressed, not the one at a sentence start).
                selecting |= Shift && !autoShift && !Caps;
                fx.Add(new MoveCursor(g.Steps, selecting));
                break;
            case GestureKind.BackspaceDrag: FinishAll(); fx.Add(new DeleteWordsBackward(g.Steps)); (autoSpace, tail) = (false, ""); Release(g, new NoneAction()); break;
            case GestureKind.Release:
                if (selecting && key.Tap is SpaceAction) { selecting = false; if (Shift && !Caps) { Shift = false; fx.Add(new Redraw()); } }
                Release(g, new NoneAction());
                break;
            case GestureKind.Scroll:
                ScrollRows(-g.Delta / (geometry?.ScrollRowHeight ?? 1));
                if (g.Final) Release(g, new NoneAction()); // a whole scroll at once (TalkBack's scroll action)
                break;
            case GestureKind.Tap when key.ScrollTo is { } section: ScrollToSection(section); Release(g, new NoneAction()); break;
            case GestureKind.Tap: Release(g, ForField(key.Tap)); break;
            case GestureKind.LongPress:
                var popup = Layout.LongPressFor(key);
                Release(g, g.Choice < popup.Count ? popup[g.Choice] : key.Tap);
                break;
            case GestureKind.Flick or GestureKind.ReturnFlick or GestureKind.LongFlick or GestureKind.Circle:
                Release(g, key.Resolve(g.Kind, g.Dir));
                break;
            case GestureKind.Swipe:
                Release(g, new NoneAction());
                SwipeWord(g);
                break;
        }
        return fx;
    }

    // ---- Scrolling rows (the emoji grid) ----

    /// <summary>How far the visible layer's ScrollArea is scrolled, in rows. Back to the top whenever the layer changes.</summary>
    public float Scroll { get; private set; }

    /// <summary>
    /// Scrolls by finger travel in Geometry units (down is positive, as the content follows the finger), for flings.
    /// Returns no effects once it can't go further, so a fling knows to stop.
    /// </summary>
    public List<Effect> ScrollBy(float delta)
    {
        fx = [];
        ScrollRows(-delta / (geometry?.ScrollRowHeight ?? 1));
        return fx;
    }

    void ScrollRows(float rows)
    {
        if (Layer.Scroll is not { } area) return;
        float max = MathF.Max(0, Layer.Rows.Skip(area.From).Take(area.Count).Sum(r => r.Height) - area.Visible);
        float to = Math.Clamp(Scroll + rows, 0, max);
        if (to == Scroll) return;
        Scroll = to;
        MarkSection(area);
        fx.Add(new Scrolled());
    }

    void ScrollToSection(int section)
    {
        if (Layer.Scroll is not { } area || section < 0 || section >= area.Sections.Count) return;
        ScrollRows(area.Sections[section].At - Scroll);
        MarkSection(area, section); // the last sections can't reach the top: still mark the tapped one
        fx.Add(new Redraw());
    }

    /// <summary>Highlights the tab of the section at the top of the window.</summary>
    void MarkSection(ScrollArea area)
    {
        int top = 0;
        for (int i = 0; i < area.Sections.Count; i++) if (area.Sections[i].At <= Scroll + 0.5f) top = i;
        MarkSection(area, top);
    }

    static void MarkSection(ScrollArea area, int section)
    {
        for (int i = 0; i < area.Sections.Count; i++) area.Sections[i].Tab.Highlight = i == section;
    }

    /// <summary>Runs one action as if its key was tapped.</summary>
    public List<Effect> Do(KeyAction action)
    {
        fx = [];
        Act(action);
        return fx;
    }

    /// <summary>Call every ~16-50 ms: mod-tap terms, tap-dance windows, Morse and multi-tap timeouts.</summary>
    public List<Effect> Tick(long ms)
    {
        fx = [];
        now = ms;
        Run(behaviors.Tick(ms));
        if (Composer?.Tick(ms) is { Length: > 0 } commit) EmitComposer(commit);
        return fx;
    }

    /// <summary>
    /// The cursor landed at the end of a word the user didn't just type (a tap, the space-bar cursor): make it the
    /// composing word again, with suggestions, so a typo can be fixed by picking one. <paramref name="spaceAfter"/>:
    /// a space already follows, so finishing the word steps over it instead of adding another.
    /// </summary>
    public List<Effect> Resume(string before, bool spaceAfter)
    {
        fx = [];
        var w = Words.LastWord(before);
        if (!Tracking || word.Length > 0 || hex is not null || w.Length == 0 || Words.IsNoSpaceLanguage(Layout.Language)) return fx;
        (word, swiped, spaceFollows, autoSpace, tail, prevWord) = (w, false, spaceAfter, false, "", "");
        fx.Add(new MarkComposing(w.Length));
        UpdateSuggestions();
        return fx;
    }

    /// <summary>
    /// From the editor after each edit and cursor move: whether the cursor is where the field wants a capital
    /// (Android getCursorCapsMode, which follows the field's capitalization flags). Turns Shift on or off;
    /// a Shift the user pressed is left alone. Skipped for composers, where capitals change what a key means.
    /// </summary>
    public List<Effect> CapsHint(bool capital)
    {
        fx = [];
        bool want = capital && Effective.AutoCaps && Composer is null && hex is null && word.Length == 0 && !Caps && !CapsWord;
        if (want && !Shift) { Shift = autoShift = true; fx.Add(new Redraw()); }
        else if (!want && autoShift && Shift) { Shift = autoShift = false; fx.Add(new Redraw()); }
        return fx;
    }

    public List<Effect> PickSuggestion(int index)
    {
        fx = [];
        Suggest?.ForgetRevert();
        if (showingClips)
        {
            if (index < suggestions.Count)
            {
                FinishAll();
                CommitText(suggestions[index]);
                if (search is not null) NoteEmoji(suggestions[index]);
            }
            search = null;
            SetSuggestions([]);
            return fx;
        }
        if (Composer is not null && index < Composer.Candidates.Count) EmitComposer(Composer.Pick(index));
        else if (index < suggestions.Count)
        {
            var w = suggestions[index];
            if (Counting) { Stats.Picked++; Stats.Saved += Math.Max(0, w.Length - word.Length); }
            if (shortcutShown is var (shown, template) && shown == w && Template.Has(template))
            {
                // A shortcut with placeholders: typed fresh (the time may have moved on), the cursor left at {cursor}.
                (word, swiped, spaceFollows) = ("", false, false);
                fx.Add(new SetComposing(""));
                TypeTemplate(template, " ");
                SetSuggestions([]);
                prevWord = "";
                return fx;
            }
            Learn(w, confirmed: true); // picked: a word the user wants, new or not
            CommitWord(w);
            (word, swiped, autoSpace) = ("", false, true);
            WordDone(w);
        }
        return fx;
    }

    /// <summary>
    /// Long-press on a suggestion: forget it if it's a word the user taught keeb, and refresh the strip.
    /// Returns the forgotten word, or null when there was nothing to forget.
    /// </summary>
    public (List<Effect> Effects, string? Forgotten) ForgetSuggestion(int index)
    {
        fx = [];
        if (Composer is not null || index >= suggestions.Count || Suggest is null) return (fx, null);
        var w = suggestions[index];
        if (!Suggest.Dictionary.Forget(w)) return (fx, null);
        if (word.Length > 0) UpdateSuggestions(); else SetSuggestions([.. suggestions.Where(s => s != w)]);
        return (fx, w);
    }

    /// <summary>
    /// Something was copied (the platform filters out clips marked sensitive). Kept in memory only, newest first,
    /// at most ClipLimit for ClipMs; nothing is kept while clipboard history is off.
    /// </summary>
    public void AddClip(string text, long ms)
    {
        if (!settings.Clipboard || Incognito || string.IsNullOrWhiteSpace(text)) return;
        clips.RemoveAll(c => c.Text == text || ms - c.Ms >= ClipMs);
        clips.Insert(0, (text, ms));
        if (clips.Count > ClipLimit) clips.RemoveRange(ClipLimit, clips.Count - ClipLimit);
    }

    // ---- The clipboard panel (Gboard's): pinned copies, then recent ones, as tiles the shell draws ----

    /// <summary>
    /// What the clipboard panel shows: pinned copies first (never in password fields), then the recent ones while history
    /// is on, newest first, each once.
    /// </summary>
    public List<(string Text, bool Pinned)> ClipItems()
    {
        clips.RemoveAll(c => now - c.Ms >= ClipMs);
        List<string> pinned = sensitive ? [] : Pinned;
        var recent = Effective.Clipboard ? clips.Select(c => c.Text).Where(t => !pinned.Contains(t)) : [];
        return [.. pinned.Select(t => (t, true)), .. recent.Select(t => (t, false))];
    }

    /// <summary>Pins a copy, or unpins it. Save Pinned after. Works even incognito: pinning is an explicit choice.</summary>
    public void TogglePin(string text)
    {
        if (Pinned.Remove(text)) return;
        Pinned.Insert(0, text);
        if (Pinned.Count > PinLimit) Pinned.RemoveRange(PinLimit, Pinned.Count - PinLimit);
    }

    /// <summary>Removes a copy from the pins and the history. Returns whether a pin went (save Pinned then).</summary>
    public bool DeleteClip(string text)
    {
        clips.RemoveAll(c => c.Text == text);
        return Pinned.Remove(text);
    }

    /// <summary>Empties the recent copies; pins stay.</summary>
    public void ClearClips() => clips.Clear();

    /// <summary>Types a copy from the panel.</summary>
    public List<Effect> PasteClip(string text)
    {
        fx = [];
        FinishAll();
        CommitText(text);
        (autoSpace, tail) = (false, "");
        return fx;
    }

    /// <summary>
    /// Online GIF search is allowed here: switched on, with a key, and not in a password field or incognito.
    /// </summary>
    public bool CanSearchGifs => settings.OnlineGifs && !string.IsNullOrWhiteSpace(settings.GiphyKey) && !sensitive && !Incognito;

    /// <summary>The GIF panel's search box: the letters type the search (shown in the strip), enter sends it.</summary>
    public List<Effect> StartGifSearch(string query = "")
    {
        fx = [];
        if (!CanSearchGifs) return fx;
        FinishAll();
        (search, gifSearch) = (query, true);
        stack.Clear(); // the letters, to type the search with
        EmitLayer();
        ShowSearch();
        return fx;
    }

    /// <summary>
    /// While searching emoji, letters, space and backspace edit the search instead of the text. Backspace on an empty
    /// search, or any other key but shift and layer keys, ends it (and the key then does what it does).
    /// </summary>
    bool Searched(KeyAction action)
    {
        switch (action)
        {
            case TextAction t when Mods == Mods.None: search += Words.Lower(t.Text, Layout.Language); ShowSearch(); return true;
            case SpaceAction: search += " "; ShowSearch(); return true;
            case BackspaceAction when search!.Length > 0: search = search[..^1]; ShowSearch(); return true;
            case BackspaceAction: search = null; SetSuggestions([]); return true;
            case EnterAction when gifSearch:
                fx.Add(new GifSearch(search!.Trim()));
                (search, gifSearch) = (null, false);
                SetSuggestions([]);
                return true;
            case ShiftAction or CapsLockAction or NoneAction or LayerAction { Target: not "emoji" }: return false;
            default: (search, gifSearch) = (null, false); SetSuggestions([]); return false;
        }
    }

    void ShowSearch()
    {
        if (gifSearch) { suggestions = []; fx.Add(new Suggestions([], -1, Clips: true) { Query = search }); return; } // enter searches
        drawable ??= [.. Layout.Layers.Where(l => l.Id.StartsWith("emoji")).SelectMany(l => l.Rows).SelectMany(r => r.Keys)
            .Select(k => k.Tap).OfType<TextAction>().Select(t => t.Text)];
        suggestions = [.. Emoji.Search(search!).Where(drawable.Contains).Take(60)];
        showingClips = true; // a pick commits the emoji as is
        fx.Add(new Suggestions(suggestions, -1, Clips: true) { Query = search });
    }

    /// <summary>An emoji typed from the pages or picked from search goes to the front of the recent page.</summary>
    void NoteEmoji(string text)
    {
        if (!Effective.Learning) return; // password fields, incognito, learning off
        var recent = settings.RecentEmoji;
        recent.Remove(text);
        recent.Insert(0, text);
        if (recent.Count > Emoji.RecentLimit) recent.RemoveRange(Emoji.RecentLimit, recent.Count - Emoji.RecentLimit);
        (RecentChanged, recentStale) = (true, true);
    }

    /// <summary>Switch to Layouts[index] (e.g. the numpad for number fields).</summary>
    public List<Effect> SelectLayout(int index)
    {
        fx = [];
        SwitchLayout(index);
        return fx;
    }

    /// <summary>
    /// A key from a physical keyboard, as the character the system reads from it ("r", "R", "1"), or "\b", "\n", " "
    /// for backspace, enter and space. Only layouts with a composer take hardware keys: a letter goes through the key in
    /// the same place on the on-screen layout (R is ㄱ on Korean, ㄲ with shift), so the composer sees what the screen
    /// would type. Digits 1-9 pick a candidate. Returns null to leave the key to the app: no composer, a layout whose
    /// letter rows don't line up with QWERTY (12-key flick, T9), or an editing key with nothing composing.
    /// </summary>
    public List<Effect>? HardwareKey(string text)
    {
        if (Composer is null || HardwareMap() is not var (lower, upper)) return null;
        bool composing = Composer.Composing.Length > 0;
        switch (text)
        {
            case "\b": return composing ? Do(new BackspaceAction()) : null;
            case " ": return composing ? Do(new SpaceAction()) : null;
            case "\n": return composing ? Reset() : null; // enter keeps what's composing, like the on-screen enter's first press
        }
        if (text is [var d and >= '1' and <= '9'] && d - '1' < Composer.Candidates.Count) return PickSuggestion(d - '1');
        if (text is not [var c]) return null;
        var mapped = upper.TryGetValue(c, out var u) ? u : lower.TryGetValue(char.ToLowerInvariant(c), out var l)
            ? (char.IsUpper(c) ? Words.Upper(l, Layout.Language) : l) : text;
        return Do(new TextAction(mapped));
    }

    int hardwareFor = -1;
    (Dictionary<char, string> Lower, Dictionary<char, string> Upper)? hardwareMap;
    static Layout? qwerty;

    /// <summary>QWERTY letter → the text key in the same row and place on this layout's base (and "shift") layer.</summary>
    (Dictionary<char, string>, Dictionary<char, string>)? HardwareMap()
    {
        if (hardwareFor == LayoutIndex) return hardwareMap;
        hardwareFor = LayoutIndex;
        qwerty ??= Json.BuiltinLayout("qwerty");
        static List<string>[] Letters(Layer layer) =>
            [.. layer.Rows.Take(3).Select(r => r.Keys.Where(k => k.Tap is TextAction).Select(k => ((TextAction)k.Tap).Text).ToList())];
        var q = Letters(qwerty.Layers[0]);
        var b = Letters(Layout.Layers[0]);
        var s = Layout.Find("shift") is { } shift ? Letters(shift) : null;
        if (b.Length < 3 || Enumerable.Range(0, 3).Any(r => b[r].Count != q[r].Count)) return hardwareMap = null;
        var (lower, upper) = (new Dictionary<char, string>(), new Dictionary<char, string>());
        for (int r = 0; r < 3; r++)
            for (int i = 0; i < q[r].Count; i++)
            {
                if (q[r][i] is not [var c] || !char.IsAsciiLetterLower(c)) continue;
                lower[c] = b[r][i];
                if (s is not null && r < s.Length && s[r].Count == q[r].Count) upper[char.ToUpperInvariant(c)] = s[r][i];
            }
        return hardwareMap = (lower, upper);
    }

    /// <summary>The label to draw for a key, shift-aware.</summary>
    public string LabelFor(Key key)
    {
        var tap = ForField(key.Tap);
        var label = key.Label ?? LabelFor(tap);
        return key.Label is not null && key.Tap is TextAction t && key.Label == t.Text ? LabelFor(tap) : label;
    }

    /// <summary>The comma key types @ in email fields and / in web address fields, like Gboard's.</summary>
    KeyAction ForField(KeyAction tap) => (fieldKind, tap) switch
    {
        (FieldKind.Email, TextAction { Text: "," }) => new TextAction("@"),
        (FieldKind.Url, TextAction { Text: "," }) => new TextAction("/"),
        _ => tap,
    };

    public string LabelFor(KeyAction action) => action switch
    {
        TextAction t => (Shift || Caps) && Layout.Shifted.TryGetValue(t.Text, out var over) ? over
            : Shift || Caps || CapsWord ? Words.Upper(t.Text, Layout.Language) : t.Text,
        ShiftAction => Caps ? "⇪" : "⇧",
        CapsLockAction => "⇪",
        BackspaceAction => "⌫",
        EnterAction => "⏎",
        SpaceAction => Layout.Name, // incognito adds an icon (KeyboardDrawable.SpaceIcon), not text // like Gboard: the space bar says which layout is active
        LayerAction l => l.Target,
        NextLayoutAction => "Lang",
        ToggleFeatureAction f => f.Feature.ToString(),
        ModifierAction m => m.Modifier.ToString(),
        KeyCodeAction k => k.Code switch
        {
            KeyCode.Left => "←", KeyCode.Right => "→", KeyCode.Up => "↑", KeyCode.Down => "↓", KeyCode.Tab => "⇥",
            KeyCode.Esc => "Esc", KeyCode.Delete => "⌦", _ => k.Code.ToString(),
        },
        MacroAction => "…",
        UnicodeHexAction => "U+",
        LeaderAction => "✦",
        ConvertAction => "変換",
        KanaCycleAction => "゛゜",
        UtilAction u => UtilLabel(u.Util),
        _ => "",
    };

    /// <summary>
    /// What a screen reader says for a key: words, not the symbols drawn on it, with shift and modifier state.
    /// A key's own label ("?123", "ABC") is said as written.
    /// </summary>
    public string Describe(Key key) =>
        key.Label is { Length: > 0 } label && key.Tap is not (TextAction or ShiftAction or BackspaceAction or EnterAction or SpaceAction)
            ? label : Describe(ForField(key.Tap));

    public string Describe(KeyAction action) => action switch
    {
        TextAction => LabelFor(action),
        ShiftAction => Caps ? "Caps lock on" : Shift ? "Shift on" : "Shift",
        CapsLockAction => Caps ? "Caps lock on" : "Caps lock",
        BackspaceAction => "Delete",
        EnterAction => "Enter",
        SpaceAction => "Space",
        LayerAction l => Spoken(l.Target) + " keys",
        NextLayoutAction => "Next layout",
        ToggleFeatureAction f => "Toggle " + Spoken(f.Feature.ToString()),
        ModifierAction m => Mods.HasFlag(m.Modifier) ? $"{m.Modifier} on" : m.Modifier.ToString(),
        KeyCodeAction k => k.Code == KeyCode.Esc ? "Escape" : Spoken(k.Code.ToString()),
        MacroAction => "Macro",
        UnicodeHexAction => "Unicode hex entry",
        LeaderAction => "Leader",
        ConvertAction => "Convert",
        KanaCycleAction => "Dakuten, handakuten, small kana",
        UtilAction { Util: Util.EmojiSearch } => "Search emoji",
        UtilAction u => Spoken(u.Util.ToString()),
        _ => "",
    };

    /// <summary>"PastePlain" → "Paste plain".</summary>
    static string Spoken(string name) => string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : c.ToString()));

    /// <summary>Text fallbacks; renderers show icons for most of these.</summary>
    public static string UtilLabel(Util u) => u switch
    {
        Util.SelectAll => "All", Util.PastePlain => "Paste txt", Util.WordLeft => "⇤ word", Util.WordRight => "word ⇥",
        Util.DeleteWord => "⌫ word", Util.DeleteWordForward => "word ⌦", Util.CapsWord => "Caps word", Util.ToggleCase => "Aa",
        Util.Repeat => "Repeat", Util.MacroRecord => "Rec", Util.MacroPlay => "Play", Util.MediaPlayPause => "Play/Pause",
        Util.MediaNext => "Next", Util.MediaPrevious => "Prev", Util.VolumeUp => "Vol+", Util.VolumeDown => "Vol−", Util.VolumeMute => "Mute",
        Util.EmojiSearch => "Search", Util.Gifs => "GIF", Util.HideKeyboard => "Hide", Util.SwitchKeyboard => "IME", Util.OpenSettings => "Settings", Util.Clipboard => "Clips", Util.Incognito => "Incognito", Util.OneHanded => "One hand",
        _ => u.ToString(),
    };

    // ---- Internals ----

    void Load()
    {
        try { Composer = IComposer.Create(Layout.Composer, Layout.Language, Dict, Conv); }
        catch (Exception e) when (e is ArgumentException or FileNotFoundException) { Composer = null; } // a missing table must not kill the keyboard
        Suggest = SuggestFor(Layout.Language);
        Tune();
        WireAdjacency();
        behaviors = new Behaviors(Layout) { Enabled = Effective.Behaviors };
    }

    void WireAdjacency()
    {
        if (Suggest is null) return;
        Suggest.Adjacent = geometry is null ? null : geometry.Adjacent;
        Suggest.AdjacentFolded = geometry is null ? null : geometry.AdjacentFolded;
    }

    Dictionary? Dict(string name) => dictionaries.GetOrAdd(name, n => new(() => loadDictionary(n))).Value;
    ConversionDictionary? Conv(string name) => conversions.GetOrAdd(name, n => new(() => loadConversion(n))).Value;

    /// <summary>
    /// Loads every layout's dictionaries (and its composer's), for a background thread: switching to a language
    /// (Japanese's is 1-2 s) then doesn't stall the keys. Only the loaders run here; the state is untouched.
    /// </summary>
    public void Preload()
    {
        foreach (var layout in Layouts)
        {
            Dict(Words.PrimaryTag(layout.Language));
            try { IComposer.Create(layout.Composer, layout.Language, Dict, Conv); }
            catch (Exception e) when (e is ArgumentException or FileNotFoundException) { }
        }
        if (settings.BilingualWith is { } other) Dict(Words.PrimaryTag(other));
    }

    /// <summary>
    /// Keeps every dictionary in use within the learning limits. The saved ones are trimmed when saved; a bilingual
    /// merge is a copy that also learns, lives as long as the keyboard does and is never saved, so the shell calls this
    /// when the keyboard closes. Cheap when under the limits.
    /// </summary>
    public void TrimLearned()
    {
        foreach (var s in suggestCache.Values) s?.Dictionary.TrimLearned();
    }

    Suggest? SuggestFor(string language)
    {
        var lang = Words.PrimaryTag(language);
        var key = $"{lang}|{settings.BilingualWith}";
        if (suggestCache.TryGetValue(key, out var s)) return s;
        var dict = Dict(lang);
        if (dict is not null && settings.BilingualWith is { } other && Words.PrimaryTag(other) != lang && Dict(Words.PrimaryTag(other)) is { } second)
            dict = Dictionary.Merge(dict, second);
        s = suggestCache[key] = dict is null ? null : new Suggest(dict);
        return s;
    }

    /// <summary>Autocorrect strength and the never-correct words, on whichever Suggest is in use.</summary>
    void Tune()
    {
        if (Suggest is null) return;
        Suggest.Threshold = Suggest.ThresholdFor(settings.AutocorrectStrength);
        Suggest.Never = [.. settings.NeverCorrect.Select(w => Words.Lower(w.Trim(), Suggest.Dictionary.Language)).Where(w => w.Length > 0)];
    }

    void Run(List<Step> steps)
    {
        foreach (var step in steps)
            switch (step.Kind, step.Action)
            {
                case (StepKind.Do, var a): Act(a); break;
                case (StepKind.HoldOn, ModifierAction m): held |= m.Modifier; fx.Add(new Redraw()); break;
                case (StepKind.HoldOff, ModifierAction m): held &= ~m.Modifier; fx.Add(new Redraw()); break;
                case (StepKind.HoldOn, LayerAction l): stack.Add((l.Target, LayerMode.MO)); EmitLayer(); break;
                case (StepKind.HoldOff, LayerAction l):
                    int i = stack.FindLastIndex(e => e.Id == l.Target && e.Mode == LayerMode.MO);
                    if (i >= 0) stack.RemoveAt(i);
                    EmitLayer();
                    break;
                case (StepKind.HoldOn, var a): Act(a); break;
                case (StepKind.HoldOff, _): break;
            }
    }

    void Release(Gesture g, KeyAction action)
    {
        if (g.Final) Run(behaviors.Release(g.Pointer, g.Key, action, now));
        else Act(action); // key repeat
    }

    void Act(KeyAction action)
    {
        if (action is not BackspaceAction) Suggest?.ForgetRevert();
        if (action is not (TextAction or SpaceAction or LayerAction or ShiftAction or CapsLockAction or NoneAction)) (autoSpace, tail) = (false, ""); // paste, delete word…: the text before the cursor is unknown
        if (behaviors.LeaderActive && action is TextAction lt)
        {
            if (behaviors.FeedLeader(lt.Text, now).Fire is { } fire) Act(fire);
            return;
        }
        if (search is not null && Searched(action)) return;
        if (action is TextAction typed && Layer.Id.StartsWith("emoji")) NoteEmoji(typed.Text);
        // Predictions stay up across shift and layer changes; anything else that doesn't start a word clears them.
        bool keepsPredictions = action is NoneAction or ShiftAction or CapsLockAction or LayerAction or ModifierAction;
        bool hadPredictions = predicted;
        if (!keepsPredictions) predicted = false;

        if (CapsWord && EndsCapsWord(action)) { CapsWord = false; fx.Add(new Redraw()); }
        if (recording is not null && action is not UtilAction { Util: Util.MacroRecord or Util.MacroPlay })
        {
            recording.Add(action);
            recordedPrivately |= sensitive || Incognito;
        }
        if (action is not (UtilAction { Util: Util.Repeat or Util.MacroRecord or Util.MacroPlay } or LayerAction or ShiftAction
            or CapsLockAction or ModifierAction or NoneAction or LeaderAction or ToggleFeatureAction or NextLayoutAction))
            lastAction = action;

        switch (action)
        {
            case UtilAction u: Utility(u.Util); break;
            case TextAction t when Mods != Mods.None: FinishAll(); SendKeyWithMods(t.Text); break;
            case TextAction t:
                var shown = Composer is { ShiftsOutput: true } ? t.Text : ApplyShift(t.Text);
                Type(shown);
                if (search is null) Say(shown, Echo.Characters);
                break;
            case KeyCodeAction k: FinishAll(); SendKeyWithMods(k.Code.ToString()); break;
            case SpaceAction: Space(); break;
            case BackspaceAction: Backspace(); break;
            case EnterAction:
                FinishAll();
                if (Mods != Mods.None) SendKeyWithMods("Enter"); else fx.Add(new Enter());
                break;
            case ShiftAction:
                autoShift = false;
                if (Caps) (Caps, Shift) = (false, false);
                else if (Shift && now - lastShiftMs < 350) Caps = true;
                else Shift = !Shift;
                lastShiftMs = now;
                fx.Add(new Redraw());
                break;
            case CapsLockAction: autoShift = false; Caps = !Caps; Shift = Caps; fx.Add(new Redraw()); break;
            case LayerAction l: SwitchLayer(l); break;
            case NextLayoutAction: NextLayout(); break;
            case ToggleFeatureAction f:
                settings[f.Feature] = !settings[f.Feature];
                Settings = settings;
                fx.Add(new SettingsChanged(settings));
                break;
            case ModifierAction m: oneShot ^= m.Modifier; fx.Add(new Redraw()); break;
            case MacroAction m:
                foreach (var a in m.Actions)
                    if (a is TextAction t && Template.Has(t.Text)) TypeTemplate(t.Text, "");
                    else Act(a);
                break;
            case UnicodeHexAction:
                if (hex is not null) { var cp = hex.Flush(); hex = null; CommitText(cp); if (cp.Length == 0) fx.Add(new SetComposing("")); }
                else { FinishAll(); hex = new UnicodeHex(); fx.Add(new SetComposing(hex.Composing)); }
                break;
            case LeaderAction: behaviors.StartLeader(now); break;
            case ConvertAction: if (Composer is not null) { Composer.Convert(); EmitComposer(""); } break;
            case KanaCycleAction: KanaCycle(); break;
        }

        if (hadPredictions && !keepsPredictions && !predicted && word.Length == 0) SetSuggestions([]);
        if (!keepsPredictions && action is not SpaceAction && word.Length == 0) prevWord = ""; // punctuation, enter…: a new phrase

        // One-shot layers last for one key.
        if (action is not (LayerAction or ShiftAction or CapsLockAction or ModifierAction or NoneAction or LeaderAction or ToggleFeatureAction)
            && stack.RemoveAll(e => e.Mode == LayerMode.OSL) > 0)
            EmitLayer();
    }

    static bool EndsCapsWord(KeyAction a) => a switch
    {
        TextAction t => !t.Text.All(c => Words.IsWordChar(c) || char.IsDigit(c) || c is '_' or '-' || Words.IsApostrophe(c)),
        SpaceAction or EnterAction or KeyCodeAction => true,
        UtilAction { Util: not (Util.CapsWord or Util.Repeat or Util.MacroPlay) } => true,
        _ => false,
    };

    void Utility(Util u)
    {
        switch (u)
        {
            case Util.CapsWord: CapsWord = !CapsWord; fx.Add(new Redraw()); break;
            case Util.Incognito: Incognito = !Incognito; fx.Add(new Redraw()); break;
            case Util.OneHanded:
                settings.OneHanded = (Hand)(((int)settings.OneHanded + 1) % 3);
                Settings = settings;
                fx.Add(new SettingsChanged(settings));
                break;
            case Util.Repeat: if (lastAction is { } again) Act(again); break;
            case Util.MacroRecord:
                // One slot, like QMK's. Saved with the settings so it survives restarts, except when recorded in a
                // password field: that one lives in memory only (settings go to cloud backup).
                if (recording is null) (recording, recordedPrivately) = ([], false);
                else
                {
                    (macro, recording) = (recording, null);
                    settings.Macro = recordedPrivately ? [] : [.. macro.Select(ActionSyntax.Format)];
                    fx.Add(new SettingsChanged(settings));
                }
                fx.Add(new Redraw());
                break;
            case Util.MacroPlay: if (recording is null) foreach (var a in macro.ToList()) Act(a); break;
            case Util.WordLeft or Util.WordRight:
                FinishAll();
                fx.Add(new SendKey(u == Util.WordLeft ? "Left" : "Right", Mods | Mods.Ctrl));
                break;
            case Util.DeleteWord: FinishAll(); fx.Add(new DeleteWordsBackward(1)); break;
            case Util.Clipboard: FinishAll(); fx.Add(new Utility(Util.Clipboard)); break; // the shell opens the clipboard panel
            case Util.EmojiSearch:
                FinishAll();
                search = "";
                stack.Clear(); // the letters, to type the search with
                EmitLayer();
                ShowSearch();
                break;
            default: FinishAll(); fx.Add(new Utility(u)); break; // the platform does the rest
        }
    }

    /// <summary>What a code-typing composer (Morse) commits, with Shift or caps applied; a bare space leaves Shift on.</summary>
    string Shifted(string commit) => Composer is { ShiftsOutput: true } && commit.Any(char.IsLetter) ? ApplyShift(commit) : commit;

    string ApplyShift(string text)
    {
        if (CapsWord && !Layout.Shifted.ContainsKey(text)) return Words.Upper(text, Layout.Language);
        if (!Shift && !Caps) return text;
        var upper = Layout.Shifted.TryGetValue(text, out var over) ? over : Words.Upper(text, Layout.Language);
        if (Shift && !Caps) { Shift = autoShift = false; fx.Add(new Redraw()); }
        return upper;
    }

    void SendKeyWithMods(string code)
    {
        fx.Add(new SendKey(code, Mods));
        (autoSpace, tail) = (false, ""); // Ctrl+V and friends
        if (oneShot != Mods.None) { oneShot = Mods.None; fx.Add(new Redraw()); }
    }

    bool Tracking => Composer is null && Suggest is not null && (Effective.Suggestions || Effective.Autocorrect || Effective.Swipe);

    void Type(string text)
    {
        if (hex is not null) { var c = hex.Input(text, now); if (hex.Done) hex = null; CommitText(c); if (hex is not null) fx.Add(new SetComposing(hex.Composing)); return; }
        if (Composer is not null) { EmitComposer(Composer.Input(text, now)); return; }
        if (autoSpace && Effective.SmartPunctuation && text is "." or "," or "!" or "?" or ";" or ":")
        {
            fx.Add(new DeleteText(1)); // "word " + "." -> "word. "
            CommitText(text + " ");
            return; // autoSpace stays on: "..." and a following space work the same way
        }
        autoSpace = false;
        bool wordish = text.All(Words.IsWordChar) || (word.Length > 0 && text.All(Words.IsApostrophe));
        if (Tracking && wordish)
        {
            if (swiped) { var w = word; CommitText(w + " "); word = ""; WordDone(w); predicted = false; }
            word += text;
            swiped = false;
            fx.Add(new SetComposing(word));
            UpdateSuggestions();
            return;
        }
        FinishAll();
        CommitText(text);
    }

    void Space()
    {
        if (hex is not null || Composer is not null) { Type(" "); return; }
        bool quick = now - lastSpaceMs < 1000;
        lastSpaceMs = now;
        if (word.Length == 0 && Effective.SmartPunctuation)
        {
            if (autoSpace) { autoSpace = false; return; } // the suggestion already added the space
            if (quick && tail.Length >= 2 && tail[^1] == ' ' && char.IsLetterOrDigit(tail[^2]) && !Words.IsNoSpaceLanguage(Layout.Language))
            {
                fx.Add(new DeleteText(1));
                CommitText(". ");
                prevWord = "";
                return;
            }
        }
        if (word.Length == 0) { CommitText(" "); return; }
        // A reopened word only changes when a suggestion is picked: space keeps it as it was and inserts a space,
        // so tapping after "hello" in "hello world" and typing " big" gives "hello big world".
        bool reopened = spaceFollows;
        spaceFollows = false;
        var final = reopened ? word : Suggest!.WordEnded(word, Effective.Autocorrect && !swiped && ShortcutFor(word) is null); // "brb" stays brb
        if (reopened) Suggest?.ForgetRevert();
        if (final != word && Counting) Stats.Corrections++;
        Learn(final);
        CommitWord(final);
        (word, swiped) = ("", false);
        WordDone(final);
    }

    void Backspace()
    {
        if (hex is not null)
        {
            if (!hex.Backspace()) hex = null;
            fx.Add(new SetComposing(hex?.Composing ?? ""));
        }
        else if (Composer is not null && Composer.Backspace()) EmitComposer("");
        else if (word.Length > 0)
        {
            var g = Words.Graphemes(word);
            word = string.Concat(g.Take(g.Count - 1));
            swiped = false;
            fx.Add(new SetComposing(word));
            UpdateSuggestions();
        }
        else if (Suggest?.TakeRevert() is var (corrected, original))
        {
            fx.Add(new DeleteText(corrected.Length + 1)); // the correction and its space
            word = original;
            Learn(original, confirmed: true); // the user meant it
            fx.Add(new SetComposing(word));
            UpdateSuggestions();
        }
        else { fx.Add(new DeleteBackward()); tail = ""; }
    }

    void KanaCycle()
    {
        if (Composer is KanaKanji kk && kk.CycleLast()) { EmitComposer(""); return; }
        if (lastCommitted.Length == 0) return;
        char last = lastCommitted[^1], next = Kana.Cycle(last);
        if (next == last) return;
        fx.Add(new DeleteText(1));
        CommitText(next.ToString());
    }

    void SwipeWord(Gesture g)
    {
        var words = geometry is not null && Suggest is not null && Effective.Swipe && Composer is null
            ? Swipe.Decode(g.Path, geometry, Suggest.Dictionary) : [];
        if (words.Count == 0) { Act(g.Key.Tap); return; }
        if (word.Length > 0) { var w = word; CommitText(w + " "); word = ""; WordDone(w); }
        predicted = false; // the strip shows this swipe's candidates
        var lang = Layout.Language;
        words = Caps || CapsWord ? [.. words.Select(w => Words.Upper(w, lang))]
            : Shift ? [.. words.Select(w => Words.Upper(w[..1], lang) + w[1..])] : words; // shift capitalizes, not SHOUTS
        if (Shift && !Caps) { Shift = autoShift = false; fx.Add(new Redraw()); }
        word = words[0];
        if (Counting) Stats.Swiped++;
        (swiped, showingClips) = (true, false);
        fx.Add(new SetComposing(word));
        suggestions = words;
        fx.Add(new Suggestions(words, 0));
    }

    /// <summary>Commits a finished word and its space; a picked fix for a reopened word steps over the space that's already there.</summary>
    void CommitWord(string w)
    {
        if (!spaceFollows) { CommitText(w + " "); return; }
        spaceFollows = false;
        CommitText(w);
        fx.Add(new MoveCursor(1));
        tail = w + " ";
    }

    /// <summary>A word was committed with its space: learn the pair it makes, then predict what comes next.</summary>
    void WordDone(string w)
    {
        if (!IsWord(w)) { prevWord = ""; SetSuggestions([]); return; }
        if (Counting) Stats.Words++;
        Say(w, Echo.Words);
        if (prevWord.Length > 0 && Effective.Learning) Suggest?.Dictionary.LearnPair(prevWord, w);
        prevWord = w;
        var next = Effective.Suggestions && Effective.Predictions && Suggest is not null ? Suggest.Dictionary.Next(w) : [];
        SetSuggestions(next);
        predicted = next.Count > 0;
    }

    (string Shown, string Template)? shortcutShown; // the strip's shortcut phrase, as shown and as written

    (string Text, int CursorBack) Expand(string template) =>
        Template.Expand(template, Clock(), Layout.Language, Effective.Clipboard && !Incognito && clips.Count > 0 && now - clips[0].Ms < ClipMs ? clips[0].Text : null);

    /// <summary>Types a template's text and suffix (a shortcut's space), then moves the cursor back to its {cursor}.</summary>
    void TypeTemplate(string template, string suffix)
    {
        FinishAll();
        var (text, back) = Expand(template);
        CommitText(text + suffix);
        if (back > 0) fx.Add(new MoveCursor(-(back + suffix.Length)));
        (autoSpace, tail) = (false, "");
    }

        void Say(string text, Echo when)
    {
        if (settings.Echo == when && !sensitive && text.Length > 0) fx.Add(new Speak(text, Layout.Language));
    }

    /// <summary>The text shortcut's phrase for a typed word (any case), or null.</summary>
    string? ShortcutFor(string w) =>
        settings.Shortcuts.FirstOrDefault(kv => Words.Lower(kv.Key, Layout.Language) == Words.Lower(w, Layout.Language)).Value is { Length: > 0 } p ? p : null;

    void UpdateSuggestions()
    {
        if (!Effective.Suggestions || Suggest is null || word.Length == 0) { SetSuggestions([]); return; }
        var list = Suggest.For(word);
        int highlight = -1;
        if (Effective.Autocorrect && !Words.IsNoSpaceLanguage(Layout.Language) && Suggest.Correction(word) is { } fix)
        {
            highlight = list.IndexOf(fix);
            if (highlight < 0) { list.Insert(0, fix); highlight = 0; if (list.Count > 3) list.RemoveAt(3); }
        }
        // A text shortcut offers its phrase first: "brb" → "be right back".
        shortcutShown = null;
        if (ShortcutFor(word) is { } template)
        {
            var phrase = Expand(template).Text;
            shortcutShown = (phrase, template);
            if (char.IsUpper(word[0]) && phrase.Length > 0) shortcutShown = (phrase = Words.Upper(phrase[..1], Layout.Language) + phrase[1..], Words.Upper(template[..1], Layout.Language) + template[1..]); // "Brb" at a sentence start
            list.Remove(phrase);
            list.Insert(0, phrase);
            highlight = -1; // space keeps a shortcut key as typed, so nothing is the autocorrect pick
            if (list.Count > 3) list.RemoveAt(3);
        }
        // An English word that names an emoji offers it last: "pizza" 🍕.
        if (Words.PrimaryTag(Layout.Language) == "en" && Emoji.For(word) is { } emoji && !list.Contains(emoji))
        {
            if (list.Count >= 3) list.RemoveAt(highlight == 2 ? 1 : 2); // never the autocorrect pick
            if (highlight == 2) highlight = 1;
            list.Add(emoji);
        }
        (suggestions, showingClips) = (list, false);
        fx.Add(new Suggestions(list, highlight));
    }

    void SetSuggestions(List<string> list)
    {
        showingClips = false;
        suggestions = list;
        fx.Add(new Suggestions(list));
    }

    /// <summary>One use of a word; a new one is learned on its second use, or at once when <paramref name="confirmed"/>.</summary>
    void Learn(string w, bool confirmed = false)
    {
        if (Effective.Learning && IsWord(w)) Suggest?.Dictionary.Learn(w, confirmed: confirmed);
    }

    /// <summary>Letters (and apostrophes): what the dictionary may learn. Not an emoji picked from the strip.</summary>
    static bool IsWord(string w) => w.Length > 0 && w.All(c => Words.IsWordChar(c) || Words.IsApostrophe(c));

    void CommitText(string text)
    {
        if (text.Length == 0) return;
        fx.Add(new Commit(text));
        if (Counting) Stats.Characters += text.Length;
        lastCommitted = text;
        tail = (tail + text)[Math.Max(0, tail.Length + text.Length - 4)..];
    }

    void EmitComposer(string commit)
    {
        CommitText(Shifted(commit));
        var composing = Composer!.Composing;
        if (composing.Length > 0 || commit.Length == 0) fx.Add(new SetComposing(composing));
        SetSuggestions([.. Composer.Candidates]);
    }

    /// <summary>Commits whatever is pending (hex, composer, word) as-is.</summary>
    void FinishAll()
    {
        if (hex is not null) { CommitText(hex.Flush()); hex = null; }
        if (Composer is not null && Composer.Composing.Length > 0) { CommitText(Shifted(Composer.Flush())); SetSuggestions([]); }
        spaceFollows = false;
        if (word.Length > 0)
        {
            Learn(word);
            fx.Add(new FinishComposing());
            lastCommitted = word;
            tail = word;
            (word, swiped) = ("", false);
            SetSuggestions([]);
        }
    }

    void SwitchLayer(LayerAction l)
    {
        switch (l.Mode)
        {
            case LayerMode.MO: return; // handled as a hold by Behaviors
            case LayerMode.TG:
                int i = stack.FindLastIndex(e => e.Id == l.Target);
                if (i >= 0) stack.RemoveAt(i); else stack.Add((l.Target, LayerMode.TG));
                break;
            case LayerMode.TO:
                stack.Clear();
                if (l.Target != Layout.Layers[0].Id) stack.Add((l.Target, LayerMode.TO));
                break;
            case LayerMode.OSL: stack.Add((l.Target, LayerMode.OSL)); break;
        }
        EmitLayer();
    }

    void EmitLayer()
    {
        if (Layer.Id == shownLayer) return;
        if (recentStale && Layer.Id == "emoji" && Emoji.IsRecentPage(Layer)) { Emoji.FillRecent(Layer, settings.RecentEmoji); recentStale = false; }
        shownLayer = Layer.Id;
        Scroll = 0;
        if (Layer.Scroll is { } area) MarkSection(area);
        fx.Add(new ShowLayout(LayoutIndex, shownLayer));
    }

    void NextLayout()
    {
        var enabled = Effective.EnabledLayouts;
        var order = Enumerable.Range(0, Layouts.Count).Where(i => enabled.Count == 0 || enabled.Contains(Layouts[i].Name))
            .OrderBy(i => enabled.Count == 0 ? i : enabled.IndexOf(Layouts[i].Name)).ToList();
        if (order.Count == 0) return;
        int pos = order.IndexOf(LayoutIndex);
        SwitchLayout(order[(pos + 1) % order.Count]);
    }

    void SwitchLayout(int index)
    {
        FinishAll();
        LayoutIndex = Math.Clamp(index, 0, Layouts.Count - 1);
        stack.Clear();
        (Shift, Caps, oneShot, held, autoShift, autoSpace) = (false, false, Mods.None, Mods.None, false, false);
        (drawable, search) = (null, null);
        Load();
        shownLayer = "";
        EmitLayer();
    }
}

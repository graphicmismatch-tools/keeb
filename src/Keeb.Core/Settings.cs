namespace Keeb.Core;

public enum Feature { Suggestions, Autocorrect, Swipe, Flick, LongPress, Learning, Haptics, Sound, KeyPreview, SpaceTrackpad, Behaviors, AutoCaps, SmartPunctuation, Predictions, Clipboard }

/// <summary>One-handed mode: which side the narrowed keys hug.</summary>
public enum Hand { Off, Left, Right }
/// <summary>Spoken echo: say each character typed, or each word when it's finished.</summary>
public enum Echo { Off, Characters, Words }
/// <summary>How sure autocorrect must be before it changes a word.</summary>
public enum Strength { Mild, Normal, Strong }
/// <summary>When the keys split into two halves with a gap in the middle.</summary>
public enum SplitMode { Off, Landscape, Always }

/// <summary>Settings for one app (by package name): its own layout, and features turned on or off there.</summary>
public sealed class AppProfile
{
    /// <summary>The layout to switch to in this app; null keeps the one in use.</summary>
    public string? Layout { get; set; }
    /// <summary>Features on or off in this app, over the main switches. Password fields still turn the private ones off.</summary>
    public Dictionary<Feature, bool> Features { get; set; } = [];
}

public sealed class Settings
{
    public bool Suggestions { get; set; } = true;
    public bool Autocorrect { get; set; } = true;
    /// <summary>Mild only fixes clear typos; Strong also fixes less certain ones (Suggest.Threshold).</summary>
    public Strength AutocorrectStrength { get; set; } = Strength.Normal;
    /// <summary>Words autocorrect leaves as typed, in any case: names, slang, jargon.</summary>
    public List<string> NeverCorrect { get; set; } = [];
    public bool Swipe { get; set; } = true;
    public bool Flick { get; set; } = true;
    public bool LongPress { get; set; } = true;
    public bool Learning { get; set; } = true;
    public bool Haptics { get; set; } = true;
    public bool Sound { get; set; }
    /// <summary>Vibration per keypress in ms; 0 uses the system's keyboard tap.</summary>
    public int VibrationMs { get; set; }
    /// <summary>Key click volume, 0.05 to 1; 0 uses the system's level.</summary>
    public float SoundVolume { get; set; }
    public bool KeyPreview { get; set; } = true;
    public bool SpaceTrackpad { get; set; } = true;
    public bool Behaviors { get; set; } = true;
    /// <summary>Shift on at the start of a sentence, where the field asks for it.</summary>
    public bool AutoCaps { get; set; } = true;
    /// <summary>Double space types ". ", and punctuation after a picked suggestion goes before its space.</summary>
    public bool SmartPunctuation { get; set; } = true;
    /// <summary>After a word, suggest the next one: from the bundled word pairs and the pairs you type.</summary>
    public bool Predictions { get; set; } = true;
    /// <summary>Remember recent copies (in memory, for an hour) for the clipboard key.</summary>
    public bool Clipboard { get; set; } = true;
    /// <summary>Space around every key's face in dp; layouts and keys can override it (Layout.KeyMargin, Key.Margin).</summary>
    /// <summary>Draw the key preview over the pressed key instead of above it.</summary>
    public bool KeyPreviewOnKey { get; set; }
    public float KeyMargin { get; set; } = 3;
    /// <summary>Keyboard height as a multiple of the normal one (about a third of the screen upright).</summary>
    public float Height { get; set; } = 1;
    /// <summary>One-handed mode: the keys shrink to OneHandedWidth of the screen and hug this side.</summary>
    public Hand OneHanded { get; set; }
    /// <summary>Share of the width the keys take in one-handed mode, 0.5 to 1.</summary>
    public float OneHandedWidth { get; set; } = 0.8f;
    /// <summary>Split the keys into two halves, for thumbs on a wide screen.</summary>
    public SplitMode Split { get; set; }
    /// <summary>The gap between the halves, in key widths.</summary>
    public float SplitGap { get; set; } = 2;
    /// <summary>Switch-access scanning (Scanner): a highlight steps through rows, then keys; a tap anywhere or a switch picks.</summary>
    public bool Scanning { get; set; }
    /// <summary>Time the scanning highlight stays on each row or key.</summary>
    public int ScanMs { get; set; } = 1000;
    /// <summary>Spoken echo through the phone's text-to-speech; never in password fields.</summary>
    public Echo Echo { get; set; }
    /// <summary>Draw touches on the keys: the path, the flick distance and angle zones, and what the last touch counted as.</summary>
    public bool ShowTouches { get; set; }
    /// <summary>Holding a letter types its capital (AutoShift.Add).</summary>
    public bool AutoShift { get; set; }
    /// <summary>
    /// GIF search on GIPHY from the GIF panel. Off by default: it's the one feature that goes online, and it sends the
    /// search words to GIPHY. Never in password fields or incognito.
    /// </summary>
    public bool OnlineGifs { get; set; }
    /// <summary>The user's own GIPHY API key (developers.giphy.com); online search needs one.</summary>
    public string? GiphyKey { get; set; }
    /// <summary>
    /// A folder on the phone the user picked (an Android document-tree URI) whose GIFs get their own tab in the GIF
    /// panel. keeb only reads it, and only while that panel is open.
    /// </summary>
    public string? GifFolder { get; set; }
    /// <summary>Gboard-style toolbar: settings, clipboard and incognito buttons in the suggestion row while it has nothing else to show.</summary>
    public bool Toolbar { get; set; } = true;
    /// <summary>A row of digits above the letters on every layout that has none (NumberRow.Add).</summary>
    public bool NumberRow { get; set; }
    /// <summary>Space inside every key's face around its label in dp; layouts and keys can override it.</summary>
    public float KeyPadding { get; set; }
    /// <summary>Label sizes for every key; layouts and keys can override each part.</summary>
    public LabelScale? LabelScale { get; set; }

    // Gesture tuning. Distances are in key widths (1 = one plain key).
    /// <summary>How far a drag must go to count as a flick (and to start the space-bar cursor or backspace drag).</summary>
    public float FlickDistance { get; set; } = 0.35f;
    /// <summary>How far a flick must go to be a long flick.</summary>
    public float LongFlickDistance { get; set; } = 0.9f;
    /// <summary>How much a path must turn, in degrees, to be a circle. Lower is easier; below ~200 out-and-back flicks become circles.</summary>
    public float CircleDegrees { get; set; } = 270;
    /// <summary>Hold time before a long-press popup opens or backspace starts repeating.</summary>
    public int LongPressMs { get; set; } = 400;
    /// <summary>Time between repeats while backspace is held.</summary>
    public int RepeatMs { get; set; } = 50;
    /// <summary>Drag per cursor step on the space bar, and per word on the backspace drag.</summary>
    public float TrackpadStep { get; set; } = 0.3f;

    /// <summary>Text shortcuts: typing the key ("brb", any case) offers its phrase first in the suggestion strip.</summary>
    public Dictionary<string, string> Shortcuts { get; set; } = [];
    /// <summary>The recorded dynamic macro (@macrorecord), one action per entry in ActionSyntax ("h", "@enter").</summary>
    public List<string> Macro { get; set; } = [];
    /// <summary>Emoji (and kaomoji) last typed from the emoji pages, newest first; never from password fields or incognito.</summary>
    public List<string> RecentEmoji { get; set; } = [];
    /// <summary>Per-app settings, by package name ("com.termux").</summary>
    public Dictionary<string, AppProfile> AppProfiles { get; set; } = [];
    /// <summary>Layout names that the globe key cycles through, in order. Empty means all loaded layouts.</summary>
    public List<string> EnabledLayouts { get; set; } = [];
    /// <summary>Second language whose dictionary is merged with the active layout's language, e.g. "de". Null means off.</summary>
    public string? BilingualWith { get; set; }
    /// <summary>Keyboard and app colors: "auto" (light/dark with the system), a preset name (Themes.Presets), or "custom".</summary>
    public string ThemeName { get; set; } = Themes.Auto;
    /// <summary>The colors used when ThemeName is "custom".</summary>
    public Theme? CustomTheme { get; set; }

    public bool this[Feature f]
    {
        get => f switch
        {
            Feature.Suggestions => Suggestions, Feature.Autocorrect => Autocorrect, Feature.Swipe => Swipe,
            Feature.Flick => Flick, Feature.LongPress => LongPress, Feature.Learning => Learning,
            Feature.Haptics => Haptics, Feature.Sound => Sound, Feature.KeyPreview => KeyPreview,
            Feature.SpaceTrackpad => SpaceTrackpad, Feature.Behaviors => Behaviors,
            Feature.AutoCaps => AutoCaps, Feature.SmartPunctuation => SmartPunctuation, Feature.Predictions => Predictions, Feature.Clipboard => Clipboard,
            _ => throw new ArgumentOutOfRangeException(nameof(f)),
        };
        set
        {
            switch (f)
            {
                case Feature.Suggestions: Suggestions = value; break;
                case Feature.Autocorrect: Autocorrect = value; break;
                case Feature.Swipe: Swipe = value; break;
                case Feature.Flick: Flick = value; break;
                case Feature.LongPress: LongPress = value; break;
                case Feature.Learning: Learning = value; break;
                case Feature.Haptics: Haptics = value; break;
                case Feature.Sound: Sound = value; break;
                case Feature.KeyPreview: KeyPreview = value; break;
                case Feature.SpaceTrackpad: SpaceTrackpad = value; break;
                case Feature.Behaviors: Behaviors = value; break;
                case Feature.AutoCaps: AutoCaps = value; break;
                case Feature.SmartPunctuation: SmartPunctuation = value; break;
                case Feature.Predictions: Predictions = value; break;
                case Feature.Clipboard: Clipboard = value; break;
                default: throw new ArgumentOutOfRangeException(nameof(f));
            }
        }
    }

    /// <summary>
    /// The settings to actually use for the current field: the app's profile over the main switches, then password,
    /// no-suggestion and no-personalized-learning fields force suggestions, autocorrect, swipe (which needs the
    /// dictionary), learning and clipboard history off.
    /// </summary>
    public Settings Effective(bool inputIsSensitive, string? app = null)
    {
        var s = (Settings)MemberwiseClone();
        if (app is not null && AppProfiles.TryGetValue(app, out var profile))
            foreach (var (f, on) in profile.Features) s[f] = on;
        s.EnabledLayouts = [.. EnabledLayouts];
        s.Macro = [.. Macro];
        s.Shortcuts = new(Shortcuts);
        s.NeverCorrect = [.. NeverCorrect];
        s.RecentEmoji = [.. RecentEmoji];
        s.CustomTheme = CustomTheme?.Clone();
        if (inputIsSensitive) s.Suggestions = s.Autocorrect = s.Swipe = s.Learning = s.Clipboard = false;
        return s;
    }
}

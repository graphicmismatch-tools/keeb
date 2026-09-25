namespace Keeb.Core;

public enum Feature { Suggestions, Autocorrect, Swipe, Flick, LongPress, Learning, Haptics, Sound, KeyPreview, SpaceTrackpad, Behaviors }

public sealed class Settings
{
    public bool Suggestions { get; set; } = true;
    public bool Autocorrect { get; set; } = true;
    public bool Swipe { get; set; } = true;
    public bool Flick { get; set; } = true;
    public bool LongPress { get; set; } = true;
    public bool Learning { get; set; } = true;
    public bool Haptics { get; set; } = true;
    public bool Sound { get; set; }
    public bool KeyPreview { get; set; } = true;
    public bool SpaceTrackpad { get; set; } = true;
    public bool Behaviors { get; set; } = true;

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
                default: throw new ArgumentOutOfRangeException(nameof(f));
            }
        }
    }

    /// <summary>
    /// The settings to actually use for the current field. Password, no-suggestion and no-personalized-learning
    /// fields force suggestions, autocorrect, swipe (which needs the dictionary) and learning off.
    /// </summary>
    public Settings Effective(bool inputIsSensitive)
    {
        var s = (Settings)MemberwiseClone();
        s.EnabledLayouts = [.. EnabledLayouts];
        s.CustomTheme = CustomTheme?.Clone();
        if (inputIsSensitive) s.Suggestions = s.Autocorrect = s.Swipe = s.Learning = false;
        return s;
    }
}

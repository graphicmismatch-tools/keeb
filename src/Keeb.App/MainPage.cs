using Keeb.Core;
using Layout = Keeb.Core.Layout;

namespace Keeb.App;

/// <summary>Settings: setup, look, features, which layouts the globe key cycles, dictionaries, notices.</summary>
public sealed class MainPage : ContentPage
{
    public static readonly Store Store = new(FileSystem.AppDataDirectory);
    Settings settings = Store.LoadSettings();
    VerticalStackLayout layoutList = []; // the open Languages page's list, refreshed when layouts change
    readonly VerticalStackLayout setup = [];
    readonly VerticalStackLayout menu = [];
    ContentView gestures = new();

    static readonly Dictionary<Feature, (string Title, string? Help, string Icon)> FeatureText = new()
    {
        [Feature.Suggestions] = ("Suggestions", "Word suggestions above the keys", "menu_book"),
        [Feature.Autocorrect] = ("Autocorrect", "Fix typos on space; backspace undoes it", "spellcheck"),
        [Feature.Swipe] = ("Swipe typing", "Slide across letters to type a word", "swipe"),
        [Feature.Flick] = ("Flick keys", "Drag outward on flick keys for more characters", "tune"),
        [Feature.LongPress] = ("Long-press popups", "Hold a key for accents and symbols", "more_vert"),
        [Feature.Learning] = ("Learn new words", "Remember words you use (never in password fields)", "save"),
        [Feature.Haptics] = ("Vibrate on keypress", null, "vibration"),
        [Feature.Sound] = ("Sound on keypress", null, "volume_up"),
        [Feature.KeyPreview] = ("Key preview", "Show the letter above your finger", "visibility"),
        [Feature.SpaceTrackpad] = ("Space bar cursor", "Slide on space to move the cursor", "arrow_forward"),
        [Feature.Behaviors] = ("Advanced key behaviors", "Mod-tap, tap-dance, combos and leader keys", "layers"),
        [Feature.AutoCaps] = ("Auto-capitalize", "Capitals at the start of a sentence", "match_case"),
        [Feature.Predictions] = ("Next-word predictions", "Suggest the next word after a space", "arrow_forward"),
        [Feature.Clipboard] = ("Clipboard history", "Keep your last 20 copies for an hour, in memory only. Never in password fields", "content_paste"),
        [Feature.SmartPunctuation] = ("Smart punctuation", "Double space types a period; punctuation after a suggestion replaces its space", "edit"),
    };

    public MainPage()
    {
        Title = "keeb";
        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new(16, 4, 16, 32), Spacing = 8,
                Children =
                {
                    new Label { Text = "Your keyboard, your layout. Everything stays on this phone.", StyleClass = ["muted"], Margin = new(4, 0, 4, 8) },
                    setup,
                    menu,
                },
            },
        };
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        settings = Store.LoadSettings();
        Look.Apply(settings); // also repaints the system bars once the activity exists
        RefreshSetup();
        RefreshMenu();
    }

    // ---- The main menu: one row per topic, each with a summary of what's set ----

    static string OnOff(bool on) => on ? "on" : "off";

    void RefreshMenu()
    {
        var s = settings;
        var cycle = s.EnabledLayouts.Where(Store.LayoutNames.Contains).ToList();
        menu.Clear();
        menu.Add(UI.Header("Keyboard"));
        menu.Add(UI.Card(
            UI.Nav("language", "Languages & layouts", cycle.Count > 0 ? string.Join(", ", cycle) : "qwerty", LanguagesPage),
            UI.Divider(),
            UI.Nav("palette", "Theme", ThemePage.DisplayName(s.ThemeName), async () => await Navigation.PushAsync(new ThemePage())),
            UI.Divider(),
            UI.Nav("keyboard", "Look & feel", $"Height {s.Height:0.##} · toolbar {OnOff(s.Toolbar)} · number row {OnOff(s.NumberRow)}", LookPage)));
        menu.Add(UI.Header("Typing"));
        menu.Add(UI.Card(
            UI.Nav("spellcheck", "Text correction", s.Autocorrect ? $"Autocorrect: {s.AutocorrectStrength.ToString().ToLowerInvariant()} · predictions {OnOff(s.Predictions)}" : "Autocorrect off", CorrectionPage),
            UI.Divider(),
            UI.Nav("gesture", "Gestures & swiping", $"Swipe {OnOff(s.Swipe)} · space bar cursor {OnOff(s.SpaceTrackpad)}", GesturesPage),
            UI.Divider(),
            UI.Nav("vibration", "Sound & vibration", $"Vibration {OnOff(s.Haptics)} · sound {OnOff(s.Sound)}", FeedbackPage),
            UI.Divider(),
            UI.Nav("mood", "Emoji & GIFs", $"{Store.Gifs().Count} GIFs of your own{(s.GifFolder is null ? "" : " · a GIF folder")} · online search {OnOff(s.OnlineGifs)}", GifsPage),
            UI.Divider(),
            UI.Nav("content_paste", "Clipboard & privacy", $"Clipboard history {OnOff(s.Clipboard)}", PrivacyPage),
            UI.Divider(),
            UI.Nav("accessibility_new", "Accessibility", s.Scanning ? "Switch scanning on" : s.Echo != Echo.Off ? $"Spoken echo: {s.Echo.ToString().ToLowerInvariant()}" : "Spoken echo, switch scanning, large print", AccessibilityPage)));
        menu.Add(UI.Header("More"));
        menu.Add(UI.Card(
            UI.Nav("library_books", "Dictionaries", "Import word lists and conversion dictionaries", DictionariesPage),
            UI.Divider(),
            UI.Nav("tune", "Advanced", "Key behaviors, per-app settings, statistics", AdvancedPage),
            UI.Divider(),
            UI.Nav("backup", "Backup & restore", "Everything in one file you keep", BackupPage),
            UI.Divider(),
            UI.Nav("info", "About", $"keeb {AppInfo.VersionString} · privacy, licenses", AboutPage)));
    }

    /// <summary>A settings page: a title and its cards, scrolling, with the same margins as the main page.</summary>
    Task Push(string title, params View[] content)
    {
        var body = new VerticalStackLayout { Padding = new(16, 4, 16, 32), Spacing = 8 };
        foreach (var v in content) body.Add(v);
        var page = new ContentPage { Title = title, Content = new ScrollView { Content = body } };
        // Back from a page that saves on its own (Theme): pick up its changes, so this page's next save keeps them.
        page.Appearing += (_, _) => settings = Store.LoadSettings();
        return Navigation.PushAsync(page);
    }

    View FeatureToggle(Feature f)
    {
        var (title, help, icon) = FeatureText[f];
        return UI.Toggle(title, help, settings[f], on => { settings[f] = on; Save(); }, icon);
    }

    // ---- The pages ----

    Task LanguagesPage()
    {
        layoutList = [];
        RefreshLayouts();
        var bilingual = new Entry { Placeholder = "e.g. de", Text = settings.BilingualWith, WidthRequest = 90 };
        bilingual.Unfocused += (_, _) => { settings.BilingualWith = string.IsNullOrWhiteSpace(bilingual.Text) ? null : bilingual.Text.Trim(); Save(); };
        var page = Push("Languages & layouts",
            UI.IconLine("language", "Tap a language for its layouts. The ones you check are on this key, in the order you check them."),
            UI.Card(layoutList),
            UI.Header("Add a layout"),
            UI.Card(
                UI.Nav("add", "New layout", "Start from qwerty and edit it", () => NewLayout()),
                UI.Divider(),
                UI.Nav("upload_file", "Import a file", "A keeb layout (.json) or keyboard-layout-editor.com data", ImportLayout),
                UI.Divider(),
                UI.Nav("upload_file", "From QR pictures", "Screenshots or photos of a layout's QR codes", ImportQr)),
            UI.Header("Suggestions"),
            UI.Card(UI.Row("Second language", "Also suggest words from this language", bilingual, "translate")));
        return page;
    }

    Task LookPage()
    {
        return Push("Look & feel",
            UI.Card(
                UI.Nav("palette", "Theme", ThemePage.DisplayName(settings.ThemeName), async () => await Navigation.PushAsync(new ThemePage())),
                UI.Divider(),
                UI.Row("Keyboard height", "1 is normal, 0.6 to 1.6", Number(settings.Height, 0.6f, 1.6f, v => settings.Height = v), "keyboard"),
                UI.Toggle("Toolbar", "Settings, clipboard and incognito above the keys while there are no suggestions", settings.Toolbar, on => { settings.Toolbar = on; Save(); }, "apps"),
                UI.Toggle("Number row", "Digits above the letters, on every layout without them", settings.NumberRow, on => { settings.NumberRow = on; Save(); }, "dialpad")),
            UI.Header("Keys"),
            UI.Card(
                FeatureToggle(Core.Feature.KeyPreview),
                UI.Toggle("Preview on the key", "Over the key you're pressing, not above it", settings.KeyPreviewOnKey, on => { settings.KeyPreviewOnKey = on; Save(); }, "visibility"),
                UI.Row("Key margin", "Space around each key, in dp", Number(settings.KeyMargin, 0, 40, v => settings.KeyMargin = v), "open_with"),
                UI.Row("Key padding", "Space inside each key, in dp", Number(settings.KeyPadding, 0, 40, v => settings.KeyPadding = v), "open_with"),
                UI.Divider(),
                UI.Nav("text_fields", "Label sizes", "Legends, flick characters, hints, popups and preview", LabelSizes)),
            UI.Header("One-handed & split"),
            UI.Card(
                UI.Row("One-handed", "Narrower keys on one side, for your thumb", Choice(settings.OneHanded, v => settings.OneHanded = v), "keyboard"),
                UI.Row("One-handed width", "Share of the screen, 0.5 to 1", Number(settings.OneHandedWidth, 0.5f, 1, v => settings.OneHandedWidth = v), "keyboard"),
                UI.Row("Split keyboard", "Two halves with a gap, for two thumbs", Choice(settings.Split, v => settings.Split = v), "keyboard"),
                UI.Row("Split gap", "Between the halves, in key widths", Number(settings.SplitGap, 0, 10, v => settings.SplitGap = v), "keyboard")));
    }

    Task CorrectionPage()
    {
        var never = new Entry { Placeholder = "e.g. keeb, gonna", Text = string.Join(", ", settings.NeverCorrect), WidthRequest = 160 };
        never.Unfocused += (_, _) => { settings.NeverCorrect = [.. (never.Text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)]; Save(); };
        return Push("Text correction",
            UI.Header("Suggestions"),
            UI.Card(FeatureToggle(Core.Feature.Suggestions), FeatureToggle(Core.Feature.Predictions)),
            UI.Header("Corrections"),
            UI.Card(
                FeatureToggle(Core.Feature.Autocorrect),
                UI.Row("Autocorrect strength", "Mild fixes only clear typos; Strong also fixes less certain ones", Choice(settings.AutocorrectStrength, v => settings.AutocorrectStrength = v), "spellcheck"),
                UI.Row("Never correct", "Words to leave as typed, separated by commas", never, "spellcheck"),
                FeatureToggle(Core.Feature.AutoCaps),
                FeatureToggle(Core.Feature.SmartPunctuation)),
            UI.Header("Your words"),
            UI.Card(
                FeatureToggle(Core.Feature.Learning),
                UI.Divider(),
                UI.Nav("edit", "Text shortcuts", "Type “brb” and get “be right back”", Shortcuts),
                UI.Divider(),
                UI.Nav("save", "Learned words", "See or remove what keeb learned", LearnedWords),
                UI.Divider(),
                UI.Nav("delete", "Forget learned words", "Can't be undone", async () =>
                {
                    if (await DisplayAlertAsync("Forget learned words?", "This can't be undone.", "Forget", "Cancel")) Store.ForgetLearned();
                })));
    }

    Task GesturesPage()
    {
        gestures = new ContentView { Content = GestureCard() };
        return Push("Gestures & swiping",
            UI.Card(
                FeatureToggle(Core.Feature.Swipe),
                FeatureToggle(Core.Feature.SpaceTrackpad),
                FeatureToggle(Core.Feature.Flick),
                FeatureToggle(Core.Feature.LongPress),
                UI.Toggle("Hold for capitals", "Holding a letter types its capital", settings.AutoShift, on => { settings.AutoShift = on; Save(); }, "match_case")),
            UI.Header("Tuning"),
            UI.Muted("Distances are in key widths: 1 is one letter key."),
            gestures);
    }

    Task FeedbackPage()
    {
        return Push("Sound & vibration",
            UI.Card(
                FeatureToggle(Core.Feature.Haptics),
                UI.Row("Vibration length", "In ms. 0 uses the system's keyboard tap", Number(settings.VibrationMs, 0, 100, v => settings.VibrationMs = (int)v), "vibration"),
                UI.Divider(),
                FeatureToggle(Core.Feature.Sound),
                UI.Row("Click volume", "0.05 to 1. 0 uses the system's level", Number(settings.SoundVolume, 0, 1, v => settings.SoundVolume = v), "volume_up")));
    }

    Task PrivacyPage() => Push("Clipboard & privacy",
        UI.Card(FeatureToggle(Core.Feature.Clipboard)),
        UI.Muted("Long-press a copy in the clipboard row to pin it; pins stay until you unpin them. The incognito button (the mask, in the toolbar) stops learning and clipboard history until you tap it again."),
        UI.Header("Privacy"),
        UI.Card(
            UI.Row("Offline", "Nothing you type leaves this phone. The one exception, GIF search on GIPHY, is off unless you turn it on (Emoji & GIFs)", UI.Icon("check_circle", 24, "AccentText"), "shield"),
            UI.Row("Password fields", "No suggestions, learning, clipboard history or spoken echo there, whatever is set", UI.Icon("check_circle", 24, "AccentText"), "shield"),
            UI.Divider(),
            UI.Nav("visibility", "Privacy policy", "What keeb stores, and where", () => ShowText("Privacy", "PRIVACY.md"))));

    Task AccessibilityPage()
    {
        return Push("Accessibility",
            UI.Card(
                UI.Row("Spoken echo", "Say each character, or each word, with the phone's text-to-speech", Choice(settings.Echo, v => settings.Echo = v), "notifications_active"),
                UI.Divider(),
                UI.Toggle("Switch scanning", "For one switch: a highlight steps through rows, then keys. Tap anywhere, or press space, enter or a gamepad button, to pick", settings.Scanning, on => { settings.Scanning = on; Save(); }, "accessibility_new"),
                UI.Row("Scanning speed", "Milliseconds on each row or key", Number(settings.ScanMs, 250, 5000, v => settings.ScanMs = (int)v), "accessibility_new"),
                UI.Divider(),
                UI.Nav("text_fields", "Large print", "Bigger legends, hints, popups and preview", LabelSizes),
                UI.Divider(),
                UI.Nav("palette", "High-contrast themes", "high-contrast and high-contrast-light", async () => await Navigation.PushAsync(new ThemePage()))),
            UI.Muted("With TalkBack on, every key is read by name, and a key's accents and flicks are in TalkBack's actions menu."));
    }

    Task GifsPage()
    {
        var grid = new Grid { ColumnSpacing = 8, RowSpacing = 8, ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star), new(GridLength.Star)] };
        var count = UI.Muted("");
        void Fill()
        {
            grid.Clear();
            grid.RowDefinitions.Clear();
            var gifs = Store.Gifs();
            count.Text = gifs.Count == 0 ? "None yet. They show in the keyboard's GIF tab (on the emoji page)." : $"{gifs.Count} GIF{(gifs.Count == 1 ? "" : "s")}. Tap one to remove it.";
            for (int i = 0; i < gifs.Count; i++)
            {
                if (i % 3 == 0) grid.RowDefinitions.Add(new(GridLength.Auto));
                var path = gifs[i];
                var image = new Image { Source = ImageSource.FromFile(path), Aspect = Aspect.AspectFill, HeightRequest = 100, IsAnimationPlaying = true };
                SemanticProperties.SetDescription(image, "Your GIF");
                UI.Tap(image, async () =>
                {
                    if (await DisplayAlertAsync("Remove this GIF?", null, "Remove", "Cancel")) { Store.DeleteGif(path); Fill(); }
                });
                grid.Add(new Border { StyleClass = ["card"], Padding = 0, Content = image }, i % 3, i / 3);
            }
        }
        Fill();
        // A folder of GIFs on the phone, read in place: its own tab in the GIF panel.
        var folderCard = new VerticalStackLayout();
        async void FillFolder()
        {
            folderCard.Clear();
#if ANDROID
            var context = Platform.AppContext;
            if (settings.GifFolder is not { } tree)
            {
                folderCard.Add(UI.Nav("folder", "Choose a GIF folder", "Its GIFs get their own tab in the keyboard, and new ones show up as you save them", PickFolder));
                return;
            }
            folderCard.Add(UI.Muted("Looking in the folder…"));
            var (name, subtitle) = await Task.Run(() =>
            {
                bool readable = GifFolder.CanRead(context, tree);
                var name = (readable ? GifFolder.Name(context, tree) : null) ?? "Your folder";
                if (!readable) return (name, "keeb can't open it any more (after a restore, or its access was removed). Tap to choose it again");
                int n;
                try { n = GifFolder.List(context, tree).Count; } catch (Exception) { return (name, "Couldn't read it. Tap to choose it again"); }
                return (name, $"{(n >= GifFolder.Limit ? $"{n}+" : n.ToString())} GIF{(n == 1 ? "" : "s")}, subfolders included. Tap to choose another");
            });
            if (settings.GifFolder != tree) return; // changed meanwhile
            folderCard.Clear();
            folderCard.Add(UI.Nav("folder", name, subtitle, PickFolder));
            folderCard.Add(UI.Divider());
            folderCard.Add(UI.Flat("Stop using this folder", () =>
            {
                GifFolder.Release(context, tree);
                settings.GifFolder = null;
                Save();
                FillFolder();
            }));
#endif
        }
#if ANDROID
        async Task PickFolder()
        {
            if (await MainActivity.PickFolder() is not { } picked) return;
            try { GifFolder.Keep(Platform.AppContext, picked, settings.GifFolder); }
            catch (Java.Lang.SecurityException) { await DisplayAlertAsync("Couldn't use that folder", "Android didn't let keeb keep access to it. Try a folder in your phone's storage.", "OK"); return; }
            settings.GifFolder = picked.ToString();
            Save();
            FillFolder();
        }
#endif
        FillFolder();
        // Your own GIPHY key, pasted in: keeb ships none, and never fetches one.
        var key = new Entry
        {
            Placeholder = "Paste your GIPHY API key", Text = settings.GiphyKey, IsPassword = true, HorizontalOptions = LayoutOptions.Fill,
            IsSpellCheckEnabled = false, IsTextPredictionEnabled = false, Keyboard = Keyboard.Plain,
        };
        var status = UI.Muted("");
        void ShowStatus() => status.Text = settings.GiphyKey is { Length: > 4 } k
            ? $"Key saved (ends in {k[^4..]}).{(settings.OnlineGifs ? " GIPHY is in the keyboard's GIF tab." : " Turn on Search GIPHY to use it.")}"
            : "No key yet. Get a free one from GIPHY, copy it, and tap Paste.";
        async Task<bool> SetKey(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) { settings.GiphyKey = null; Save(); key.Text = ""; ShowStatus(); return true; }
            if (Giphy.CleanKey(text) is not { } clean)
            {
                await DisplayAlertAsync("That doesn't look like a GIPHY key", "A GIPHY API key is a run of letters and digits (usually 32). Copy it from your GIPHY dashboard and tap Paste.", "OK");
                key.Text = settings.GiphyKey;
                return false;
            }
            settings.GiphyKey = clean;
            Save();
            key.Text = clean;
            ShowStatus();
            return true;
        }
        key.Unfocused += async (_, _) => { if ((key.Text ?? "") != (settings.GiphyKey ?? "")) await SetKey(key.Text); };
        ShowStatus();
        var keyButtons = new HorizontalStackLayout
        {
            Spacing = 8,
            Children =
            {
                UI.Flat("Paste", async () =>
                {
                    var text = Clipboard.Default.HasText ? await Clipboard.Default.GetTextAsync() : null;
                    if (string.IsNullOrWhiteSpace(text)) { await DisplayAlertAsync("Nothing to paste", "Copy your GIPHY key first, then tap Paste.", "OK"); return; }
                    await SetKey(text);
                }),
                UI.Flat("Show", () => key.IsPassword = !key.IsPassword),
                UI.Flat("Remove", () => SetKey(null)),
                UI.Flat("Get a key", () => Launcher.Default.OpenAsync(Giphy.KeyPage)),
            },
        };
        return Push("Emoji & GIFs",
            UI.Header("Your GIFs"),
            UI.Card(
                UI.Nav("add", "Add GIFs", "From your files. They stay on this phone, in keeb's own storage", async () =>
                {
                    var picked = await FilePicker.Default.PickMultipleAsync(new PickOptions
                    {
                        PickerTitle = "GIFs",
                        FileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>> { [DevicePlatform.Android] = ["image/gif"] }),
                    });
                    int added = 0, refused = 0;
                    foreach (var f in picked ?? [])
                    {
                        if (f is null) continue;
                        try { using var st = await f.OpenReadAsync(); Store.AddGif(st); added++; }
                        catch (InvalidDataException) { refused++; }
                    }
                    if (refused > 0) await DisplayAlertAsync("Some weren't added", $"{refused} file{(refused == 1 ? " wasn't a GIF or was" : "s weren't GIFs or were")} over 20 MB.", "OK");
                    if (added > 0) Fill();
                }),
                count),
            grid,
            UI.Header("GIF folder"),
            UI.Card(folderCard),
            UI.Muted("keeb only reads the folder you pick, and only to show its GIFs in the keyboard; it never changes or uploads anything in it."),
            UI.Header("Online GIF search"),
            UI.Card(
                UI.Toggle("Search GIPHY", "Search and trending GIFs from GIPHY in the GIF tab. Off by default", settings.OnlineGifs, on =>
                {
                    settings.OnlineGifs = on;
                    Save();
                    ShowStatus();
                    if (on && settings.GiphyKey is null) key.Focus(); // it needs your key: paste it below
                }, "gif_box"),
                UI.Divider(),
                new Label { Text = "Your GIPHY API key" },
                UI.Muted("keeb doesn't come with one. Get your own free key at developers.giphy.com (sign in, then Create an API Key), copy it, and paste it here."),
                key,
                keyButtons,
                status,
                UI.Divider(),
                UI.Muted("This is the only part of keeb that goes online. When it's on, what you search for, and your key, go to GIPHY (api.giphy.com), and the GIFs come from there. Never in password fields or incognito. Everything else stays on this phone.")),
            UI.Header("Emoji"),
            UI.Card(UI.Row("Emoji, emoticons and GIFs", "Long-press the comma key to open them; the bar along the bottom switches between the three", new ContentView(), "mood")));
    }

    Task DictionariesPage() => Push("Dictionaries",
        UI.Card(
            UI.Nav("upload_file", "Import word list", "word<TAB>frequency, or AOSP .combined", ImportWordList),
            UI.Divider(),
            UI.Nav("upload_file", "Import SKK dictionary", "Japanese kana → kanji", () => ImportConversion("ja", "skk")),
            UI.Divider(),
            UI.Nav("upload_file", "Import CC-CEDICT", "Chinese pinyin", () => ImportConversion("zh-pinyin", "cedict"))),
        UI.Muted("An imported list replaces the built-in one for its language. Learned words and text shortcuts are under Text correction."));

    Task AdvancedPage() => Push("Advanced",
        UI.Card(
            FeatureToggle(Core.Feature.Behaviors),
            UI.Divider(),
            UI.Nav("apps", "Per-app settings", "A layout and switches for one app", AppProfiles),
            UI.Divider(),
            UI.Nav("bar_chart", "Typing statistics", "Speed, words, and what suggestions saved you", TypingStats)));

    Task BackupPage() => Push("Backup & restore",
        UI.Card(
            UI.Nav("ios_share", "Back up", "Settings, your layouts, imported lists, learned words and pinned clips, as one file", Backup),
            UI.Divider(),
            UI.Nav("upload_file", "Restore", "Replace everything with a backup", Restore)),
        UI.Muted("Anyone with the file can read your learned words: keep it somewhere private."));

    Task AboutPage() => Push("About",
        UI.Card(
            UI.Row("keeb", $"Version {AppInfo.VersionString}", new ContentView(), "keyboard"),
            UI.Divider(),
            UI.Nav("visibility", "Privacy policy", "Nothing leaves your phone", () => ShowText("Privacy", "PRIVACY.md")),
            UI.Divider(),
            UI.Nav("info", "License and notices", "MIT © graphicmismatch, plus bundled data and libraries", () => ShowText("Notices", "LICENSE", "THIRD_PARTY_NOTICES.md"))));

    /// <summary>Setup: the two steps until they're done, then a single "ready" line. Fields to try it either way.</summary>
    void RefreshSetup()
    {
        var (enabled, selected) = KeyboardStatus();
        setup.Clear();
        var tryIt = new Entry { Placeholder = "Try it here", Keyboard = Keyboard.Chat }; // sentence capitals, like a messaging app
        var password = new Entry { Placeholder = "Password field (no suggestions or learning)", IsPassword = true };
        if (enabled && selected)
            setup.Add(UI.Card(UI.Row("keeb is your keyboard", "Ready to type", UI.Icon("check_circle", 24, "AccentText"), "keyboard"), tryIt, password));
        else
            setup.Add(UI.Card(
                Step(1, "Turn on keeb", "In system keyboard settings", enabled, EnableKeyboard),
                UI.Divider(),
                Step(2, "Switch to keeb", "Pick it as your keyboard", selected, PickKeyboard),
                UI.Divider(),
                tryIt, password));
    }

    View Step(int n, string title, string help, bool done, Func<Task> act) =>
        done ? UI.Row(title, "Done", UI.Icon("check_circle", 24, "AccentText"))
             : UI.Row($"{n}. {title}", help, UI.Primary("Open", async () => { await act(); await Task.Delay(300); RefreshSetup(); }));

    static (bool Enabled, bool Selected) KeyboardStatus()
    {
#if ANDROID
        var ctx = Platform.AppContext;
        var imm = ctx.GetSystemService(Android.Content.Context.InputMethodService) as Android.Views.InputMethods.InputMethodManager;
        bool enabled = imm?.EnabledInputMethodList?.Any(i => i.PackageName == ctx.PackageName) == true;
        var current = Android.Provider.Settings.Secure.GetString(ctx.ContentResolver, Android.Provider.Settings.Secure.DefaultInputMethod);
        return (enabled, current?.StartsWith(ctx.PackageName + "/") == true);
#else
        return (false, false);
#endif
    }

    /// <summary>One row per language (a submenu with its layouts), saying how many of them are in the globe key's cycle.</summary>
    void RefreshLayouts()
    {
        layoutList.Clear();
        var cycle = settings.EnabledLayouts.Where(Store.LayoutNames.Contains).ToList();
        layoutList.Add(UI.IconLine("language", cycle.Count > 0 ? string.Join(" → ", cycle) : "qwerty (nothing checked yet)"));
        layoutList.Add(UI.Divider());
        bool first = true;
        foreach (var (lang, names) in Store.LayoutsByLanguage())
        {
            if (!first) layoutList.Add(UI.Divider());
            first = false;
            var (native, english) = Store.LanguageName(lang);
            int on = names.Count(settings.EnabledLayouts.Contains);
            var title = native == english ? native : $"{native} · {english}";
            var subtitle = names.Count == 1 ? names[0] : $"{names.Count} layouts";
            // How many are on the globe key: its icon and the count, before the chevron.
            var badge = new HorizontalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center };
            if (on > 0) { badge.Add(UI.Icon("language", 18, "Accent")); badge.Add(new Label { Text = on.ToString(), VerticalOptions = LayoutOptions.Center }); }
            badge.Add(UI.Icon("chevron_right", 24, "MutedText"));
            var row = UI.Row(title, subtitle, badge, on > 0 ? "check_circle" : "translate");
            SemanticProperties.SetDescription(row, $"{title}, {subtitle}{(on > 0 ? $", {on} on the globe key" : "")}");
            UI.Tap(row, () => LanguagePage(lang, title));
            layoutList.Add(row);
        }
    }

    /// <summary>A language's layouts: check them into the globe key's cycle, or open their options.</summary>
    Task LanguagePage(string lang, string title)
    {
        var list = new VerticalStackLayout();
        void Fill()
        {
            list.Clear();
            bool first = true;
            foreach (var name in Store.LayoutsByLanguage().FirstOrDefault(g => g.Language == lang).Layouts ?? [])
            {
                if (!first) list.Add(UI.Divider());
                first = false;
                list.Add(LayoutRow(name, Fill));
            }
        }
        Fill();
        var body = new VerticalStackLayout
        {
            Padding = new(16, 8, 16, 32), Spacing = 8,
            Children = { UI.IconLine("language", "The layouts you check are on this key, in the order you check them."), UI.Card(list) },
        };
        return Navigation.PushAsync(new ContentPage { Title = title, Content = new ScrollView { Content = body } });
    }

    View LayoutRow(string name, Action refresh)
    {
        var check = new CheckBox { IsChecked = settings.EnabledLayouts.Contains(name) };
        SemanticProperties.SetDescription(check, $"Use {name}");
        check.CheckedChanged += (_, e) =>
        {
            settings.EnabledLayouts.Remove(name);
            if (e.Value) settings.EnabledLayouts.Add(name);
            Save();
        };
        var nameLine = new HorizontalStackLayout { Spacing = 6, Children = { new Label { Text = name } } };
        if (Store.IsUserLayout(name)) nameLine.Add(UI.Icon("edit", 16, "MutedText")); // one of yours
        var text = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { nameLine } };
        int at = settings.EnabledLayouts.IndexOf(name);
        if (at >= 0)
        {
            text.Add(new HorizontalStackLayout { Spacing = 4, Children = { UI.Icon("language", 14, "Accent"), UI.Muted((at + 1).ToString()) } });
            SemanticProperties.SetDescription(text, $"{name}, number {at + 1} on the globe key");
        }
        UI.Tap(text, () => check.IsChecked = !check.IsChecked);
        var grid = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8 };
        grid.Add(check, 0); grid.Add(text, 1); grid.Add(UI.IconButton("more_vert", $"{name} options", async () => { await LayoutMenu(name); refresh(); }), 2);
        return grid;
    }

    async Task LayoutMenu(string name)
    {
        (string, string)[] options = [("edit", "Edit"), ("layers", "Duplicate"), ("ios_share", "Export"), ("ios_share", "Show as QR codes")];
        if (Store.IsUserLayout(name)) options = [.. options, ("delete", "Delete")];
        var choice = await UI.Choose(Navigation, name, options);
        switch (choice)
        {
            case "Edit": await Navigation.PushAsync(new EditorPage(name)); break;
            case "Duplicate": await NewLayout(name); break;
            case "Export": await Export(name); break;
            case "Show as QR codes": await ShowQr(name); break;
            case "Delete":
                Store.DeleteLayout(name);
                settings.EnabledLayouts.Remove(name);
                Save();
                RefreshLayouts();
                break;
        }
    }

    async Task NewLayout(string? from = null)
    {
        var name = await DisplayPromptAsync("New layout", "Name", initialValue: from is null ? "my-layout" : from + "-copy");
        if (string.IsNullOrWhiteSpace(name)) return;
        var layout = Store.Layout(from ?? "qwerty")!;
        layout.Name = name.Trim();
        Store.Save(layout);
        await Navigation.PushAsync(new EditorPage(layout.Name));
    }

    async Task Export(string name)
    {
        var path = Path.Combine(FileSystem.CacheDirectory, name + ".json");
        await File.WriteAllTextAsync(path, Json.Save(Store.Layout(name)!));
        await Share.Default.RequestAsync(new ShareFileRequest { Title = name, File = new ShareFile(path) });
    }

    /// <summary>All of a layout's QR codes on one page, so one screenshot (or photo) of it carries the whole layout.</summary>
    async Task ShowQr(string name)
    {
        if (Store.Layout(name) is not { } layout) return;
        var parts = LayoutCode.Encode(layout);
        var grid = new Grid { ColumnSpacing = 8, RowSpacing = 8, BackgroundColor = Colors.White, Padding = 12 };
        int cols = parts.Count == 1 ? 1 : 2;
        for (int c = 0; c < cols; c++) grid.ColumnDefinitions.Add(new(GridLength.Star));
        for (int i = 0; i < parts.Count; i++)
        {
            if (i % cols == 0) grid.RowDefinitions.Add(new(GridLength.Auto));
            var cell = new VerticalStackLayout
            {
                Children =
                {
                    new Image { Source = Qr.Image(parts[i]), Aspect = Aspect.AspectFit },
                    new Label { Text = $"{i + 1} of {parts.Count}", TextColor = Colors.Black, HorizontalTextAlignment = TextAlignment.Center },
                },
            };
            SemanticProperties.SetDescription(cell, $"QR code {i + 1} of {parts.Count} for {name}");
            grid.Add(cell, i % cols, i / cols);
        }
        var body = new VerticalStackLayout
        {
            Padding = new(16, 8, 16, 32), Spacing = 8,
            Children =
            {
                UI.Muted($"Take a screenshot of {(parts.Count == 1 ? "the code" : $"all {parts.Count} codes")}, or a photo from another phone. On the other phone: keeb → Layouts → From QR pictures…, and pick the picture{(parts.Count == 1 ? "" : "s")}."),
                grid,
            },
        };
        await Navigation.PushAsync(new ContentPage { Title = name + " as QR", Content = new ScrollView { Content = body } });
    }

    async Task ImportQr()
    {
        var pictures = await FilePicker.Default.PickMultipleAsync(new PickOptions { FileTypes = FilePickerFileType.Images, PickerTitle = "Pictures of the QR codes" });
        if (pictures is null || !pictures.Any()) return;
        try
        {
            var layout = LayoutCode.Decode(await Qr.Read(pictures.OfType<FileResult>()), Store.Layout);
            var imported = Store.ImportLayout(Json.Save(layout));
            await DisplayAlertAsync("Imported", imported.Name, "OK");
            RefreshLayouts();
        }
        catch (Exception e) { await DisplayAlertAsync("Can't import", e.Message, "OK"); }
    }

    async Task ImportLayout()
    {
        if (await ReadPicked() is not { } text) return;
        try
        {
            var layout = Store.ImportLayout(text);
            await DisplayAlertAsync("Imported", layout.Name, "OK");
            RefreshLayouts();
        }
        catch (Exception e) { await DisplayAlertAsync("Not a valid layout", e.Message, "OK"); }
    }

    async Task ImportWordList()
    {
        var lang = await DisplayPromptAsync("Word list", "Language code (en, de, ja…)");
        if (string.IsNullOrWhiteSpace(lang) || await ReadPicked() is not { } text) return;
        try { Store.ImportWordList(lang.Trim(), text); await DisplayAlertAsync("Imported", $"Word list for {lang}", "OK"); }
        catch (Exception e) { await DisplayAlertAsync("Import failed", e.Message, "OK"); }
    }

    async Task ImportConversion(string name, string format)
    {
        if (await ReadPicked() is not { } text) return;
        try { Store.ImportConversion(name, format, text); await DisplayAlertAsync("Imported", name, "OK"); }
        catch (Exception e) { await DisplayAlertAsync("Import failed", e.Message, "OK"); }
    }

    static async Task<string?> ReadPicked()
    {
        var file = await FilePicker.Default.PickAsync();
        if (file is null) return null;
        using var s = await file.OpenReadAsync();
        // SKK dictionaries are often EUC-JP; convert them to UTF-8 before importing.
        return await new StreamReader(s).ReadToEndAsync();
    }

    async Task Backup()
    {
        var path = Path.Combine(FileSystem.CacheDirectory, $"keeb-backup-{DateTime.Now:yyyy-MM-dd}.zip");
        Store.Backup(path);
        await Share.Default.RequestAsync(new ShareFileRequest { Title = "keeb backup", File = new ShareFile(path) });
    }

    async Task Restore()
    {
        var file = await FilePicker.Default.PickAsync();
        if (file is null || !await DisplayAlertAsync("Restore this backup?", "Your settings, layouts and learned words are replaced by the backup's.", "Restore", "Cancel")) return;
        try
        {
            using (var s = await file.OpenReadAsync()) Store.Restore(s);
            OnAppearing(); // reload settings and the layout list
            await DisplayAlertAsync("Restored", "keeb uses the backup the next time the keyboard opens.", "OK");
        }
        catch (Exception e) { await DisplayAlertAsync("Can't restore", e.Message, "OK"); }
    }

    Task Shortcuts()
    {
        var list = new VerticalStackLayout();
        var key = new Entry { Placeholder = "brb", WidthRequest = 90 };
        var phrase = new Entry { Placeholder = "be right back", HorizontalOptions = LayoutOptions.Fill };
        void Fill()
        {
            list.Clear();
            if (settings.Shortcuts.Count == 0) list.Add(UI.Muted("No shortcuts yet."));
            foreach (var (k, v) in settings.Shortcuts.OrderBy(kv => kv.Key))
                list.Add(UI.Row(k, v, UI.IconButton("delete", $"Remove {k}", () => { settings.Shortcuts.Remove(k); Save(); Fill(); return Task.CompletedTask; })));
        }
        var add = UI.Flat("Add", () =>
        {
            var (k, v) = (key.Text?.Trim() ?? "", phrase.Text?.Trim() ?? "");
            if (k.Length == 0 || v.Length == 0) return;
            settings.Shortcuts[k] = v;
            Save();
            (key.Text, phrase.Text) = ("", "");
            Fill();
        });
        Fill();
        var form = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8 };
        form.Add(key, 0);
        form.Add(phrase, 1);
        form.Add(add, 2);
        var body = new VerticalStackLayout
        {
            Padding = new(16, 8, 16, 32), Spacing = 8,
            Children =
            {
                UI.Muted("Type the shortcut and its phrase comes first in the suggestions. Tap it to use it."),
                UI.Card(form),
                UI.Card(list),
            },
        };
        return Navigation.PushAsync(new ContentPage { Title = "Text shortcuts", Content = new ScrollView { Content = body } });
    }

    static readonly Feature[] ProfileFeatures =
        [Feature.Suggestions, Feature.Autocorrect, Feature.Predictions, Feature.AutoCaps, Feature.SmartPunctuation, Feature.Swipe, Feature.Learning, Feature.Clipboard];

    /// <summary>Per-app settings: each app's layout and feature switches (Default keeps the main setting).</summary>
    Task AppProfiles()
    {
        var body = new VerticalStackLayout { Padding = new(16, 8, 16, 32), Spacing = 8 };
        var package = new Entry { Placeholder = "com.example.app", HorizontalOptions = LayoutOptions.Fill };
        void Add(string app)
        {
            app = app.Trim();
            if (app.Length == 0 || settings.AppProfiles.ContainsKey(app)) return;
            settings.AppProfiles[app] = new AppProfile();
            Save();
            Fill();
        }
        void Fill()
        {
            body.Clear();
            body.Add(UI.Muted("Pick an app keeb has opened in, or type its package name. Default keeps the main setting. Password fields stay private whatever is set here."));
            var form = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8 };
            form.Add(package, 0);
            form.Add(UI.Flat("Add", () => { Add(package.Text ?? ""); package.Text = ""; }), 1);
            body.Add(UI.Card(form));
            var recent = Store.RecentApps().Where(a => !settings.AppProfiles.ContainsKey(a) && a != AppInfo.PackageName).ToList();
            if (recent.Count > 0)
            {
                body.Add(UI.Header("Recent apps"));
                body.Add(UI.Card([.. recent.Select(a => (View)UI.Row(a, null, UI.Flat("Add", () => Add(a))))]));
            }
            foreach (var (app, profile) in settings.AppProfiles.OrderBy(kv => kv.Key))
            {
                body.Add(UI.Header(app));
                var layouts = new List<string> { "Default" };
                layouts.AddRange(Store.LayoutNames);
                var layout = new Picker { ItemsSource = layouts, SelectedIndex = Math.Max(0, layouts.IndexOf(profile.Layout ?? "Default")), WidthRequest = 140 };
                layout.SelectedIndexChanged += (_, _) => { profile.Layout = layout.SelectedIndex <= 0 ? null : layouts[layout.SelectedIndex]; Save(); };
                var rows = new List<View> { UI.Row("Layout", "Switches to it in this app, and back after", layout, "keyboard") };
                foreach (var f in ProfileFeatures)
                {
                    string[] states = ["Default", "On", "Off"];
                    var p = new Picker { ItemsSource = states, SelectedIndex = profile.Features.TryGetValue(f, out var on) ? (on ? 1 : 2) : 0, WidthRequest = 110 };
                    p.SelectedIndexChanged += (_, _) =>
                    {
                        if (p.SelectedIndex <= 0) profile.Features.Remove(f); else profile.Features[f] = p.SelectedIndex == 1;
                        Save();
                    };
                    rows.Add(UI.Row(FeatureText[f].Title, null, p, FeatureText[f].Icon));
                }
                rows.Add(UI.Flat("Remove", () => { settings.AppProfiles.Remove(app); Save(); Fill(); }));
                body.Add(UI.Card([.. rows]));
            }
        }
        Fill();
        return Navigation.PushAsync(new ContentPage { Title = "Per-app settings", Content = new ScrollView { Content = body } });
    }

    Task TypingStats()
    {
        var body = new VerticalStackLayout { Padding = new(16, 8, 16, 32), Spacing = 8 };
        void Fill()
        {
            var s = Store.LoadStats();
            var inv = System.Globalization.CultureInfo.CurrentCulture;
            string N(long n) => n.ToString("N0", inv);
            body.Clear();
            body.Add(UI.Muted($"Since {s.Since.ToString("d", inv)}. Updated each time the keyboard closes. Nothing is counted in password fields or incognito."));
            body.Add(UI.Card(
                UI.Row("Speed", "Words per minute while typing (pauses over 5 s don't count)", new Label { Text = s.Wpm.ToString("0", inv), VerticalOptions = LayoutOptions.Center }, "keyboard"),
                UI.Row("Words", null, new Label { Text = N(s.Words), VerticalOptions = LayoutOptions.Center }, "edit"),
                UI.Row("Characters", null, new Label { Text = N(s.Characters), VerticalOptions = LayoutOptions.Center }, "edit"),
                UI.Row("Suggestions picked", $"{N(s.Saved)} characters typed for you", new Label { Text = N(s.Picked), VerticalOptions = LayoutOptions.Center }, "menu_book"),
                UI.Row("Autocorrections", null, new Label { Text = N(s.Corrections), VerticalOptions = LayoutOptions.Center }, "spellcheck"),
                UI.Row("Swiped words", null, new Label { Text = N(s.Swiped), VerticalOptions = LayoutOptions.Center }, "swipe")));
            // Key response time by day: if typing feels slower after days of use, this shows whether it is.
            if (s.KeyTimes.Count > 0)
            {
                body.Add(UI.Header("Key response"));
                var days = new VerticalStackLayout { Spacing = 2 };
                days.Add(UI.Muted($"How long the keyboard took to handle a key press, on average, and how many took over {Stats.SlowMs:0} ms (one screen frame). Timings only."));
                foreach (var (day, t) in s.KeyTimes.OrderByDescending(kv => kv.Key))
                    days.Add(UI.Row(DateTime.TryParse(day, inv, out var d) ? d.ToString("ddd d MMM", inv) : day,
                        $"{N(t.Keys)} keys · {N(t.Slow)} slow · slowest {t.MaxMs:0} ms",
                        new Label { Text = $"{t.AverageMs:0.0} ms", VerticalOptions = LayoutOptions.Center }, t.Slow * 50 > t.Keys ? "warning" : "check_circle"));
                body.Add(UI.Card(days));
            }
            body.Add(UI.Flat("Reset", () => { Store.ResetStats(); Fill(); }));
        }
        Fill();
        return Navigation.PushAsync(new ContentPage { Title = "Typing statistics", Content = new ScrollView { Content = body } });
    }

    Task LearnedWords()
    {
        var body = new VerticalStackLayout { Padding = new(16, 8, 16, 32), Spacing = 8 };
        void Fill()
        {
            body.Clear();
            var langs = Store.LearnedLanguages.ToList();
            if (langs.Count == 0) body.Add(UI.Muted("No learned words yet. keeb learns the words you type that aren't in its list."));
            foreach (var lang in langs)
            {
                var words = Store.LearnedWords(lang);
                if (words.Count == 0) continue;
                body.Add(UI.Header(lang));
                body.Add(UI.Card([.. words.Select(w => (View)UI.Row(w, null, UI.IconButton("delete", $"Remove {w}", () => { Store.ForgetWord(lang, w); Fill(); return Task.CompletedTask; })))]));
            }
        }
        Fill();
        return Navigation.PushAsync(new ContentPage { Title = "Learned words", Content = new ScrollView { Content = body } });
    }

    async Task ShowText(string title, params string[] assets)
    {
        async Task<string> Asset(string n) { using var s = await FileSystem.OpenAppPackageFileAsync(n); return await new StreamReader(s).ReadToEndAsync(); }
        var text = string.Join("\n\n", await Task.WhenAll(assets.Select(Asset)));
        await Navigation.PushAsync(new ContentPage { Title = title, Content = new ScrollView { Content = new Label { Text = text, Padding = 16 } } });
    }

    void Save() => Store.Save(settings);

    View GestureCard() =>
        UI.Card(
            UI.Row("Flick distance", "How far to drag before it's a flick. Lower is more sensitive", Number(settings.FlickDistance, 0.1f, 1.5f, v => settings.FlickDistance = v), "swipe"),
            UI.Row("Long flick distance", "How far a flick goes to become a long flick", Number(settings.LongFlickDistance, 0.3f, 3, v => settings.LongFlickDistance = v), "swipe"),
            UI.Row("Circle strictness", "Degrees a loop must turn, 200 to 340. Lower is easier; too low and flick-and-back becomes a circle", Number(settings.CircleDegrees, 200, 340, v => settings.CircleDegrees = v), "repeat"),
            UI.Row("Long-press delay", "Milliseconds to hold for popups and backspace repeat", Number(settings.LongPressMs, 150, 1500, v => settings.LongPressMs = (int)v), "more_vert"),
            UI.Row("Backspace repeat", "Milliseconds between deletes while held. Lower is faster", Number(settings.RepeatMs, 20, 300, v => settings.RepeatMs = (int)v), "backspace"),
            UI.Row("Cursor speed", "Drag on space per cursor step. Lower is faster", Number(settings.TrackpadStep, 0.05f, 1, v => settings.TrackpadStep = v), "arrow_forward"),
            UI.Toggle("Show touches", "Draw each touch on the keys: its path, the flick distance and angle zones, and what it counted as. For tuning the settings above", settings.ShowTouches, on => { settings.ShowTouches = on; Save(); }, "visibility"),
            UI.Flat("Reset gestures to defaults", ResetGestures));

    /// <summary>App-wide label sizes: one multiplier per part, 1 = normal. Layouts and keys can override each.</summary>
    Task LabelSizes()
    {
        var card = new VerticalStackLayout();
        foreach (var (name, get, put) in LabelScale.Parts)
            card.Add(UI.Row(name, null, Number(settings.LabelScale is { } s ? get(s) ?? 1 : 1, LabelScale.Min, LabelScale.Max,
                v => put(settings.LabelScale ??= new(), v == 1 ? null : v))));
        var body = new VerticalStackLayout
        {
            Padding = new(16, 8, 16, 32), Spacing = 8,
            Children =
            {
                UI.Muted($"Multipliers: 1 is the normal size, which already fits each key. {LabelScale.Min} to {LabelScale.Max}."), UI.Card(card),
                UI.Flat("Large print", async () =>
                {
                    settings.LabelScale = new LabelScale { Label = 1.4f, Flick = 1.2f, Hint = 1.3f, Popup = 1.4f, Preview = 1.6f };
                    Save();
                    await Navigation.PopAsync();
                    await LabelSizes(); // the fields show the new sizes
                }),
                UI.Flat("Reset to normal", async () => { settings.LabelScale = null; Save(); await Navigation.PopAsync(); await LabelSizes(); }),
            },
        };
        return Navigation.PushAsync(new ContentPage { Title = "Label sizes", Content = new ScrollView { Content = body } });
    }

    void ResetGestures()
    {
        var d = new Settings();
        (settings.FlickDistance, settings.LongFlickDistance, settings.CircleDegrees, settings.LongPressMs, settings.RepeatMs, settings.TrackpadStep) =
            (d.FlickDistance, d.LongFlickDistance, d.CircleDegrees, d.LongPressMs, d.RepeatMs, d.TrackpadStep);
        Save();
        gestures.Content = GestureCard(); // rebuild the fields with the defaults
    }

    /// <summary>A numeric field that saves on leaving it, clamped to min..max; bad input puts back the last good value.</summary>
    Entry Number(float value, float min, float max, Action<float> set)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var e = new Entry { Text = value.ToString("0.##", inv), Keyboard = Keyboard.Numeric, WidthRequest = 70 };
        e.Unfocused += (_, _) =>
        {
            if (float.TryParse(e.Text?.Replace(',', '.'), inv, out var v)) { value = Math.Clamp(v, min, max); set(value); Save(); }
            e.Text = value.ToString("0.##", inv); // shows the clamped value, or puts back the last good one
        };
        return e;
    }

    /// <summary>A picker over an enum's values that saves on change.</summary>
    Picker Choice<T>(T value, Action<T> set) where T : struct, Enum
    {
        var values = Enum.GetValues<T>();
        var p = new Picker { ItemsSource = values.Select(v => v.ToString()).ToList(), SelectedIndex = Array.IndexOf(values, value), WidthRequest = 120 };
        p.SelectedIndexChanged += (_, _) => { if (p.SelectedIndex >= 0) { set(values[p.SelectedIndex]); Save(); } };
        return p;
    }

    Task EnableKeyboard()
    {
#if ANDROID
        Platform.CurrentActivity?.StartActivity(new Android.Content.Intent(Android.Provider.Settings.ActionInputMethodSettings));
#endif
        return Task.CompletedTask;
    }

    Task PickKeyboard()
    {
#if ANDROID
        (Platform.CurrentActivity?.GetSystemService(Android.Content.Context.InputMethodService) as Android.Views.InputMethods.InputMethodManager)?.ShowInputMethodPicker();
#endif
        return Task.CompletedTask;
    }
}

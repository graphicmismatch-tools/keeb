using Keeb.Core;
using Layout = Keeb.Core.Layout;

namespace Keeb.App;

/// <summary>Settings: setup, look, features, which layouts the globe key cycles, dictionaries, notices.</summary>
public sealed class MainPage : ContentPage
{
    public static readonly Store Store = new(FileSystem.AppDataDirectory);
    Settings settings = Store.LoadSettings();
    readonly VerticalStackLayout layoutList = [];
    readonly VerticalStackLayout setup = [];
    readonly ContentView theme = new();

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
    };

    public MainPage()
    {
        Title = "keeb";
        var features = new List<View>();
        foreach (var f in Enum.GetValues<Feature>())
        {
            var (title, help, icon) = FeatureText[f];
            features.Add(UI.Toggle(title, help, settings[f], on => { settings[f] = on; Save(); }, icon));
        }
        var bilingual = new Entry { Placeholder = "e.g. de", Text = settings.BilingualWith, WidthRequest = 90 };
        bilingual.Unfocused += (_, _) => { settings.BilingualWith = string.IsNullOrWhiteSpace(bilingual.Text) ? null : bilingual.Text.Trim(); Save(); };
        features.Add(UI.Row("Second language", "Also suggest words from this language", bilingual, "translate"));

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new(16, 8, 16, 32), Spacing = 8,
                Children =
                {
                    UI.Header("Get started"), setup,
                    UI.Header("Look"),
                    theme,
                    UI.Header("Typing"), UI.Card([.. features]),
                    UI.Header("Layouts"),
                    UI.Muted("Checked layouts are in the 🌐 cycle, in the order you check them."),
                    UI.Card(layoutList),
                    new HorizontalStackLayout { Spacing = 8, Children = { UI.Flat("New layout", () => NewLayout()), UI.Flat("Import…", ImportLayout) } },
                    UI.Header("Dictionaries"),
                    UI.Card(
                        UI.Nav("upload_file", "Import word list", "word<TAB>frequency, or AOSP .combined", ImportWordList),
                        UI.Nav("upload_file", "Import SKK dictionary", "Japanese kana → kanji", () => ImportConversion("ja", "skk")),
                        UI.Nav("upload_file", "Import CC-CEDICT", "Chinese pinyin", () => ImportConversion("zh-pinyin", "cedict")),
                        UI.Nav("delete", "Forget learned words", "Can't be undone", async () =>
                        {
                            if (await DisplayAlertAsync("Forget learned words?", "This can't be undone.", "Forget", "Cancel")) Store.ForgetLearned();
                        })),
                    UI.Header("About"),
                    UI.Card(UI.Nav("info", "License and notices", "MIT © graphicmismatch, plus bundled data", ShowNotices)),
                },
            },
        };
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        settings = Store.LoadSettings();
        Look.Apply(settings); // also repaints the system bars once the activity exists
        theme.Content = UI.Card(UI.Nav("palette", "Theme", ThemePage.DisplayName(settings.ThemeName), async () => await Navigation.PushAsync(new ThemePage())));
        RefreshSetup();
        RefreshLayouts();
    }

    /// <summary>Two steps, each shown done or as a button, plus fields to try it.</summary>
    void RefreshSetup()
    {
        var (enabled, selected) = KeyboardStatus();
        setup.Clear();
        setup.Add(UI.Card(
            Step(1, "Turn on keeb", "In system keyboard settings", enabled, EnableKeyboard),
            UI.Divider(),
            Step(2, "Switch to keeb", "Pick it as your keyboard", selected, PickKeyboard),
            UI.Divider(),
            new Entry { Placeholder = "Try it here" },
            new Entry { Placeholder = "Password field (no suggestions or learning)", IsPassword = true }));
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

    void RefreshLayouts()
    {
        layoutList.Clear();
        bool first = true;
        foreach (var name in Store.LayoutNames)
        {
            if (!first) layoutList.Add(UI.Divider());
            first = false;
            var check = new CheckBox { IsChecked = settings.EnabledLayouts.Contains(name) };
            SemanticProperties.SetDescription(check, $"Use {name}");
            check.CheckedChanged += (_, e) =>
            {
                settings.EnabledLayouts.Remove(name);
                if (e.Value) settings.EnabledLayouts.Add(name);
                Save();
            };
            var text = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { new Label { Text = name + (Store.IsUserLayout(name) ? "  ✎" : "") } } };
            if (Language(name) is { } lang) text.Add(UI.Muted(lang));
            UI.Tap(text, () => check.IsChecked = !check.IsChecked);
            var grid = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8 };
            grid.Add(check, 0); grid.Add(text, 1); grid.Add(UI.IconButton("more_vert", $"{name} options", () => LayoutMenu(name)), 2);
            layoutList.Add(grid);
        }
    }

    async Task LayoutMenu(string name)
    {
        (string, string)[] options = [("edit", "Edit"), ("layers", "Duplicate"), ("ios_share", "Export")];
        if (Store.IsUserLayout(name)) options = [.. options, ("delete", "Delete")];
        var choice = await UI.Choose(Navigation, name, options);
        switch (choice)
        {
            case "Edit": await Navigation.PushAsync(new EditorPage(name)); break;
            case "Duplicate": await NewLayout(name); break;
            case "Export": await Export(name); break;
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

    async Task ShowNotices()
    {
        async Task<string> Asset(string n) { using var s = await FileSystem.OpenAppPackageFileAsync(n); return await new StreamReader(s).ReadToEndAsync(); }
        var text = await Asset("LICENSE") + "\n\n" + await Asset("THIRD_PARTY_NOTICES.md");
        await Navigation.PushAsync(new ContentPage { Title = "Notices", Content = new ScrollView { Content = new Label { Text = text, Padding = 16 } } });
    }

    void Save() => Store.Save(settings);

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

    /// <summary>
    /// The language's own name ("日本語") for a layout, or null. Built-ins are named by language code; a user layout's
    /// name is free text ("my-layout" is not Burmese), so its Language field decides.
    /// </summary>
    static string? Language(string name)
    {
        string code;
        try { code = Store.IsUserLayout(name) ? Store.Layout(name)?.Language ?? "" : name.Split('-')[0]; }
        catch { return null; } // a broken user layout is still listed so it can be fixed or deleted
        if (code.Length is < 2 or > 3) return null;
        try
        {
            var culture = System.Globalization.CultureInfo.GetCultureInfo(code);
            return culture.ThreeLetterISOLanguageName == "" || culture.NativeName == code ? null : culture.NativeName;
        }
        catch (System.Globalization.CultureNotFoundException) { return null; }
    }
}

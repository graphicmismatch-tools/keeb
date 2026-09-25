using Keeb.Core;
using Layout = Keeb.Core.Layout;

namespace Keeb.App;

/// <summary>Settings: enable the keyboard, feature toggles, which layouts the globe key cycles, imports, notices.</summary>
public sealed class MainPage : ContentPage
{
    public static readonly Store Store = new(FileSystem.AppDataDirectory);
    Settings settings = Store.LoadSettings();
    readonly VerticalStackLayout layoutList = [];

    public MainPage()
    {
        Title = "keeb";
        var toggles = new VerticalStackLayout();
        foreach (var f in Enum.GetValues<Feature>())
        {
            var sw = new Switch { IsToggled = settings[f] };
            sw.Toggled += (_, e) => { settings[f] = e.Value; Save(); };
            toggles.Add(Row(Split(f.ToString()), sw));
        }
        var bilingual = new Entry { Placeholder = "e.g. de", Text = settings.BilingualWith, WidthRequest = 100 };
        bilingual.Unfocused += (_, _) => { settings.BilingualWith = string.IsNullOrWhiteSpace(bilingual.Text) ? null : bilingual.Text.Trim(); Save(); };
        toggles.Add(Row("Second language for suggestions", bilingual));

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = 16, Spacing = 8,
                Children =
                {
                    Header("Setup"),
                    Button("Enable keeb in system settings", EnableKeyboard),
                    Button("Switch keyboard", PickKeyboard),
                    new Entry { Placeholder = "Try it here" },
                    new Entry { Placeholder = "Try a password field (no suggestions or learning)", IsPassword = true },
                    Header("Features"), toggles,
                    Header("Layouts (checked = in the 🌐 cycle, in order)"), layoutList,
                    Button("New layout", () => NewLayout()),
                    Button("Import layout (.json)", ImportLayout),
                    Header("Dictionaries"),
                    Button("Import word list (word<TAB>freq or AOSP .combined)", ImportWordList),
                    Button("Import SKK dictionary (Japanese kana→kanji)", () => ImportConversion("ja", "skk")),
                    Button("Import CC-CEDICT (Chinese pinyin)", () => ImportConversion("zh-pinyin", "cedict")),
                    Button("Forget learned words", async () =>
                    {
                        if (await DisplayAlertAsync("Forget learned words?", "This can't be undone.", "Forget", "Cancel")) Store.ForgetLearned();
                    }),
                    Header("About"),
                    Button("License and third-party notices", ShowNotices),
                },
            },
        };
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        settings = Store.LoadSettings();
        RefreshLayouts();
    }

    void RefreshLayouts()
    {
        layoutList.Clear();
        foreach (var name in Store.LayoutNames)
        {
            var check = new CheckBox { IsChecked = settings.EnabledLayouts.Contains(name) };
            check.CheckedChanged += (_, e) =>
            {
                settings.EnabledLayouts.Remove(name);
                if (e.Value) settings.EnabledLayouts.Add(name);
                Save();
            };
            var label = new Label { Text = Display(name) + (Store.IsUserLayout(name) ? " ✎" : ""), VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.Fill };
            var more = new Button { Text = "⋯", WidthRequest = 48 };
            more.Clicked += async (_, _) => await LayoutMenu(name);
            var grid = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)] };
            grid.Add(check, 0); grid.Add(label, 1); grid.Add(more, 2);
            layoutList.Add(grid);
        }
    }

    async Task LayoutMenu(string name)
    {
        var choice = await DisplayActionSheetAsync(name, "Cancel", Store.IsUserLayout(name) ? "Delete" : null, "Edit", "Duplicate", "Export");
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
    /// "ja-romaji" → "ja-romaji · 日本語". Built-ins are named by language code; a user layout's name is free text
    /// ("my-layout" is not Burmese), so its Language field decides.
    /// </summary>
    static string Display(string name)
    {
        string code;
        try { code = Store.IsUserLayout(name) ? Store.Layout(name)?.Language ?? "" : name.Split('-')[0]; }
        catch { return name; } // a broken user layout still gets listed so it can be fixed or deleted
        if (code.Length is < 2 or > 3) return name;
        try
        {
            var culture = System.Globalization.CultureInfo.GetCultureInfo(code);
            return culture.ThreeLetterISOLanguageName == "" || culture.NativeName == code ? name : $"{name} · {culture.NativeName}";
        }
        catch (System.Globalization.CultureNotFoundException) { return name; }
    }

    static string Split(string pascal) => string.Concat(pascal.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + c : c.ToString()));
    static Label Header(string text) => new() { Text = text, FontSize = 20, FontAttributes = FontAttributes.Bold, Margin = new(0, 12, 0, 0) };
    static Button Button(string text, Func<Task> onClick) { var b = new Button { Text = text }; b.Clicked += async (_, _) => await onClick(); return b; }

    static Grid Row(string label, View control)
    {
        var g = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
        g.Add(new Label { Text = label, VerticalOptions = LayoutOptions.Center }, 0);
        g.Add(control, 1);
        return g;
    }
}

using Android.Content;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Text;
using Android.Views;
using Android.Widget;
using AndroidX.Core.View.InputMethod;
using Keeb.Core;
using Keeb.Render;
using Microsoft.Maui.Graphics.Platform;
using AColor = Android.Graphics.Color;
using AView = Android.Views.View;
using Orientation = Android.Widget.Orientation;
using ScrollView = Android.Widget.ScrollView;

namespace Keeb.App;

/// <summary>
/// Gboard-style panels that take the keys' place, at the same height: the clipboard (pinned and recent copies as
/// tiles) and GIFs (your own, and GIPHY search when it's switched on). The keys come back with ABC, back, or any key
/// that leaves the panel.
/// </summary>
public sealed partial class KeebService
{
    FrameLayout? keys;          // the keyboard view, with a panel over it while one is open
    AView? panel;
    CancellationTokenSource? gifWork;
    const string FilesAuthority = "com.graphicmismatch.keeb.files";

    int Dp(float dp) => (int)(dp * density);
    static int Argb(string hex) => AColor.ParseColor(hex).ToArgb();

    void ShowPanel(AView content)
    {
        ClosePanel();
        content.SetBackgroundColor(AColor.ParseColor(KeyTheme.Background));
        keys!.AddView(content, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        panel = content;
        if (view is not null) view.Visibility = ViewStates.Invisible; // keeps its size, so the panel is exactly as tall
    }

    void ClosePanel()
    {
        gifWork?.Cancel();
        gifWork = null;
        if (panel is not null) { keys?.RemoveView(panel); panel = null; }
        if (view is not null) view.Visibility = ViewStates.Visible;
    }

    /// <summary>Back to the keys, on a layer (the letters by default).</summary>
    void BackToKeys(string? layer = null)
    {
        ClosePanel();
        Apply(kb!.Do(new LayerAction(LayerMode.TO, layer ?? kb.Layout.Layers[0].Id)));
    }

    // ---- Shared pieces ----

    AView IconButton(string icon, string description, Action click, bool accent = false)
    {
        var theme = KeyTheme;
        var b = new PlatformGraphicsView(this) { Drawable = new ToolbarIcon(icon, accent ? theme.Accent : theme.HintText), Clickable = true, Focusable = true, ContentDescription = description };
        Ripple(b);
        b.Click += (_, _) => { b.PerformHapticFeedback(FeedbackConstants.KeyboardTap); click(); };
        return b;
    }

    TextView Label(string text, float sp, string color, bool bold = false)
    {
        var tv = new TextView(this) { Text = text, TextSize = sp, Gravity = GravityFlags.CenterVertical };
        tv.SetTextColor(AColor.ParseColor(color));
        if (bold) tv.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        return tv;
    }

    Drawable Rounded(string color, float radiusDp)
    {
        var d = new GradientDrawable();
        d.SetColor(Argb(color));
        d.SetCornerRadius(Dp(radiusDp));
        return d;
    }

    LinearLayout Header(string title, Action back, params AView[] extra)
    {
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.AddView(IconButton("arrow_back", "Back to the keys", back), new LinearLayout.LayoutParams(Dp(48), Dp(48)));
        row.AddView(Label(title, 18, KeyTheme.Text, bold: true), new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1));
        foreach (var v in extra) row.AddView(v, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, Dp(48)));
        return row;
    }

    /// <summary>A long-press menu; falls back to the first choice where the IME window can't show one.</summary>
    void Menu(AView anchor, params (string Title, Action Do)[] items)
    {
        try
        {
            var menu = new PopupMenu(this, anchor);
            foreach (var (title, _) in items) menu.Menu!.Add(title);
            menu.MenuItemClick += (_, e) => items.FirstOrDefault(i => i.Title == e.Item?.TitleFormatted?.ToString()).Do?.Invoke();
            menu.Show();
        }
        catch (Exception e) when (e is Android.Views.WindowManagerBadTokenException or Java.Lang.IllegalStateException) { items[0].Do(); }
    }

    // ---- Clipboard: Gboard's panel ----

    void OpenClipboard()
    {
        var theme = KeyTheme;
        var s = kb!.Effective;
        var history = new Android.Widget.Switch(this) { Checked = kb.Settings.Clipboard, ContentDescription = "Clipboard history" };
        history.CheckedChange += (_, e) =>
        {
            if (e.IsChecked != kb.Settings.Clipboard) Apply(kb.Do(new ToggleFeatureAction(Feature.Clipboard)));
            OpenClipboard();
        };
        var clear = Label("Clear", 15, theme.Accent);
        clear.SetPadding(Dp(12), 0, Dp(12), 0);
        Ripple(clear);
        clear.Click += (_, _) => { kb.ClearClips(); OpenClipboard(); };
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        root.AddView(Header("Clipboard", () => BackToKeys(kb.Layer.Id), clear, history));

        var body = new LinearLayout(this) { Orientation = Orientation.Vertical };
        body.SetPadding(Dp(8), 0, Dp(8), Dp(8));
        var items = kb.ClipItems();
        void Note(string text) { var n = Label(text, 14, theme.HintText); n.SetPadding(Dp(8), Dp(12), Dp(8), Dp(12)); body.AddView(n); }
        if (sensitive) Note("Copies aren't shown in password fields.");
        else
        {
            var pinned = items.Where(i => i.Pinned).Select(i => i.Text).ToList();
            var recent = items.Where(i => !i.Pinned).Select(i => i.Text).ToList();
            if (pinned.Count > 0) { Section("Pinned"); Tiles(pinned, true); }
            if (recent.Count > 0) { Section("Recent"); Tiles(recent, false); }
            if (!s.Clipboard) Note("Clipboard history is off. Turn it on with the switch to keep your last 20 copies for an hour, in memory only.");
            else if (items.Count == 0) Note("Copy something and it shows up here. Long-press a copy to pin it, so it stays.");
            else Note("Tap to paste. Long-press to pin or delete. Recent copies are kept for an hour, in memory only.");
        }
        var scroll = new ScrollView(this);
        scroll.AddView(body);
        root.AddView(scroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1));
        ShowPanel(root);

        void Section(string title)
        {
            var h = Label(title, 13, theme.Accent, bold: true);
            h.SetPadding(Dp(8), Dp(8), 0, Dp(4));
            body.AddView(h);
        }

        void Tiles(List<string> texts, bool pinned)
        {
            for (int i = 0; i < texts.Count; i += 2)
            {
                var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                foreach (var text in texts.Skip(i).Take(2)) row.AddView(Tile(text, pinned), Cell());
                if (texts.Count - i == 1) row.AddView(new AView(this), Cell()); // keep the last tile half-width
                body.AddView(row);
            }
        }

        LinearLayout.LayoutParams Cell() => new(0, ViewGroup.LayoutParams.WrapContent, 1) { LeftMargin = Dp(4), RightMargin = Dp(4), TopMargin = Dp(4), BottomMargin = Dp(4) };

        AView Tile(string text, bool pinned)
        {
            var frame = new FrameLayout(this) { Background = Rounded(theme.Key, 12), Clickable = true, LongClickable = true };
            var tv = new TextView(this) { Text = text.Trim(), TextSize = 14, Ellipsize = TextUtils.TruncateAt.End };
            tv.SetMaxLines(3);
            tv.SetTextColor(AColor.ParseColor(theme.Text));
            tv.SetPadding(Dp(12), Dp(10), Dp(pinned ? 28 : 12), Dp(10));
            frame.AddView(tv);
            if (pinned)
            {
                var pin = new PlatformGraphicsView(this) { Drawable = new ToolbarIcon("keep", theme.Accent) };
                frame.AddView(pin, new FrameLayout.LayoutParams(Dp(20), Dp(20), GravityFlags.Top | GravityFlags.End) { TopMargin = Dp(6), RightMargin = Dp(6) });
            }
            frame.ContentDescription = (pinned ? "Pinned: " : "") + text;
            frame.Click += (_, _) => { ClosePanel(); Apply(kb.PasteClip(text)); };
            frame.LongClick += (_, _) =>
            {
                frame.PerformHapticFeedback(FeedbackConstants.LongPress);
                Menu(frame,
                    (pinned ? "Unpin" : "Pin", () => { kb.TogglePin(text); store.SavePinned(kb.Pinned); OpenClipboard(); }),
                    ("Delete", () => { if (kb.DeleteClip(text)) store.SavePinned(kb.Pinned); OpenClipboard(); }));
            };
            return frame;
        }
    }

    // ---- GIFs: your own, your GIF folder, and GIPHY when it's switched on ----

    enum GifSource { Mine, Folder, Giphy }
    GifSource gifSource; // the GIF panel's open tab
    readonly record struct GifTile(string Preview, Func<CancellationToken, Task<string>> Send, string? Link, GifSource From);
    /// <summary>Tiles shown at a time; "More GIFs" shows the next ones, so a big folder doesn't decode all at once.</summary>
    const int GifPage = 30;

    /// <summary>Opens the GIF panel; a query (from the search typed on the keys) searches GIPHY.</summary>
    void OpenGifs(string? query = null)
    {
        var theme = KeyTheme;
        bool canSearch = kb!.CanSearchGifs;
        var folder = kb.Settings.GifFolder;
        if (query is not null && canSearch) gifSource = GifSource.Giphy;
        if (gifSource == GifSource.Giphy && !canSearch) gifSource = GifSource.Mine;
        if (gifSource == GifSource.Folder && folder is null) gifSource = GifSource.Mine;
        if (query is null && gifSource == GifSource.Mine && store.Gifs().Count == 0)
            gifSource = folder is not null ? GifSource.Folder : canSearch ? GifSource.Giphy : GifSource.Mine;

        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var top = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        top.SetGravity(GravityFlags.CenterVertical);
        top.SetPadding(Dp(8), Dp(6), Dp(8), Dp(6));
        AView Tab(string title, GifSource source)
        {
            bool on = gifSource == source;
            var t = Label(title, 14, on ? theme.Accent : theme.HintText, bold: on);
            t.SetPadding(Dp(12), 0, Dp(12), 0);
            t.SetSingleLine(true);
            t.Ellipsize = TextUtils.TruncateAt.End;
            t.SetMaxWidth(Dp(130));
            Ripple(t);
            t.Click += (_, _) => { gifSource = source; OpenGifs(); };
            return t;
        }
        var tabs = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        tabs.SetGravity(GravityFlags.CenterVertical);
        tabs.AddView(Tab("Your GIFs", GifSource.Mine), new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, Dp(36)));
        if (folder is not null)
            tabs.AddView(Tab(folderName ?? "Folder", GifSource.Folder), new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, Dp(36)));
        if (canSearch)
            tabs.AddView(Tab("GIPHY", GifSource.Giphy), new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, Dp(36)));
        var tabScroll = new HorizontalScrollView(this) { HorizontalScrollBarEnabled = false };
        tabScroll.AddView(tabs);
        top.AddView(tabScroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, Dp(36), 0));
        if (canSearch)
        {
            // With a folder tab too there's no room for the pill: a search button instead.
            bool compact = folder is not null && string.IsNullOrEmpty(query);
            void StartSearch() { ClosePanel(); Apply(kb.StartGifSearch(query ?? "")); }
            if (compact)
                top.AddView(IconButton("search", "Search GIPHY", StartSearch), new LinearLayout.LayoutParams(Dp(44), Dp(36)) { LeftMargin = Dp(8) });
            else
            {
                var search = Label(string.IsNullOrEmpty(query) ? "Search GIPHY" : query, 15, string.IsNullOrEmpty(query) ? theme.HintText : theme.Text);
                search.Background = Rounded(theme.Key, 18);
                search.ContentDescription = "Search GIPHY";
                search.SetPadding(Dp(14), 0, Dp(14), 0);
                search.SetCompoundDrawablesRelative(new IconDrawable("search", Argb(theme.HintText), Dp(18)), null, null, null);
                search.CompoundDrawablePadding = Dp(8);
                search.SetSingleLine(true);
                search.Click += (_, _) => StartSearch();
                top.AddView(search, new LinearLayout.LayoutParams(0, Dp(36), 1) { LeftMargin = Dp(8) });
            }
        }
        root.AddView(top);

        var grid = new LinearLayout(this) { Orientation = Orientation.Vertical };
        grid.SetPadding(Dp(6), 0, Dp(6), Dp(6));
        var scroll = new ScrollView(this);
        scroll.AddView(grid);
        root.AddView(scroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1));
        if (gifSource == GifSource.Giphy)
        {
            var credit = Label("Powered by GIPHY", 11, theme.HintText);
            credit.Gravity = GravityFlags.Center;
            root.AddView(credit, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(18)));
        }
        root.AddView(BottomBar(), new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(48)));
        ShowPanel(root);

        void Note(string text, bool add = false)
        {
            if (!add) grid.RemoveAllViews();
            var n = Label(text, 14, theme.HintText);
            n.SetPadding(Dp(10), Dp(16), Dp(10), Dp(16));
            grid.AddView(n);
        }

        switch (gifSource)
        {
            case GifSource.Mine:
            {
                var mine = store.Gifs();
                bool needsKey = kb.Settings.OnlineGifs && string.IsNullOrWhiteSpace(kb.Settings.GiphyKey);
                if (mine.Count > 0) Fill(grid, [.. mine.Select(p => new GifTile(p, _ => Task.FromResult(p), null, GifSource.Mine))]);
                else Note(canSearch ? "No GIFs of your own yet. Long-press one on GIPHY to keep it, or add some in the keeb app (Emoji & GIFs)."
                    : folder is not null ? "No GIFs of your own yet. Long-press one in your folder's tab to keep it here, or add some in the keeb app (Emoji & GIFs)."
                    : needsKey ? "You can add your own GIFs, or choose a GIF folder, in the keeb app (Emoji & GIFs)."
                    : "Add your own GIFs, or choose a folder of them, in the keeb app (Emoji & GIFs). Online GIF search is off; you can turn it on there.");
                if (needsKey) // search is on, but there's no key yet: say where it goes, above the GIFs
                {
                    var n = Label("To search GIPHY, paste your own GIPHY API key in the keeb app: Emoji & GIFs → Your GIPHY API key.", 14, theme.Accent);
                    n.SetPadding(Dp(10), Dp(12), Dp(10), Dp(8));
                    n.Click += (_, _) => Apply(kb.Do(new UtilAction(Util.OpenSettings)));
                    grid.AddView(n, 0);
                }
                return;
            }
            case GifSource.Folder:
            {
                Note("Loading…");
                var cts = gifWork = new CancellationTokenSource();
                var tree = folder!;
                Task.Run(() =>
                {
                    string? error = null;
                    List<GifFolder.Gif> found = [];
                    string? name = null;
                    if (!GifFolder.CanRead(this, tree)) error = "keeb can't open your GIF folder any more. Choose it again in the keeb app (Emoji & GIFs → GIF folder).";
                    else
                    {
                        name = GifFolder.Name(this, tree);
                        try { found = GifFolder.List(this, tree); }
                        catch (Exception) { error = "Couldn't read your GIF folder. Choose it again in the keeb app (Emoji & GIFs → GIF folder)."; }
                    }
                    handler.Post(() =>
                    {
                        if (cts.IsCancellationRequested) return;
                        if (name is not null && name != folderName) { folderName = name; OpenGifs(); return; } // put its name on the tab
                        if (error is not null) Note(error);
                        else if (found.Count == 0) Note($"No GIFs in {name ?? "your folder"} yet. Save some there and they show up here.");
                        else Fill(grid, [.. found.Select(g => new GifTile(g.Uri.ToString(), _ => Task.Run(() => GifFolder.CopyToCache(this, g)), null, GifSource.Folder))]);
                    });
                });
                return;
            }
        }

        Note("Loading…");
        var work = gifWork = new CancellationTokenSource();
        var key = kb.Settings.GiphyKey!;
        var cache = Path.Combine(CacheDir!.AbsolutePath, "gifs");
        Task.Run(async () =>
        {
            try
            {
                Giphy.Prune(cache);
                var found = await Giphy.Find(key, query ?? "", work.Token);
                var tiles = new List<GifTile>();
                foreach (var g in found)
                    tiles.Add(new(await Giphy.Download(g.PreviewUrl, cache, work.Token), t => Giphy.Download(g.GifUrl, cache, t), g.PageUrl, GifSource.Giphy));
                handler.Post(() => { if (!work.IsCancellationRequested) { if (tiles.Count == 0) Note("No GIFs found."); else Fill(grid, tiles); } });
            }
            catch (System.OperationCanceledException) { }
            catch (Exception e) { handler.Post(() => { if (!work.IsCancellationRequested) Note(e is InvalidOperationException ? e.Message : "Couldn't reach GIPHY. Check your connection."); }); }
        });
    }

    /// <summary>The GIF folder's name for its tab, learned the first time the tab opens.</summary>
    string? folderName;

    /// <summary>
    /// GIF tiles, three to a row, animated where Android can (9+), a page at a time. Tap sends one; long-press keeps it
    /// in your GIFs, or deletes one of yours.
    /// </summary>
    void Fill(LinearLayout grid, List<GifTile> tiles, int from = 0)
    {
        if (from == 0) grid.RemoveAllViews();
        else grid.RemoveViewAt(grid.ChildCount - 1); // the More button
        int size = (Resources!.DisplayMetrics!.WidthPixels - Dp(12)) / 3 - Dp(6);
        int to = Math.Min(tiles.Count, from + GifPage);
        for (int i = from; i < to; i += 3)
        {
            var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            foreach (var tile in tiles.Skip(i).Take(Math.Min(3, to - i)))
            {
                var image = new ImageView(this)
                {
                    Clickable = true, LongClickable = true,
                    ContentDescription = tile.From switch { GifSource.Mine => "Your GIF", GifSource.Folder => "GIF from your folder", _ => "GIF from GIPHY" },
                };
                image.SetScaleType(ImageView.ScaleType.CenterCrop);
                image.Background = Rounded(KeyTheme.Key, 8);
                image.ClipToOutline = true;
                Show(image, tile.Preview, size);
                image.Click += async (_, _) =>
                {
                    image.PerformHapticFeedback(FeedbackConstants.KeyboardTap);
                    try { SendGif(await tile.Send(CancellationToken.None), tile.Link); }
                    catch (Exception) { Toast.MakeText(this, "Couldn't get that GIF.", ToastLength.Short)?.Show(); }
                };
                image.LongClick += (_, _) =>
                {
                    image.PerformHapticFeedback(FeedbackConstants.LongPress);
                    if (tile.From == GifSource.Mine) Menu(image, ("Delete", () => { store.DeleteGif(tile.Preview); OpenGifs(); }));
                    else Menu(image, ("Keep in your GIFs", async () =>
                    {
                        try { using var f = File.OpenRead(await tile.Send(CancellationToken.None)); store.AddGif(f); Toast.MakeText(this, "Kept in your GIFs", ToastLength.Short)?.Show(); }
                        catch (Exception) { Toast.MakeText(this, "Couldn't keep that GIF.", ToastLength.Short)?.Show(); }
                    }));
                };
                row.AddView(image, new LinearLayout.LayoutParams(size, size) { LeftMargin = Dp(3), RightMargin = Dp(3), TopMargin = Dp(3), BottomMargin = Dp(3) });
            }
            grid.AddView(row);
        }
        if (to < tiles.Count)
        {
            var more = Label($"More GIFs ({tiles.Count - to} left)", 14, KeyTheme.Accent, bold: true);
            more.Gravity = GravityFlags.Center;
            Ripple(more);
            more.Click += (_, _) => Fill(grid, tiles, to);
            grid.AddView(more, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(48)));
        }
    }

    /// <summary>
    /// Loads a GIF into a tile (a file path, or a content:// URI from the GIF folder), scaled to it, off the main thread;
    /// animated on Android 9+, its first frame before.
    /// </summary>
    void Show(ImageView image, string source, int size)
    {
        bool isUri = source.StartsWith("content://", StringComparison.Ordinal);
        Task.Run(() =>
        {
            try
            {
                Drawable? d;
                if (OperatingSystem.IsAndroidVersionAtLeast(28))
                {
                    var src = isUri ? Android.Graphics.ImageDecoder.CreateSource(ContentResolver!, Android.Net.Uri.Parse(source)!)
                        : Android.Graphics.ImageDecoder.CreateSource(new Java.IO.File(source));
                    d = Android.Graphics.ImageDecoder.DecodeDrawable(src, new FitTo(size));
                }
                else
                {
                    Stream Open() => isUri ? ContentResolver!.OpenInputStream(Android.Net.Uri.Parse(source)!)! : File.OpenRead(source);
                    var bounds = new Android.Graphics.BitmapFactory.Options { InJustDecodeBounds = true };
                    using (var s = Open()) Android.Graphics.BitmapFactory.DecodeStream(s, null, bounds);
                    int sample = 1;
                    while (bounds.OutWidth / (sample * 2) >= size) sample *= 2;
                    using var s2 = Open();
                    d = Android.Graphics.BitmapFactory.DecodeStream(s2, null, new Android.Graphics.BitmapFactory.Options { InSampleSize = sample }) is { } bmp ? new BitmapDrawable(Resources, bmp) : null;
                }
                handler.Post(() =>
                {
                    image.SetImageDrawable(d);
                    if (OperatingSystem.IsAndroidVersionAtLeast(28) && d is AnimatedImageDrawable a) a.Start();
                });
            }
            catch (Exception) { } // a broken file stays an empty tile
        });
    }

    sealed class FitTo(int size) : Java.Lang.Object, Android.Graphics.ImageDecoder.IOnHeaderDecodedListener
    {
        public void OnHeaderDecoded(Android.Graphics.ImageDecoder decoder, Android.Graphics.ImageDecoder.ImageInfo info, Android.Graphics.ImageDecoder.Source source)
        {
            int w = info.Size.Width, h = info.Size.Height;
            float scale = Math.Min(1, (float)size / Math.Min(w, h));
            decoder.SetTargetSize(Math.Max(1, (int)(w * scale)), Math.Max(1, (int)(h * scale)));
        }
    }

    /// <summary>
    /// Inserts a GIF into the app, the way Gboard does (commitContent), with read access to that one file. Apps that
    /// don't take GIFs get told so; GIPHY ones get their link instead.
    /// </summary>
    void SendGif(string path, string? link)
    {
        var ic = CurrentInputConnection;
        var info = CurrentInputEditorInfo;
        if (ic is null || info is null) return;
        bool takesGifs = EditorInfoCompat.GetContentMimeTypes(info).Any(t => ClipDescription.CompareMimeTypes("image/gif", t));
        if (!takesGifs)
        {
            if (link is not null) { ClosePanel(); Apply(kb!.PasteClip(link)); }
            Toast.MakeText(this, link is null ? "This app doesn't take GIFs" : "This app doesn't take GIFs: sent the link", ToastLength.Short)?.Show();
            return;
        }
        var uri = AndroidX.Core.Content.FileProvider.GetUriForFile(this, FilesAuthority, new Java.IO.File(path))!;
        var content = new InputContentInfoCompat(uri, new ClipDescription("GIF", ["image/gif"]), link is null ? null : Android.Net.Uri.Parse(link));
        int flags = 0;
        if (OperatingSystem.IsAndroidVersionAtLeast(25)) flags = InputConnectionCompat.InputContentGrantReadUriPermission;
        else GrantUriPermission(info.PackageName, uri, ActivityFlags.GrantReadUriPermission);
        if (!InputConnectionCompat.CommitContent(ic, info, content, flags, null))
            Toast.MakeText(this, "The app didn't take the GIF", ToastLength.Short)?.Show();
    }

    /// <summary>The emoji pages' bottom bar, for the GIF panel: ABC, emoji, GIF (open), emoticons, backspace.</summary>
    LinearLayout BottomBar()
    {
        var theme = KeyTheme;
        var bar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        bar.SetGravity(GravityFlags.CenterVertical);
        var abc = Label("ABC", 15, theme.Text, bold: true);
        abc.Gravity = GravityFlags.Center;
        abc.Background = Rounded(theme.ModKey, 8);
        abc.Click += (_, _) => BackToKeys();
        bar.AddView(abc, new LinearLayout.LayoutParams(0, Dp(40), 1.5f) { LeftMargin = Dp(4), RightMargin = Dp(4) });
        bool hasEmoji = kb!.Layout.Find("emoji") is not null;
        bar.AddView(IconButton("mood", "Emoji", () => BackToKeys(hasEmoji ? "emoji" : null)), new LinearLayout.LayoutParams(0, Dp(48), 2));
        bar.AddView(IconButton("gif_box", "GIFs, open", () => { }, accent: true), new LinearLayout.LayoutParams(0, Dp(48), 2));
        var faces = Label(":-)", 15, theme.HintText);
        faces.Gravity = GravityFlags.Center;
        faces.ContentDescription = "Emoticons";
        Ripple(faces);
        faces.Click += (_, _) => BackToKeys(kb.Layout.Find(Emoji.EmoticonsId) is not null ? Emoji.EmoticonsId : null);
        bar.AddView(faces, new LinearLayout.LayoutParams(0, Dp(48), 2));
        bar.AddView(IconButton("backspace", "Delete", () => Apply(kb.Do(new BackspaceAction()))), new LinearLayout.LayoutParams(0, Dp(48), 1.5f));
        return bar;
    }
}

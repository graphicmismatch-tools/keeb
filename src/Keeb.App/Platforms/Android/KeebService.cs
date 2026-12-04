using Android.App;
using Android.Content;
using Android.InputMethodServices;
using Android.Media;
using Android.OS;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using AndroidX.Core.View;
using AndroidX.Core.View.Accessibility;
using AndroidX.CustomView.Widget;
using Keeb.Core;
using Keeb.Render;
using Microsoft.Maui.Graphics.Platform;
using AColor = Android.Graphics.Color;
using AView = Android.Views.View;
using Effect = Keeb.Core.Effect;
using Keycode = Android.Views.Keycode;
using Orientation = Android.Widget.Orientation;

namespace Keeb.App;

/// <summary>
/// The IME. A thin shell: touches go to Keeb.Core Gestures → KeyboardState, Effects come back and are applied to
/// the InputConnection; drawing is Keeb.Render's KeyboardDrawable. No MAUI UI is used here.
/// </summary>
[Service(Name = "com.graphicmismatch.keeb.KeebService", Label = "keeb", Process = ":ime", Permission = "android.permission.BIND_INPUT_METHOD", Exported = true)]
[IntentFilter(["android.view.InputMethod"])]
[MetaData("android.view.im", Resource = "@xml/method")]
public sealed partial class KeebService : InputMethodService
{
    Store store = null!;
    DateTime stamp;
    KeyboardState? kb;
    Gestures? gestures;
    readonly KeyboardDrawable drawable = new();
    KeyboardView? view;
    LinearLayout? bar, root;
    Handler handler = null!;
    bool ignoreNextSelection, sensitive;
    EditorInfo? editor;
    float density = 1;
    int? textLayout; // the layout to return to after a number field
    string? lastApp;

    static long Now => SystemClock.UptimeMillis();

    public override void OnCreate()
    {
        base.OnCreate();
        handler = new Handler(Looper.MainLooper!);
        density = Resources!.DisplayMetrics!.Density;
        Build();
        if (GetSystemService(ClipboardService) is Android.Content.ClipboardManager clipboard)
            clipboard.PrimaryClipChanged += (_, _) =>
            {
                // A default keyboard may read the clipboard. Clips an app marks sensitive (passwords, API 33+) are never kept.
                if (clipboard.PrimaryClip is not { ItemCount: > 0 } clip
                    || clip.Description?.Extras?.GetBoolean("android.content.extra.IS_SENSITIVE") == true) return;
                kb?.AddClip(clip.GetItemAt(0)?.CoerceToText(this)?.ToString() ?? "", Now);
            };
    }

    void Build()
    {
        store = new Store(FilesDir!.AbsolutePath); // drop dictionaries from the previous build so they're never saved again
        stamp = store.Stamp;
        var settings = store.LoadSettings();
        // The emoji layer becomes pages of every emoji this phone's font can draw (only here, never saved).
        var layouts = store.EnabledLayouts(settings).Select(l => settings.NumberRow ? NumberRow.Add(l) : l).Select(l => settings.AutoShift ? AutoShift.Add(l) : l)
            .Select(l => Emoji.Expand(l, CanDraw, settings.RecentEmoji)).ToList();
        // Number/phone fields jump to the numpad even when it isn't in the globe cycle.
        if (layouts.All(l => l.Name != "numpad") && store.Layout("numpad") is { } numpad) layouts.Add(numpad);
        var (current, incognito) = (kb?.Layout.Name, kb?.Incognito == true);
        kb = new KeyboardState(layouts, settings, store.Dictionary, store.Conversion) { Incognito = incognito, Pinned = store.LoadPinned(), Stats = store.LoadStats() }; // a settings change mustn't end incognito
        Task.Run(kb.Preload); // the other layouts' dictionaries, so switching to one doesn't stall the keys
        if (layouts.FindIndex(l => l.Name == current) is var keep and > 0) kb.SelectLayout(keep); // stay on the layout in use
        drawable.KeyLabel = kb.LabelFor;
        drawable.ActionLabel = kb.LabelFor;
        drawable.SpaceIcon = () => kb.Incognito ? "domino_mask" : null;
        drawable.Icon = a => Icons.For(a, kb.Shift, kb.Caps, EnterIcon(), kb.Recording, kb.CapsWord);
    }

    readonly Dictionary<string, bool> drawable_ = [];
    readonly Android.Graphics.Paint glyphs = new();
    /// <summary>Whether the system font has this emoji (newer ones show as boxes on older phones).</summary>
    bool CanDraw(string emoji) => !OperatingSystem.IsAndroidVersionAtLeast(23) ? true
        : drawable_.TryGetValue(emoji, out var ok) ? ok : drawable_[emoji] = glyphs.HasGlyph(emoji);

    public override AView OnCreateInputView()
    {
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        bar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        ForgetBarViews(); // they belonged to the old row
        root.AddView(bar, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, (int)(40 * density)));
        view = new KeyboardView(this, this) { Drawable = drawable };
        view.Access = new KeyAccess(view, this);
        ViewCompat.SetAccessibilityDelegate(view, view.Access);
        keys = new FrameLayout(this); // the keys, with the clipboard or GIF panel over them while one is open
        keys.AddView(view, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        root.AddView(keys, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, KeyboardHeight));
        // Android 15 draws the IME edge-to-edge: keep the bottom row clear of the navigation bar.
        root.SetOnApplyWindowInsetsListener(new NavBarPadding());
        this.root = root;
        return root;
    }

    /// <summary>The keys' height in pixels: a share of the screen, times the height setting, at most 70% of it.</summary>
    int KeyboardHeight
    {
        get
        {
            int screen = Resources!.DisplayMetrics!.HeightPixels;
            double share = Resources.Configuration!.Orientation == Android.Content.Res.Orientation.Landscape ? 0.45 : 0.32;
            // The number row adds height instead of squeezing the letters.
            // ponytail: measured on the layout in use when the field opens; the globe key doesn't resize.
            // A layout with its own number row (qwerty-numbers) grows the same way.
            float grow = kb is not null && kb.Layout.Layers[0].Rows is [{ Height: NumberRow.Height } digits, ..] rows
                && digits.Keys.All(k => k.Tap is TextAction { Text: [var c] } && char.IsDigit(c)) ? rows.Sum(r => r.Height) / (rows.Sum(r => r.Height) - NumberRow.Height) : 1;
            return (int)(screen * Math.Min(0.7, share * grow * Math.Clamp(kb?.Settings.Height ?? 1, 0.5f, 2f)));
        }
    }

    public override void OnStartInputView(EditorInfo? info, bool restarting)
    {
        base.OnStartInputView(info, restarting);
        if (store.Stamp != stamp) Build(); // the settings app changed something
        if (keys?.LayoutParameters is { } lp && lp.Height != KeyboardHeight) { lp.Height = KeyboardHeight; keys.LayoutParameters = lp; }
        ClosePanel(); // a new field starts on the keys
        editor = info;
        var type = info?.InputType ?? InputTypes.Null;
        var cls = type & InputTypes.MaskClass;
        var variation = type & InputTypes.MaskVariation;
        sensitive = variation is InputTypes.TextVariationPassword or InputTypes.TextVariationVisiblePassword or InputTypes.TextVariationWebPassword
            || (cls == InputTypes.ClassNumber && variation == InputTypes.NumberVariationPassword)
            || (type & InputTypes.TextFlagNoSuggestions) != 0
            || ((info?.ImeOptions ?? 0) & (ImeFlags)0x1000000) != 0; // IME_FLAG_NO_PERSONALIZED_LEARNING
        var kind = variation is InputTypes.TextVariationEmailAddress or InputTypes.TextVariationWebEmailAddress ? FieldKind.Email
            : variation == InputTypes.TextVariationUri ? FieldKind.Url : FieldKind.Text;
        var app = info?.PackageName;
        if (app is not null && app != lastApp) { lastApp = app; store.NoteApp(app); } // for the per-app settings list
        Apply(kb!.StartInput(sensitive, cls == InputTypes.ClassText ? kind : FieldKind.Text, app));
        int numpad = kb.Layouts.ToList().FindIndex(l => l.Name == "numpad");
        bool numeric = cls is InputTypes.ClassNumber or InputTypes.ClassPhone or InputTypes.ClassDatetime;
        if (numeric && numpad >= 0 && kb.LayoutIndex != numpad) { textLayout = kb.LayoutIndex; Apply(kb.SelectLayout(numpad)); }
        else if (!numeric && kb.LayoutIndex == numpad && textLayout is { } back) { textLayout = null; Apply(kb.SelectLayout(back)); }
        UpdateCaps();
        ShowKeys();
        handler.RemoveCallbacksAndMessages(null);
        (ticking, flingV) = (false, 0);
        WakeTick();
    }

    public override void OnFinishInputView(bool finishingInput)
    {
        base.OnFinishInputView(finishingInput);
        handler.RemoveCallbacksAndMessages(null);
        (ticking, flingV) = (false, 0);
        ClosePanel();
        kb?.TrimLearned(); // a bilingual merge isn't saved, so it's kept small here
        // Something changed on disk (e.g. "Forget learned words"): don't write this build's words back over it.
        if (!sensitive && store.Stamp == stamp) { store.SaveLearned(); stamp = store.Stamp; }
        if (kb is not null && store.Stamp == stamp) store.SaveStats(kb.Stats); // a reset in the settings app changes Stamp first
        // Recent emoji live in the settings; the settings app's own changes win (Build reloads them).
        if (kb is { RecentChanged: true } && store.Stamp == stamp) { store.Save(kb.Settings); stamp = store.Stamp; kb.RecentChanged = false; }
    }

    public override void OnUpdateSelection(int oldSelStart, int oldSelEnd, int newSelStart, int newSelEnd, int candidatesStart, int candidatesEnd)
    {
        base.OnUpdateSelection(oldSelStart, oldSelEnd, newSelStart, newSelEnd, candidatesStart, candidatesEnd);
        // ponytail: "was this our own edit?" is one flag per batch; a field that reformats text on its own can slip through.
        if (ignoreNextSelection) { ignoreNextSelection = false; return; }
        cursor = newSelEnd;
        if (kb is not null && (newSelStart != newSelEnd || candidatesStart < 0 || newSelEnd != candidatesEnd))
        {
            var fx = kb.Reset();
            // Landed at the end of a word (a tap, the space-bar cursor): reopen it so a typo can be fixed from the strip.
            // One batch with the reset: two would each report a selection, and each report would undo the other.
            if (newSelStart == newSelEnd && CurrentInputConnection is { } ic
                && ic.GetTextAfterCursor(1, 0)?.ToString() is var after && (after is not { Length: > 0 } || !Words.IsWordChar(after[0])))
                fx.AddRange(kb.Resume(ic.GetTextBeforeCursor(48, 0)?.ToString() ?? "", after == " "));
            Apply(fx);
            UpdateCaps();
        }
    }

    int cursor; // the caret, from the last selection update

    /// <summary>Auto-capitalize: the field says, from its own capitalization flags, whether the cursor wants a capital.</summary>
    void UpdateCaps()
    {
        if (kb is null || editor is null || CurrentInputConnection is not { } ic) return;
        var mode = ic.GetCursorCapsMode((CapitalizationMode)(int)(editor.InputType & (InputTypes.TextFlagCapCharacters | InputTypes.TextFlagCapWords | InputTypes.TextFlagCapSentences)));
        Apply(kb.CapsHint(mode != 0));
    }

    // The timer for long-press, key repeat, hold behaviors, composer timeouts and scanning. One Java Runnable, made
    // once: posting a C# method makes a new Java object each time (33 a second), which .NET only frees on its next
    // collection, so over days of use they piled up and every collection got slower. It also stops when idle.
    Runner? tickRunner, flingRunner;
    bool ticking;
    long lastInput; // the last touch or physical key
    /// <summary>How long after the last input the timer keeps running: past every hold, tap-dance and multitap window.</summary>
    const int TickIdleMs = 3000;

    sealed class Runner(Action run) : Java.Lang.Object, Java.Lang.IRunnable
    {
        public void Run() => run();
    }

    /// <summary>Starts the timer if it isn't running (on any input).</summary>
    void WakeTick()
    {
        lastInput = Now;
        if (ticking) return;
        ticking = true;
        handler.PostDelayed(tickRunner ??= new Runner(Tick), 30);
    }

    void Tick()
    {
        if (kb is null || gestures is null) { handler.PostDelayed(tickRunner!, 30); return; }
        long ms = Now;
        foreach (var g in gestures.Tick(ms)) OnGesture(g);
        if (scanner is not null && ms >= nextScan) { scanner.Step(); nextScan = ms + Math.Max(250, kb.Settings.ScanMs); view?.Invalidate(); }
        Apply(kb.Tick(ms));
        // Keep going while something can still happen without new input; else sleep until the next touch.
        if (scanner is not null || gestures.Pointers.Count > 0 || ms - lastInput < TickIdleMs) handler.PostDelayed(tickRunner!, 30);
        else ticking = false;
    }

    // ---- Physical keyboard ----

    readonly HashSet<Keycode> ate = []; // keys whose down keeb took, so their up doesn't reach the app alone

    /// <summary>With a composer (Hangul, ITRANS, pinyin…), physical keys type through it; everything else goes to the app.</summary>
    public override bool OnKeyDown(Keycode keyCode, KeyEvent? e)
    {
        WakeTick();
        // Scanning: a switch is a key, usually space, enter or a gamepad button.
        if (scanner is not null && keyCode is Keycode.Space or Keycode.Enter or Keycode.DpadCenter or Keycode.ButtonA or Keycode.Button1)
        {
            if (e?.RepeatCount == 0) ScanPress();
            ate.Add(keyCode);
            return true;
        }
        const MetaKeyStates shortcut = MetaKeyStates.CtrlMask | MetaKeyStates.AltMask | MetaKeyStates.MetaMask;
        if (kb is not null && e is not null && (e.MetaState & shortcut) == 0)
        {
            string? text = keyCode switch
            {
                Keycode.Del => "\b", Keycode.Enter or Keycode.NumpadEnter => "\n", Keycode.Space => " ",
                _ => e.GetUnicodeChar(e.MetaState) is > 0 and var u && !char.IsControl((char)u) ? ((char)u).ToString() : null,
            };
            if (text is not null && kb.HardwareKey(text) is { } fx) { Apply(fx); ate.Add(keyCode); return true; }
        }
        return base.OnKeyDown(keyCode, e);
    }

    public override bool OnKeyUp(Keycode keyCode, KeyEvent? e) => ate.Remove(keyCode) || base.OnKeyUp(keyCode, e);

    /// <summary>
    /// Never the full-screen text box Android uses in landscape by default: the app stays visible above the keys,
    /// which take under half the height there.
    /// </summary>
    public override bool OnEvaluateFullscreenMode() => false;

    /// <summary>Android hides the keys while a physical keyboard is attached; composers still need their candidate strip.</summary>
    public override bool OnEvaluateInputViewShown() => base.OnEvaluateInputViewShown() || kb?.Composer is not null;

    bool HardwareKeyboard => Resources!.Configuration is { } c
        && c.Keyboard != Android.Content.Res.KeyboardType.Nokeys && c.HardKeyboardHidden == Android.Content.Res.HardKeyboardHidden.No;

    /// <summary>With a physical keyboard, a composer layout shows only its candidate strip, not the keys too.</summary>
    void ShowKeys()
    {
        if (view is null) return;
        var want = HardwareKeyboard && kb?.Composer is not null ? ViewStates.Gone : ViewStates.Visible;
        if (view.Visibility != want) view.Visibility = want;
    }

    // ---- Touch ----

    Scanner? scanner;
    long nextScan;

    /// <summary>The switch, in scanning mode: pick the row, or type the key (as TalkBack's click does).</summary>
    void ScanPress()
    {
        if (scanner?.Press() is { } key) TypeKey(key);
        if (scanner is not null) nextScan = Now + Math.Max(250, kb!.Settings.ScanMs) * 3 / 2; // a moment longer on the first one
        view?.Invalidate();
    }

    internal void OnTouch(MotionEvent e)
    {
        if (gestures is null) return;
        WakeTick();
        if (scanner is not null) // every touch is the switch
        {
            if (e.ActionMasked is MotionEventActions.Down or MotionEventActions.PointerDown) ScanPress();
            return;
        }
        int i = e.ActionIndex;
        float X(int idx) => e.GetX(idx) / density;
        float Y(int idx) => e.GetY(idx) / density;
        long ms = e.EventTime;
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down or MotionEventActions.PointerDown:
                flingV = 0; // a touch stops a fling
                Feed(gestures.Down(e.GetPointerId(i), X(i), Y(i), ms));
                break;
            case MotionEventActions.Move:
                for (int p = 0; p < e.PointerCount; p++) Feed(gestures.Move(e.GetPointerId(p), X(p), Y(p), ms));
                break;
            case MotionEventActions.Up or MotionEventActions.PointerUp:
                Feed(gestures.Up(e.GetPointerId(i), X(i), Y(i), ms));
                break;
            case MotionEventActions.Cancel:
                for (int p = 0; p < e.PointerCount; p++) Feed(gestures.Up(e.GetPointerId(p), X(p), Y(p), ms));
                break;
        }
        view?.Invalidate();
    }

    Vibrator? vibrator;
    VibrationEffect? buzz;
    int buzzMs;
    AudioManager? audio;
    Vibrator? Vibrate => vibrator ??= OperatingSystem.IsAndroidVersionAtLeast(31)
        ? (GetSystemService(VibratorManagerService) as VibratorManager)?.DefaultVibrator
        : GetSystemService(VibratorService) as Vibrator;

    void Feed(List<Gesture> list) { foreach (var g in list) OnGesture(g); }

    void OnGesture(Gesture g)
    {
        if (g.Kind == GestureKind.Press)
        {
            var s = kb!.Effective;
            // Made once and reused: a new Java object on every key press would pile up the same way the timer's did.
            if (s.Haptics && s.VibrationMs > 0 && OperatingSystem.IsAndroidVersionAtLeast(26) && Vibrate is { } v)
            {
                if (buzzMs != s.VibrationMs) (buzz, buzzMs) = (VibrationEffect.CreateOneShot(s.VibrationMs, VibrationEffect.DefaultAmplitude), s.VibrationMs);
                v.Vibrate(buzz);
            }
            else if (s.Haptics) view?.PerformHapticFeedback(FeedbackConstants.KeyboardTap);
            if (s.Sound) (audio ??= GetSystemService(AudioService) as AudioManager)?.PlaySoundEffect(SoundEffect.KeyClick, s.SoundVolume > 0 ? s.SoundVolume : -1);
        }
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        Apply(kb!.Handle(g));
        // How long a key took (typing it and updating the text and suggestions), per day, in the typing stats.
        if (g.Final && g.Kind != GestureKind.Release) kb.Stats.NoteKeyTime(DateTime.Today, System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        if (g.Kind == GestureKind.Release && g.Velocity != 0) Fling(g.Velocity);
        view?.Invalidate();
    }

    // ---- Fling: the emoji grid keeps scrolling after a quick drag, slowing down ----

    float flingV; // units per ms, down is positive
    long flingAt;

    void Fling(float v)
    {
        bool running = flingV != 0;
        (flingV, flingAt) = (Math.Clamp(v, -8, 8), Now);
        if (!running) handler.PostDelayed(flingRunner ??= new Runner(FlingStep), 16);
    }

    void FlingStep()
    {
        if (flingV == 0 || kb is null) return;
        long t = Now;
        float dt = Math.Clamp(t - flingAt, 1, 50);
        flingAt = t;
        var fx = kb.ScrollBy(flingV * dt);
        flingV *= MathF.Pow(0.997f, dt); // about half the speed every 230 ms
        if (fx.Count == 0 || MathF.Abs(flingV) < 0.02f) flingV = 0; // at an end, or slow enough
        Apply(fx);
        if (flingV != 0) handler.PostDelayed(flingRunner!, 16);
    }

    internal void OnSizeChanged(int w, int h)
    {
        if (kb is null || w == 0 || h == 0) return;
        Relayout(w, h);
    }

    void Relayout(int w, int h)
    {
        bool landscape = Resources!.Configuration!.Orientation == Android.Content.Res.Orientation.Landscape;
        var geo = new Geometry(kb!.Layout, kb.Layer.Id, w / density, h / density, landscape, kb.Settings, kb.Scroll);
        kb.Geometry = geo;
        if (gestures is null) gestures = new Gestures(geo, kb.Effective);
        else { gestures.Geometry = geo; gestures.Settings = kb.Effective; }
        drawable.Geometry = geo;
        drawable.Theme = KeyTheme;
        var bg = AColor.ParseColor(KeyTheme.Background);
        root?.SetBackgroundColor(bg); // fills the nav-bar padding and the empty suggestion strip
        bar?.SetBackgroundColor(bg);
        view?.Access?.InvalidateRoot(); // new keys for TalkBack
        drawable.Pointers = gestures.Pointers;
        drawable.Touches = kb.Effective.ShowTouches ? gestures : null;
        if (!kb.Settings.Scanning) scanner = null;
        else if (scanner is null) { scanner = new Scanner(geo); nextScan = Now + kb.Settings.ScanMs; }
        else scanner.Geometry = geo;
        drawable.Scan = scanner;
        drawable.KeyPreview = kb.Effective.KeyPreview;
        drawable.PreviewOnKey = kb.Effective.KeyPreviewOnKey;
        drawable.ShowLongPressHints = kb.Effective.LongPress;
        drawable.ShowFlickHints = kb.Effective.Flick;
        (drawable.Margin, drawable.Padding, drawable.LabelScale) = (kb.Effective.KeyMargin, kb.Effective.KeyPadding, kb.Effective.LabelScale);
        view?.Invalidate();
    }

    // ---- Effects → editor ----

    void Apply(List<Effect> effects)
    {
        if (effects.Count == 0) return;
        var ic = CurrentInputConnection;
        bool edited = false;
        ic?.BeginBatchEdit();
        foreach (var fx in effects)
        {
            switch (fx)
            {
                case Commit c: ic?.CommitText(c.Text, 1); edited = true; break;
                case SetComposing s: ic?.SetComposingText(s.Text, 1); edited = true; break;
                case FinishComposing: ic?.FinishComposingText(); break;
                case DeleteBackward d: for (int n = 0; n < d.Count; n++) Key(Keycode.Del); edited = true; break;
                case DeleteText d: ic?.DeleteSurroundingText(d.Length, 0); edited = true; break;
                case DeleteWordsBackward d: ic?.DeleteSurroundingText(WordsBefore(ic, d.Count), 0); edited = true; break;
                case SendKey k: SendKeyEffect(ic, k); edited = true; break;
                case MoveCursor m: MoveCursorBy(ic, m.Dx, m.Select); break;
                case MarkComposing m: ic?.SetComposingRegion(cursor - m.Length, cursor); break;
                case Enter: DoEnter(ic); edited = true; break;
                case ShowLayout: ClosePanel(); if (view is { Width: > 0 } v) Relayout(v.Width, v.Height); break;
                case GifSearch g: OpenGifs(g.Query); break;
                case Scrolled: if (view is { Width: > 0 } scv) Relayout(scv.Width, scv.Height); break;
                case Redraw: view?.Invalidate(); view?.Access?.InvalidateRoot(); break; // shift state is in the descriptions
                case Suggestions s: ShowSuggestions(s); break;
                case Utility u: DoUtility(ic, u.Util); edited = true; break;
                case Speak s: Say(s); break;
                case SettingsChanged s: store.Save(s.Settings); stamp = store.Stamp; if (view is { Width: > 0 } sv) Relayout(sv.Width, sv.Height); break;
            }
        }
        ic?.EndBatchEdit();
        if (edited) { ignoreNextSelection = true; UpdateCaps(); }
    }

    void Key(Keycode code, MetaKeyStates meta = 0)
    {
        var ic = CurrentInputConnection;
        long t = Now;
        ic?.SendKeyEvent(new KeyEvent(t, t, KeyEventActions.Down, code, 0, meta));
        ic?.SendKeyEvent(new KeyEvent(t, t, KeyEventActions.Up, code, 0, meta));
    }

    /// <summary>
    /// Moves the caret inside the field. Arrow key events would walk focus out of the field at either end,
    /// so the position is set directly and clamped, stepping over surrogate pairs. Select keeps the selection's start.
    /// </summary>
    static void MoveCursorBy(IInputConnection? ic, int dx, bool select = false)
    {
        var et = ic?.GetExtractedText(new ExtractedTextRequest(), 0);
        if (et?.Text is null) return;
        var text = et.Text.ToString();
        int pos = Math.Clamp(et.StartOffset + et.SelectionEnd, 0, et.StartOffset + text.Length);
        for (int n = 0; n < Math.Abs(dx); n++)
        {
            int i = pos - et.StartOffset;
            if (dx < 0 && i > 0) pos -= i > 1 && char.IsLowSurrogate(text[i - 1]) && char.IsHighSurrogate(text[i - 2]) ? 2 : 1;
            else if (dx > 0 && i < text.Length) pos += i + 1 < text.Length && char.IsHighSurrogate(text[i]) ? 2 : 1;
        }
        ic!.SetSelection(select ? et.StartOffset + et.SelectionStart : pos, pos);
    }

    void DoUtility(IInputConnection? ic, Util u)
    {
        const MetaKeyStates ctrl = MetaKeyStates.CtrlOn | MetaKeyStates.CtrlLeftOn;
        switch (u)
        {
            case Util.Cut: ic?.PerformContextMenuAction(Android.Resource.Id.Cut); break;
            case Util.Copy: ic?.PerformContextMenuAction(Android.Resource.Id.Copy); break;
            case Util.Paste: ic?.PerformContextMenuAction(Android.Resource.Id.Paste); break;
            case Util.PastePlain: ic?.PerformContextMenuAction(Android.Resource.Id.PasteAsPlainText); break;
            case Util.SelectAll: ic?.PerformContextMenuAction(Android.Resource.Id.SelectAll); break;
            // TextView and most editors take the desktop shortcuts; there is no context-menu id for undo.
            case Util.Undo: Key(Keycode.Z, ctrl); break;
            case Util.Redo: Key(Keycode.Z, ctrl | MetaKeyStates.ShiftOn | MetaKeyStates.ShiftLeftOn); break;
            case Util.Find: Key(Keycode.F, ctrl); break;
            case Util.DeleteWordForward:
            {
                var after = ic?.GetTextAfterCursor(256, 0)?.ToString() ?? "";
                int i = 0;
                while (i < after.Length && char.IsWhiteSpace(after[i])) i++;
                while (i < after.Length && !char.IsWhiteSpace(after[i])) i++;
                ic?.DeleteSurroundingText(0, i);
                break;
            }
            case Util.ToggleCase: ToggleCase(ic); break;
            case Util.MediaPlayPause: Media(Keycode.MediaPlayPause); break;
            case Util.MediaNext: Media(Keycode.MediaNext); break;
            case Util.MediaPrevious: Media(Keycode.MediaPrevious); break;
            case Util.VolumeUp: Volume(Adjust.Raise); break;
            case Util.VolumeDown: Volume(Adjust.Lower); break;
            case Util.VolumeMute: Volume(Adjust.ToggleMute); break;
            case Util.HideKeyboard: RequestHideSelf(0); break;
            case Util.SwitchKeyboard:
                if (!SwitchToPreviousInputMethod())
                    (GetSystemService(InputMethodService) as InputMethodManager)?.ShowInputMethodPicker();
                break;
            case Util.Clipboard: OpenClipboard(); break;
            case Util.Gifs: OpenGifs(); break;
            case Util.OpenSettings:
                StartActivity(new Intent(this, typeof(MainActivity)).AddFlags(ActivityFlags.NewTask));
                break;
        }
    }

    void Media(Keycode code)
    {
        var audio = GetSystemService(AudioService) as AudioManager;
        long t = Now;
        audio?.DispatchMediaKeyEvent(new KeyEvent(t, t, KeyEventActions.Down, code, 0));
        audio?.DispatchMediaKeyEvent(new KeyEvent(t, t, KeyEventActions.Up, code, 0));
    }

    void Volume(Adjust direction) =>
        (GetSystemService(AudioService) as AudioManager)?.AdjustStreamVolume(Android.Media.Stream.Music, direction, VolumeNotificationFlags.ShowUi);

    /// <summary>Cycles the selection (or the word before the cursor) lower → UPPER → Title, keeping it selected.</summary>
    void ToggleCase(IInputConnection? ic)
    {
        if (ic?.GetExtractedText(new ExtractedTextRequest(), 0) is not { Text: { } all } et) return;
        var text = all.ToString();
        int start = et.SelectionStart, end = et.SelectionEnd;
        if (start == end) // no selection: the word before the cursor
        {
            while (start > 0 && !char.IsWhiteSpace(text[start - 1])) start--;
            if (start == end) return;
        }
        var swapped = Words.CycleCase(text[start..end], kb!.Layout.Language);
        ic.SetSelection(start + et.StartOffset, end + et.StartOffset);
        ic.CommitText(swapped, 1);
        ic.SetSelection(start + et.StartOffset, start + et.StartOffset + swapped.Length);
    }

    static int WordsBefore(IInputConnection? ic, int count)
    {
        var text = ic?.GetTextBeforeCursor(256, 0)?.ToString() ?? "";
        int i = text.Length;
        for (int n = 0; n < count && i > 0; n++)
        {
            while (i > 0 && char.IsWhiteSpace(text[i - 1])) i--;
            while (i > 0 && !char.IsWhiteSpace(text[i - 1])) i--;
        }
        return text.Length - i;
    }

    void SendKeyEffect(IInputConnection? ic, SendKey k)
    {
        MetaKeyStates meta = 0;
        if (k.Mods.HasFlag(Mods.Ctrl)) meta |= MetaKeyStates.CtrlOn | MetaKeyStates.CtrlLeftOn;
        if (k.Mods.HasFlag(Mods.Alt)) meta |= MetaKeyStates.AltOn | MetaKeyStates.AltLeftOn;
        if (k.Mods.HasFlag(Mods.Meta)) meta |= MetaKeyStates.MetaOn | MetaKeyStates.MetaLeftOn;
        if (Enum.TryParse<KeyCode>(k.Code, out var named)) { Key(Map(named), meta); return; }
        if (meta == 0) { ic?.CommitText(k.Code, 1); return; }
        // A character with modifiers (Ctrl+C): find its key through the virtual key map.
        var events = KeyCharacterMap.Load(-1)!.GetEvents(k.Code.ToLowerInvariant().ToCharArray());
        var down = events?.FirstOrDefault(e => e.Action == KeyEventActions.Down);
        if (down is not null) Key(down.KeyCode, meta);
        else ic?.CommitText(k.Code, 1);
    }

    static Keycode Map(KeyCode c) => c switch
    {
        KeyCode.Left => Keycode.DpadLeft, KeyCode.Right => Keycode.DpadRight, KeyCode.Up => Keycode.DpadUp, KeyCode.Down => Keycode.DpadDown,
        KeyCode.Home => Keycode.MoveHome, KeyCode.End => Keycode.MoveEnd, KeyCode.PageUp => Keycode.PageUp, KeyCode.PageDown => Keycode.PageDown,
        KeyCode.Tab => Keycode.Tab, KeyCode.Esc => Keycode.Escape, KeyCode.Delete => Keycode.ForwardDel, KeyCode.Insert => Keycode.Insert,
        >= KeyCode.F1 and <= KeyCode.F12 => Keycode.F1 + (c - KeyCode.F1),
        _ => Keycode.Unknown,
    };

    ImeAction EditorAction => editor is null ? ImeAction.None
        : (editor.ImeOptions & ImeFlags.NoEnterAction) != 0 ? ImeAction.None
        : (ImeAction)((int)editor.ImeOptions & (int)ImeAction.ImeMaskAction);

    void DoEnter(IInputConnection? ic)
    {
        bool multiline = editor is not null && (editor.InputType & InputTypes.TextFlagMultiLine) != 0;
        var action = EditorAction;
        if (!multiline && action is not (ImeAction.None or ImeAction.Unspecified)) ic?.PerformEditorAction(action);
        else Key(Keycode.Enter);
    }

    // ---- Spoken echo ----

    Android.Speech.Tts.TextToSpeech? tts;
    bool ttsReady;
    string? ttsLanguage;
    readonly List<Speak> unsaid = [];

    /// <summary>Text-to-speech starts on the first thing to say, so it costs nothing while echo is off.</summary>
    void Say(Speak s)
    {
        if (tts is null) tts = new Android.Speech.Tts.TextToSpeech(this, new TtsReady(ok => { ttsReady = ok; if (ok) { foreach (var u in unsaid) Say(u); } unsaid.Clear(); }));
        if (!ttsReady) { if (unsaid.Count < 20) unsaid.Add(s); return; }
        if (s.Language != ttsLanguage) { ttsLanguage = s.Language; tts.SetLanguage(Java.Util.Locale.ForLanguageTag(s.Language)); }
        // A character interrupts the one before (fast typing shouldn't queue up); words are said in turn.
        var mode = kb?.Settings.Echo == Echo.Characters ? Android.Speech.Tts.QueueMode.Flush : Android.Speech.Tts.QueueMode.Add;
        tts.Speak(s.Text == " " ? "space" : s.Text, mode, null, null);
    }

    sealed class TtsReady(Action<bool> done) : Java.Lang.Object, Android.Speech.Tts.TextToSpeech.IOnInitListener
    {
        public void OnInit(Android.Speech.Tts.OperationResult status) => done(status == Android.Speech.Tts.OperationResult.Success);
    }

    public override void OnDestroy()
    {
        tts?.Shutdown();
        base.OnDestroy();
    }

    // ---- Accessibility (TalkBack) ----

    // ponytail: one pointer, so TalkBack can't type chords (braille, chord-en); custom actions per chord if it's asked for.
    const int AccessPointer = 1000; // a pointer id no finger uses

    /// <summary>The index in Geometry.Keys of the key at a point in view pixels.</summary>
    internal int? KeyIndexAt(float x, float y)
    {
        if (kb?.Geometry is not { } geo || geo.HitTest(x / density, y / density) is not { } box) return null;
        int i = geo.Keys.ToList().IndexOf(box);
        return i < 0 ? null : i;
    }

    internal IReadOnlyList<KeyBox> AccessKeys => kb?.Geometry?.Keys ?? [];

    internal string Describe(Key key) => key.Tap is EnterAction && EditorAction is not (ImeAction.None or ImeAction.Unspecified)
        ? EditorAction.ToString() : kb!.Describe(key);

    /// <summary>Types a key as a quick tap, for TalkBack's click action.</summary>
    internal void TypeKey(int index)
    {
        if (index >= 0 && index < AccessKeys.Count) TypeKey(AccessKeys[index].Key);
    }

    void TypeKey(Key key)
    {
        long t = Now;
        OnGesture(new Gesture(GestureKind.Press, AccessPointer, key, t));
        OnGesture(new Gesture(GestureKind.Tap, AccessPointer, key, t) { Final = true });
    }

    internal float Density => density;

    /// <summary>A key's long-press choices and flicks, each with what TalkBack says for it and the gesture that types it.</summary>
    internal List<(string Label, Func<Gesture, Gesture> Gesture)> ExtraActions(Key key)
    {
        var list = new List<(string, Func<Gesture, Gesture>)>();
        if (kb is null) return list;
        var s = kb.Effective;
        if (s.LongPress)
        {
            var popup = kb.Layout.LongPressFor(key);
            for (int i = 0; i < popup.Count; i++)
            {
                int choice = i;
                list.Add(($"Type {kb.Describe(popup[i])}", g => g with { Kind = GestureKind.LongPress, Choice = choice }));
            }
        }
        if (s.Flick)
        {
            foreach (var (dir, a) in key.Flick)
                if (dir != FlickDir.Return) list.Add(($"Flick {dir}: {kb.Describe(a)}", g => g with { Kind = GestureKind.Flick, Dir = dir }));
            if (key.Circle is { } c) list.Add(($"Circle: {kb.Describe(c)}", g => g with { Kind = GestureKind.Circle }));
        }
        // On the emoji grid: a page down or up, since TalkBack users can't drag it.
        if (kb.Layer.Scroll is { } area && kb.Geometry is { } geo && geo.Keys.FirstOrDefault(b => b.Key == key) is { } box && geo.Scrolls(box))
        {
            float page = area.Visible * geo.ScrollRowHeight;
            if (geo.Scroll < geo.ScrollMax) list.Add(("Scroll down", g => g with { Kind = GestureKind.Scroll, Delta = -page }));
            if (geo.Scroll > 0) list.Add(("Scroll up", g => g with { Kind = GestureKind.Scroll, Delta = page }));
        }
        return list;
    }

    /// <summary>Types a key by a gesture other than a tap (an accent or flick, from TalkBack's actions).</summary>
    internal void TypeGesture(Key key, Func<Gesture, Gesture> make)
    {
        long t = Now;
        OnGesture(new Gesture(GestureKind.Press, AccessPointer, key, t));
        OnGesture(make(new Gesture(GestureKind.Tap, AccessPointer, key, t) { Final = true }));
    }

    string EnterIcon() => EditorAction switch
    {
        ImeAction.Search => "search", ImeAction.Send => "send", ImeAction.Go or ImeAction.Next => "arrow_forward",
        ImeAction.Previous => "arrow_back", ImeAction.Done => "check", _ => "keyboard_return",
    };

    bool SystemDark => (Resources!.Configuration!.UiMode & Android.Content.Res.UiMode.NightMask) == Android.Content.Res.UiMode.NightYes;

    /// <summary>The colors in use: the layout's own, else the theme picked in settings ("auto" follows the system).</summary>
    Theme KeyTheme => Themes.Resolve(kb!.Layout, kb.Settings, SystemDark);

    public override void OnConfigurationChanged(Android.Content.Res.Configuration? newConfig)
    {
        base.OnConfigurationChanged(newConfig!);
        ShowKeys(); // a keyboard plugged in or out
        if (view is { Width: > 0 } v) Relayout(v.Width, v.Height); // dark mode toggled: re-resolve "auto"
    }
    // ---- Suggestion strip ----

    void ShowSuggestions(Suggestions s)
    {
        if (bar is null) return;
        bar.RemoveAllViews();
        var theme = KeyTheme;
        bar.SetBackgroundColor(AColor.ParseColor(theme.Background));
        bar.LayoutDirection = Words.Culture(kb!.Layout.Language).TextInfo.IsRightToLeft ? Android.Views.LayoutDirection.Rtl : Android.Views.LayoutDirection.Ltr;
        if (s.Query is { } query)
        {
            var label = queryView ??= new TextView(this) { Gravity = GravityFlags.CenterVertical, TextSize = 15 };
            label.Text = query + "▏";
            label.ContentDescription = "Search: " + query;
            label.SetCompoundDrawablesRelative(Icon("search", theme.Accent, 18), null, null, null);
            label.CompoundDrawablePadding = (int)(6 * density);
            label.SetPadding((int)(12 * density), 0, (int)(8 * density), 0);
            label.SetTextColor(AColor.ParseColor(theme.Accent));
            label.LayoutParameters ??= new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.MatchParent);
            bar.AddView(label);
        }
        if (s.Clips) { ShowClips(s.Words, s.Pinned, theme); return; }
        // Kanji, hanzi and other conversion candidates can be many: all of them, in the row that scrolls.
        if (kb.Composer is not null && s.Words.Count > 3) { ShowClips([.. s.Words.Take(50)], 0, theme); return; } // 50 views at most per keystroke
        if (s.Words.Count == 0 && kb.Settings.Toolbar) { ShowToolbar(theme); return; }
        // Like Gboard: with three suggestions the first (the likeliest) sits in the middle, the others either side.
        // The same three views every time (made once per keyboard view): new ones on each keystroke would pile up as
        // Java objects until .NET's next collection.
        int count = Math.Min(3, s.Words.Count);
        int[] slots = count == 3 ? [1, 0, 2] : [.. Enumerable.Range(0, count)];
        for (int slot = 0; slot < count; slot++)
        {
            int i = slots[slot];
            if (slot > 0)
            {
                var line = dividers[slot - 1] ??= Divider(theme);
                var c = AColor.ParseColor(theme.HintText);
                line.SetBackgroundColor(AColor.Argb(70, c.R, c.G, c.B));
                line.LayoutParameters ??= new LinearLayout.LayoutParams((int)Math.Max(1, density), (int)(20 * density)) { Gravity = GravityFlags.CenterVertical };
                bar.AddView(line);
            }
            var tv = suggestionViews[slot] ??= SuggestionView(slot);
            slotIndex[slot] = i;
            tv.Text = s.Words[i];
            tv.SetTextColor(AColor.ParseColor(i == s.Highlight ? theme.Accent : theme.Text));
            tv.SetTypeface(null, i == s.Highlight ? Android.Graphics.TypefaceStyle.Bold : Android.Graphics.TypefaceStyle.Normal);
            tv.LayoutParameters ??= new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.MatchParent, 1);
            bar.AddView(tv);
        }
    }

    // The suggestion row's reusable views; OnCreateInputView makes a new row, and these go with the old one.
    readonly TextView?[] suggestionViews = new TextView?[3];
    readonly AView?[] dividers = new AView?[2];
    readonly int[] slotIndex = new int[3]; // which suggestion each slot shows
    readonly PlatformGraphicsView?[] toolbarButtons = new PlatformGraphicsView?[ToolbarItems.Length];
    readonly List<TextView> clipViews = [];
    HorizontalScrollView? clipScroll;
    TextView? queryView;

    // Icons for text views, made once per icon, color and size (they're Java objects: not one per keystroke).
    readonly Dictionary<(string, string, int), IconDrawable> icons = [];
    IconDrawable Icon(string name, string color, int dp) =>
        icons.TryGetValue((name, color, dp), out var d) ? d : icons[(name, color, dp)] = new IconDrawable(name, Argb(color), (int)(dp * density));

    void ForgetBarViews()
    {
        Array.Clear(suggestionViews);
        Array.Clear(dividers);
        Array.Clear(toolbarButtons);
        clipViews.Clear();
        clipScroll = null;
        queryView = null;
    }

    TextView SuggestionView(int slot)
    {
        var tv = new TextView(this) { Gravity = GravityFlags.Center, TextSize = 16, Ellipsize = TextUtils.TruncateAt.End };
        tv.SetSingleLine(true);
        tv.SetPadding((int)(6 * density), 0, (int)(6 * density), 0);
        Ripple(tv);
        tv.Click += (_, _) => Apply(kb!.PickSuggestion(slotIndex[slot]));
        tv.LongClick += (_, _) => // forget a word keeb learned by mistake
        {
            var (fx, gone) = kb!.ForgetSuggestion(slotIndex[slot]);
            if (gone is null) return;
            view?.PerformHapticFeedback(FeedbackConstants.LongPress);
            Toast.MakeText(this, $"Forgot “{gone}”", ToastLength.Short)?.Show();
            Apply(fx);
        };
        return tv;
    }

    /// <summary>A thin line between suggestions, in the theme's hint color, faded.</summary>
    AView Divider(Theme theme)
    {
        var line = new AView(this);
        var c = AColor.ParseColor(theme.HintText);
        line.SetBackgroundColor(AColor.Argb(70, c.R, c.G, c.B));
        return line;
    }

    /// <summary>Android's own touch ripple, so suggestions and toolbar buttons answer a tap the way system buttons do.</summary>
    void Ripple(AView v)
    {
        var value = new Android.Util.TypedValue();
        if (Theme?.ResolveAttribute(Android.Resource.Attribute.SelectableItemBackgroundBorderless, value, true) == true)
            v.SetBackgroundResource(value.ResourceId);
    }

    static readonly (string Icon, Util Util, string Name)[] ToolbarItems =
        [("settings", Util.OpenSettings, "Settings"), ("content_paste", Util.Clipboard, "Clipboard"), ("domino_mask", Util.Incognito, "Incognito")];

    /// <summary>
    /// Gboard-style toolbar, in the suggestion row while it has nothing else to show: settings, clipboard and incognito
    /// (drawn in the accent color while it's on). Suggestions take the row back as soon as there are any.
    /// </summary>
    void ShowToolbar(Theme theme)
    {
        for (int b = 0; b < ToolbarItems.Length; b++)
        {
            var (icon, util, name) = ToolbarItems[b];
            bool on = util == Util.Incognito && kb!.Incognito;
            var button = toolbarButtons[b] ??= ToolbarButton(util);
            button.Drawable = new ToolbarIcon(icon, on ? theme.Accent : theme.HintText);
            button.ContentDescription = on ? $"{name}, on" : name;
            button.Invalidate();
            button.LayoutParameters ??= new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.MatchParent, 1);
            bar!.AddView(button);
        }
    }

    PlatformGraphicsView ToolbarButton(Util util)
    {
        var button = new PlatformGraphicsView(this) { Clickable = true, Focusable = true };
        Ripple(button);
        button.Click += (_, _) =>
        {
            button.PerformHapticFeedback(FeedbackConstants.KeyboardTap);
            Apply(kb!.Do(new UtilAction(util)));
            if (util == Util.Incognito)
            {
                Toast.MakeText(this, kb.Incognito ? "Incognito: nothing is learned or kept" : "Incognito off", ToastLength.Short)?.Show();
                ShowSuggestions(new Suggestions([])); // redraw the toolbar with the new state
            }
        };
        return button;
    }

    sealed class ToolbarIcon(string name, string color) : Microsoft.Maui.Graphics.IDrawable
    {
        public void Draw(Microsoft.Maui.Graphics.ICanvas canvas, Microsoft.Maui.Graphics.RectF r)
        {
            canvas.FillColor = Microsoft.Maui.Graphics.Color.FromArgb(color);
            Icons.Draw(canvas, name, r, MathF.Min(r.Width, r.Height) * 0.55f);
        }
    }

    /// <summary>A row of one-line choices that scrolls sideways: emoji search results and conversion candidates.</summary>
    void ShowClips(IReadOnlyList<string> clips, int pinned, Theme theme)
    {
        // Emoji search results and candidates change on every keystroke: the same views, refilled.
        if (clipScroll is null)
        {
            clipScroll = new HorizontalScrollView(this) { HorizontalScrollBarEnabled = false };
            clipScroll.AddView(new LinearLayout(this) { Orientation = Orientation.Horizontal },
                new ViewGroup.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.MatchParent));
        }
        var row = (LinearLayout)clipScroll.GetChildAt(0)!;
        row.RemoveAllViews();
        for (int i = 0; i < clips.Count; i++)
        {
            if (i == clipViews.Count)
            {
                int index = i;
                var made = new TextView(this) { Gravity = GravityFlags.Center, TextSize = 15, Ellipsize = TextUtils.TruncateAt.End };
                made.SetSingleLine(true);
                made.SetMaxWidth((int)(180 * density));
                made.SetPadding((int)(12 * density), 0, (int)(12 * density), 0);
                made.Click += (_, _) => Apply(kb!.PickSuggestion(index));
                clipViews.Add(made);
            }
            var tv = clipViews[i];
            tv.Text = clips[i].ReplaceLineEndings(" ").Trim();
            tv.SetTextColor(AColor.ParseColor(i < pinned ? theme.Accent : theme.Text)); // pinned ones in the accent color
            tv.ContentDescription = i < pinned ? "Pinned: " + tv.Text : null;
            tv.SetCompoundDrawablesRelative(i < pinned ? Icon("keep", theme.Accent, 16) : null, null, null, null);
            tv.CompoundDrawablePadding = (int)(4 * density);
            tv.LayoutParameters ??= new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.MatchParent);
            row.AddView(tv);
        }
        clipScroll.ScrollTo(0, 0);
        clipScroll.LayoutParameters ??= new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent);
        bar!.AddView(clipScroll);
    }

    sealed class NavBarPadding : Java.Lang.Object, AView.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(AView v, WindowInsets insets)
        {
            int bottom = OperatingSystem.IsAndroidVersionAtLeast(30) ? insets.GetInsets(WindowInsets.Type.NavigationBars()).Bottom : insets.SystemWindowInsetBottom;
            v.SetPadding(0, 0, 0, bottom);
            return insets;
        }
    }

    /// <summary>One virtual accessibility node per key, so TalkBack can find, read and type every key.</summary>
    sealed class KeyAccess(KeyboardView view, KeebService ime) : ExploreByTouchHelper(view)
    {
        protected override int GetVirtualViewAt(float x, float y) => ime.KeyIndexAt(x, y) ?? InvalidId;

        protected override void GetVisibleVirtualViews(IList<Java.Lang.Integer>? ids)
        {
            for (int i = 0; i < ime.AccessKeys.Count; i++) ids?.Add(Java.Lang.Integer.ValueOf(i));
        }

        protected override void OnPopulateNodeForVirtualView(int id, AccessibilityNodeInfoCompat node)
        {
            if (id >= ime.AccessKeys.Count) { node.ContentDescription = ""; node.SetBoundsInParent(new Android.Graphics.Rect()); return; }
            var (key, r, _) = ime.AccessKeys[id];
            float d = ime.Density;
            node.ContentDescription = ime.Describe(key);
            node.SetBoundsInParent(new Android.Graphics.Rect((int)(r.X * d), (int)(r.Y * d), (int)((r.X + r.W) * d), (int)((r.Y + r.H) * d)));
            node.Clickable = true;
            node.AddAction(AccessibilityNodeInfoCompat.ActionClick);
            // Accents and flicks as custom actions (TalkBack's actions menu), so they don't need a held or dragged finger.
            var extras = ime.ExtraActions(key);
            for (int i = 0; i < extras.Count; i++)
                node.AddAction(new AccessibilityNodeInfoCompat.AccessibilityActionCompat(ExtraBase + i, extras[i].Label));
        }

        const int ExtraBase = 0x10000; // custom action ids, above the framework's

        protected override bool OnPerformActionForVirtualView(int id, int action, Bundle? arguments)
        {
            if (action == AccessibilityNodeInfoCompat.ActionClick) { ime.TypeKey(id); return true; }
            if (action >= ExtraBase && id < ime.AccessKeys.Count && ime.ExtraActions(ime.AccessKeys[id].Key) is var extras && action - ExtraBase < extras.Count)
            {
                ime.TypeGesture(ime.AccessKeys[id].Key, extras[action - ExtraBase].Gesture);
                return true;
            }
            return false;
        }
    }

    sealed class KeyboardView(Context context, KeebService ime) : PlatformGraphicsView(context)
    {
        internal KeyAccess? Access;

        /// <summary>
        /// With TalkBack's explore-by-touch, fingers arrive as hover events and the key under the finger is spoken.
        /// TalkBack itself types it, on lift or on double-tap as the user chose, through the click action.
        /// </summary>
        protected override bool DispatchHoverEvent(MotionEvent? e) =>
            (e is not null && Access is not null && Access.DispatchHoverEvent(e)) || base.DispatchHoverEvent(e);

        public override bool OnTouchEvent(MotionEvent? e) { if (e is not null) ime.OnTouch(e); return true; }
        protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
        {
            base.OnSizeChanged(w, h, oldw, oldh);
            ime.OnSizeChanged(w, h);
        }
    }
}

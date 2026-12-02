namespace Keeb.Core;

public enum GestureKind
{
    /// <summary>Finger down on a key (key preview, haptics, behaviors).</summary>
    Press,
    /// <summary>Held long enough that the long-press popup should open. Not final.</summary>
    Popup,
    Tap,
    /// <summary>Choice is the popup index.</summary>
    LongPress,
    Flick,
    /// <summary>Out and back (MessagEase). Dir is the direction of the outward stroke.</summary>
    ReturnFlick,
    /// <summary>A flick past LongFlickDistance, on a key with a LongFlick binding for Dir.</summary>
    LongFlick,
    /// <summary>A loop drawn on a key with a Circle binding.</summary>
    Circle,
    Swipe,
    /// <summary>Steps is the cursor delta since the last event. Not final.</summary>
    SpaceTrackpad,
    /// <summary>Steps is how many words to delete.</summary>
    BackspaceDrag,
    /// <summary>Finger up with nothing left to do (after a trackpad drag, key repeat or scroll; Velocity for a fling).</summary>
    Release,
    /// <summary>A drag up or down on a scrolling area (the emoji grid). Delta is the travel since the last event. Not final.</summary>
    Scroll,
}

public sealed record Gesture(GestureKind Kind, int Pointer, Key Key, long Ms)
{
    public FlickDir Dir { get; init; }
    public int Choice { get; init; }
    public int Steps { get; init; }
    public IReadOnlyList<Point> Path { get; init; } = [];
    /// <summary>Scroll: vertical travel since the last event (down is positive).</summary>
    public float Delta { get; init; }
    /// <summary>Release after a scroll: the finger's vertical speed as it lifted, in units per ms, for a fling.</summary>
    public float Velocity { get; init; }
    /// <summary>True for the one event that ends a pointer (everything except Press, Popup, SpaceTrackpad, repeat Taps).</summary>
    public bool Final { get; init; }
}

/// <summary>
/// Per-pointer touch classifier. Feed Down/Move/Up with a pointer id and a millisecond clock, and call Tick
/// from a timer (~16-50 ms) so long-press and key repeat fire while the finger is still.
/// Rule: a key with flick bindings (Flick feature on) treats a drag as a flick. Swipe starts only on a
/// Swipeable key, with the Swipe feature on, once the path leaves the start key.
/// </summary>
public sealed class Gestures(Geometry geometry, Settings settings)
{
    public Geometry Geometry { get; set; } = geometry;
    public Settings Settings { get; set; } = settings;

    // Tunables live in Settings; distances there are in key widths, turned into this Geometry's units here.
    /// <summary>Minimum travel for a flick, trackpad or backspace drag.</summary>
    public float FlickDistance => Geometry.Unit * Settings.FlickDistance;
    /// <summary>Travel that makes a flick a long flick.</summary>
    public float LongFlickDistance => Geometry.Unit * Settings.LongFlickDistance;
    /// <summary>How far the path must turn, in degrees, to count as a circle. Out-and-back turns about 180.</summary>
    public float CircleDegrees => Settings.CircleDegrees;
    public int LongPressMs => Settings.LongPressMs;
    public int RepeatMs => Settings.RepeatMs;
    /// <summary>Travel per cursor step on the space bar, and per word on the backspace drag.</summary>
    public float TrackpadStep => Geometry.Unit * Settings.TrackpadStep;
    /// <summary>Vertical travel on a scrolling area that makes a touch a scroll rather than a tap: a third of a row.</summary>
    public float ScrollSlop => Geometry.ScrollRowHeight / 3;

    internal enum Mode { Pending, Popup, Repeat, Trackpad, BackspaceDrag, Swipe, Scroll }

    public sealed class Pointer
    {
        public required KeyBox Box { get; init; }
        public required Point Start { get; init; }
        public required long DownMs { get; init; }
        public Point Current { get; internal set; }
        public List<Point> Path { get; } = [];
        public float MaxDist { get; internal set; }
        public Point MaxPoint { get; internal set; }
        public int Choice { get; internal set; }
        public bool PopupOpen => mode == Mode.Popup;
        public bool Swiping => mode == Mode.Swipe;
        /// <summary>Dragging a scrolling area: the key it started on isn't pressed.</summary>
        public bool Scrolling => mode == Mode.Scroll;
        /// <summary>On a flick key, what lifting the finger now would be (for the key preview); null = a tap.</summary>
        public (GestureKind Kind, FlickDir Dir)? Flick { get; internal set; }
        internal Mode mode;
        internal float anchorX;
        internal long nextRepeat;
        internal float lastY;
        internal readonly Queue<(long Ms, float Y)> recent = new();
    }

    readonly Dictionary<int, Pointer> pointers = [];
    /// <summary>The last finger lifted, and what it was read as, for the touch overlay (Settings.ShowTouches).</summary>
    public (Pointer Pointer, Gesture Gesture)? Last { get; private set; }
    /// <summary>Live pointers, for the renderer (popup choice, swipe trail, pressed keys).</summary>
    public IReadOnlyDictionary<int, Pointer> Pointers => pointers;

    bool IsFlickKey(Key k) => Settings.Flick && k.HasFlicks;
    bool HasPopup(Key k) => Settings.LongPress && Geometry.Layout.LongPressFor(k).Count > 0;

    public List<Gesture> Down(int id, float x, float y, long ms)
    {
        var p = new Point(x, y);
        if (Geometry.HitTest(p) is not { } box) return [];
        var ptr = new Pointer { Box = box, Start = p, DownMs = ms, Current = p };
        ptr.Path.Add(p);
        ptr.recent.Enqueue((ms, y));
        pointers[id] = ptr;
        return [new(GestureKind.Press, id, box.Key, ms)];
    }

    public List<Gesture> Move(int id, float x, float y, long ms)
    {
        if (!pointers.TryGetValue(id, out var ptr)) return [];
        var p = new Point(x, y);
        ptr.Current = p;
        ptr.Path.Add(p);
        var d = p - ptr.Start;
        if (d.Length > ptr.MaxDist) (ptr.MaxDist, ptr.MaxPoint) = (d.Length, p);
        var key = ptr.Box.Key;
        ptr.recent.Enqueue((ms, y));
        while (ptr.recent.Count > 2 && ms - ptr.recent.Peek().Ms > 80) ptr.recent.Dequeue();

        switch (ptr.mode)
        {
            case Mode.Scroll:
                float dy = y - ptr.lastY;
                ptr.lastY = y;
                return dy == 0 ? [] : [new(GestureKind.Scroll, id, key, ms) { Delta = dy }];
            case Mode.Pending when Geometry.Scrolls(ptr.Box) && MathF.Abs(d.Y) >= ScrollSlop && MathF.Abs(d.Y) > MathF.Abs(d.X):
                ptr.mode = Mode.Scroll;
                ptr.lastY = y;
                return [new(GestureKind.Scroll, id, key, ms) { Delta = d.Y }];
            case Mode.Popup:
                ptr.Choice = Geometry.PopupChoice(ptr.Box, Geometry.Layout.LongPressFor(key).Count, x, y);
                break;
            case Mode.Trackpad:
                int steps = Steps(x - ptr.anchorX);
                if (steps != 0)
                {
                    ptr.anchorX += steps * TrackpadStep;
                    return [new(GestureKind.SpaceTrackpad, id, key, ms) { Steps = steps }];
                }
                break;
            case Mode.Pending when IsFlickKey(key):
                ptr.Flick = ClassifyFlick(ptr, p); // final on Up
                break;
            case Mode.Pending when key.Tap is SpaceAction && Settings.SpaceTrackpad && MathF.Abs(d.X) >= FlickDistance:
                ptr.mode = Mode.Trackpad;
                ptr.anchorX = x;
                break;
            case Mode.Pending when key.Tap is BackspaceAction && d.X <= -FlickDistance:
                ptr.mode = Mode.BackspaceDrag;
                break;
            case Mode.Pending when key.Swipeable && Settings.Swipe && !ptr.Box.Rect.Contains(p):
                ptr.mode = Mode.Swipe;
                break;
        }
        return [];
    }

    public List<Gesture> Up(int id, float x, float y, long ms)
    {
        var result = Lift(id, x, y, ms);
        if (result is [.., var last] && pointers.Count == 0 && Settings.ShowTouches && last.Kind != GestureKind.Swipe)
            Last = (lifted!, last);
        return result;
    }

    Pointer? lifted;

    List<Gesture> Lift(int id, float x, float y, long ms)
    {
        if (!pointers.Remove(id, out var ptr)) return [];
        lifted = ptr;
        var p = new Point(x, y);
        var d = p - ptr.Start;
        var key = ptr.Box.Key;
        Gesture G(GestureKind kind) => new(kind, id, key, ms) { Final = true };

        if (ptr.mode == Mode.Swipe) { ptr.Path.Add(p); return [G(GestureKind.Swipe) with { Path = ptr.Path }]; }
        if (ptr.mode == Mode.Scroll)
        {
            var events = new List<Gesture>();
            if (y != ptr.lastY) events.Add(new(GestureKind.Scroll, id, key, ms) { Delta = y - ptr.lastY });
            var (t0, y0) = ptr.recent.Peek();
            float v = ms - t0 >= 10 && ms - ptr.recent.Last().Ms < 60 ? (y - y0) / (ms - t0) : 0; // a finger that stopped before lifting doesn't fling
            events.Add(G(GestureKind.Release) with { Velocity = v });
            return events;
        }
        if (ptr.mode is Mode.Trackpad or Mode.Repeat) return [G(GestureKind.Release)];
        if (ptr.mode == Mode.BackspaceDrag)
            return [G(GestureKind.BackspaceDrag) with { Steps = Math.Max(1, Steps(-d.X)) }];
        if (ptr.mode == Mode.Popup) return [G(GestureKind.LongPress) with { Choice = ptr.Choice }];
        if (IsFlickKey(key))
        {
            if (ptr.Path[^1] != p) ptr.Path.Add(p);
            if (ClassifyFlick(ptr, p) is { } f) return [G(f.Item1) with { Dir = f.Item2 }];
        }
        if (ms - ptr.DownMs >= LongPressMs && HasPopup(key)) return [G(GestureKind.LongPress)];
        return [G(GestureKind.Tap)];
    }

    /// <summary>What lifting the finger at p would be on a flick key: circle, out-and-back, long or plain flick; null for a tap.</summary>
    (GestureKind, FlickDir)? ClassifyFlick(Pointer ptr, Point p)
    {
        var key = ptr.Box.Key;
        var d = p - ptr.Start;
        var zones = key.FlickZones ?? Geometry.Layout.FlickZones;
        if (key.Circle is not null && ptr.MaxDist >= FlickDistance / 2 && MathF.Abs(Turning(ptr.Path, FlickDistance / 4)) >= CircleDegrees)
            return (GestureKind.Circle, default);
        if (ptr.MaxDist >= FlickDistance && d.Length < FlickDistance / 2 && Direction(ptr.MaxPoint - ptr.Start, zones) is { } back)
            return (GestureKind.ReturnFlick, back);
        if (d.Length >= FlickDistance && Direction(d, zones) is { } dir)
            return (d.Length >= LongFlickDistance && key.LongFlick.ContainsKey(dir) ? GestureKind.LongFlick : GestureKind.Flick, dir);
        return null;
    }

    /// <summary>Opens long-press popups and repeats backspace for fingers that are held still.</summary>
    public List<Gesture> Tick(long ms)
    {
        var events = new List<Gesture>();
        foreach (var (id, ptr) in pointers)
        {
            var key = ptr.Box.Key;
            if (ptr.mode == Mode.Repeat && ms >= ptr.nextRepeat)
            {
                ptr.nextRepeat = ms + RepeatMs;
                events.Add(new(GestureKind.Tap, id, key, ms));
            }
            if (ptr.mode != Mode.Pending || ms - ptr.DownMs < LongPressMs || ptr.MaxDist >= FlickDistance) continue;
            if (key.Tap is BackspaceAction)
            {
                ptr.mode = Mode.Repeat;
                ptr.nextRepeat = ms + RepeatMs;
                events.Add(new(GestureKind.Tap, id, key, ms));
            }
            else if (HasPopup(key))
            {
                ptr.mode = Mode.Popup;
                events.Add(new(GestureKind.Popup, id, key, ms));
            }
        }
        return events;
    }

    /// <summary>
    /// Total signed change of heading along the path, in degrees, sampling only steps at least `step` long so
    /// jitter doesn't add up. A circle turns about 360, out-and-back about 180, a straight flick about 0.
    /// </summary>
    public static float Turning(IReadOnlyList<Point> path, float step)
    {
        double total = 0;
        double? last = null;
        var from = path[0];
        foreach (var p in path)
        {
            var d = p - from;
            if (d.Length < step) continue;
            double h = Math.Atan2(d.Y, d.X);
            if (last is { } l) total += Math.IEEERemainder(h - l, 2 * Math.PI); // wrapped to [-π, π]
            (last, from) = (h, p);
        }
        return (float)(total * 180 / Math.PI);
    }

    int Steps(float distance) => (int)Math.Round(distance / TrackpadStep, 3); // rounding first: 60/30.000002 is 2 steps

    /// <summary>
    /// The direction whose zone holds the drag's angle, or null for a dead zone. No zones: the default 8 sectors.
    /// </summary>
    public static FlickDir? Direction(Point d, IReadOnlyDictionary<FlickDir, FlickZone>? zones)
    {
        if (zones is null || zones.Count == 0) return Direction(d);
        float deg = FlickZone.Norm((float)(Math.Atan2(-d.Y, d.X) * 180 / Math.PI));
        foreach (var dir in Enum.GetValues<FlickDir>())
            if (dir != FlickDir.Return && zones.TryGetValue(dir, out var z) && z.Contains(deg)) return dir;
        return null;
    }

    /// <summary>8 sectors of 45 degrees. Screen y grows downward, so N is dy &lt; 0.</summary>
    public static FlickDir Direction(Point d)
    {
        double deg = Math.Atan2(-d.Y, d.X) * 180 / Math.PI; // 0 = E, 90 = N
        int sector = (int)Math.Round(deg / 45, MidpointRounding.AwayFromZero);
        return (((sector % 8) + 8) % 8) switch
        {
            0 => FlickDir.E, 1 => FlickDir.NE, 2 => FlickDir.N, 3 => FlickDir.NW,
            4 => FlickDir.W, 5 => FlickDir.SW, 6 => FlickDir.S, _ => FlickDir.SE,
        };
    }
}

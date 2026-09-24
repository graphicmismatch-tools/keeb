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
    Swipe,
    /// <summary>Steps is the cursor delta since the last event. Not final.</summary>
    SpaceTrackpad,
    /// <summary>Steps is how many words to delete.</summary>
    BackspaceDrag,
    /// <summary>Finger up with nothing left to do (after a trackpad drag or key repeat).</summary>
    Release,
}

public sealed record Gesture(GestureKind Kind, int Pointer, Key Key, long Ms)
{
    public FlickDir Dir { get; init; }
    public int Choice { get; init; }
    public int Steps { get; init; }
    public IReadOnlyList<Point> Path { get; init; } = [];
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
    float? flickDistance, trackpadStep;

    /// <summary>Minimum travel for a flick, trackpad or backspace drag. Default: 0.35 units of the current Geometry.</summary>
    public float FlickDistance { get => flickDistance ?? Geometry.Unit * 0.35f; set => flickDistance = value; }
    public int LongPressMs { get; set; } = 400;
    public int RepeatMs { get; set; } = 50;
    /// <summary>Travel per cursor step on the space bar, and per word on the backspace drag. Default: 0.3 units.</summary>
    public float TrackpadStep { get => trackpadStep ?? Geometry.Unit * 0.3f; set => trackpadStep = value; }

    internal enum Mode { Pending, Popup, Repeat, Trackpad, BackspaceDrag, Swipe }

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
        internal Mode mode;
        internal float anchorX;
        internal long nextRepeat;
    }

    readonly Dictionary<int, Pointer> pointers = [];
    /// <summary>Live pointers, for the renderer (popup choice, swipe trail, pressed keys).</summary>
    public IReadOnlyDictionary<int, Pointer> Pointers => pointers;

    bool IsFlickKey(Key k) => Settings.Flick && k.Flick.Count > 0;
    bool HasPopup(Key k) => Settings.LongPress && Geometry.Layout.LongPressFor(k).Count > 0;

    public List<Gesture> Down(int id, float x, float y, long ms)
    {
        var p = new Point(x, y);
        if (Geometry.HitTest(p) is not { } box) return [];
        var ptr = new Pointer { Box = box, Start = p, DownMs = ms, Current = p };
        ptr.Path.Add(p);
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

        switch (ptr.mode)
        {
            case Mode.Popup:
                ptr.Choice = Math.Clamp((int)MathF.Floor((x - ptr.Box.Rect.X) / ptr.Box.Rect.W), 0, Geometry.Layout.LongPressFor(key).Count - 1);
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
                break; // classified on Up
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
        if (!pointers.Remove(id, out var ptr)) return [];
        var p = new Point(x, y);
        var d = p - ptr.Start;
        var key = ptr.Box.Key;
        Gesture G(GestureKind kind) => new(kind, id, key, ms) { Final = true };

        if (ptr.mode == Mode.Swipe) { ptr.Path.Add(p); return [G(GestureKind.Swipe) with { Path = ptr.Path }]; }
        if (ptr.mode is Mode.Trackpad or Mode.Repeat) return [G(GestureKind.Release)];
        if (ptr.mode == Mode.BackspaceDrag)
            return [G(GestureKind.BackspaceDrag) with { Steps = Math.Max(1, Steps(-d.X)) }];
        if (ptr.mode == Mode.Popup) return [G(GestureKind.LongPress) with { Choice = ptr.Choice }];
        if (IsFlickKey(key))
        {
            var zones = key.FlickZones ?? Geometry.Layout.FlickZones;
            if (ptr.MaxDist >= FlickDistance && d.Length < FlickDistance / 2 && Direction(ptr.MaxPoint - ptr.Start, zones) is { } back)
                return [G(GestureKind.ReturnFlick) with { Dir = back }];
            if (d.Length >= FlickDistance && Direction(d, zones) is { } dir) return [G(GestureKind.Flick) with { Dir = dir }];
        }
        if (ms - ptr.DownMs >= LongPressMs && HasPopup(key)) return [G(GestureKind.LongPress)];
        return [G(GestureKind.Tap)];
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

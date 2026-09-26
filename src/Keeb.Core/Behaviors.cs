using System.Text.Json.Serialization;

namespace Keeb.Core;

// ---- QMK-style behaviors: the data ----

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(ModTap), "modTap")]
[JsonDerivedType(typeof(TapDance), "tapDance")]
public abstract record KeyBehavior;

/// <summary>Mod-tap / layer-tap: tap for the key's Tap, hold past TermMs (or press another key) for Hold,
/// which is a ModifierAction or a LayerAction and stays active while held.</summary>
public sealed record ModTap(KeyAction Hold, int TermMs = 200) : KeyBehavior;

/// <summary>Actions[n-1] fires for n taps within WindowMs of each other.</summary>
public sealed record TapDance(List<KeyAction> Actions, int WindowMs = 250) : KeyBehavior;

/// <summary>All Keys (by Key.Name) pressed within WindowMs of each other fire Action instead.</summary>
public sealed record Combo(List<string> Keys, KeyAction Action, int WindowMs = 60);

/// <summary>
/// Chorded typing: the keys (by Key.Name) held together, in any order and rolled or not, fire Action when the last
/// of them is lifted. A key in any chord only types through chords; alone it types its own one-key chord, else its tap.
/// Unlike combos these are always on, since a chord layout can't type without them.
/// </summary>
public sealed record Chord(List<string> Keys, KeyAction Action);

/// <summary>After a LeaderAction, typing Sequence fires Action.</summary>
public sealed record LeaderSequence(string Sequence, KeyAction Action);

// ---- The engine ----

public enum StepKind { Do, HoldOn, HoldOff }

/// <summary>What the engine asks KeyboardState to do. HoldOn/HoldOff bracket a held modifier or MO layer.</summary>
public readonly record struct Step(StepKind Kind, KeyAction Action);

/// <summary>
/// Turns per-pointer press/release (from Gestures) into actions, handling mod-tap, tap-dance, combos, leader and MO.
/// With Enabled off, only plain MO holds survive and every release just does what the gesture resolved to.
/// </summary>
public sealed class Behaviors(Layout layout)
{
    public bool Enabled { get; set; } = true;
    public int LeaderTimeoutMs { get; set; } = 1000;

    sealed class Held
    {
        public required Key Key;
        public required long DownMs;
        public bool Consumed;      // swallowed by a combo
        public bool Chord;         // part of the chord being pressed
        public ModTap? ModTap;     // pending mod-tap
        public bool Holding;       // mod-tap past its term
        public KeyAction? MoHold;  // plain MO layer key
    }

    readonly Dictionary<int, Held> held = [];
    (Key Key, TapDance Dance, int Count, long LastMs)? dance;
    string? leader;
    long leaderMs;
    readonly HashSet<string> chordKeys = [.. layout.Chords.SelectMany(c => c.Keys)];
    readonly HashSet<string> chord = [];

    public bool LeaderActive => leader is not null;

    public List<Step> Press(int pointer, Key key, long ms)
    {
        var steps = new List<Step>();
        // Another key interrupts a pending tap dance (unless it's the same key) and a pending mod-tap (hold on other key press).
        if (dance is { } d && d.Key != key) { steps.Add(new(StepKind.Do, d.Dance.Actions[d.Count - 1])); dance = null; }
        foreach (var h in held.Values)
            if (h.ModTap is { } mt && !h.Holding) { h.Holding = true; steps.Add(new(StepKind.HoldOn, mt.Hold)); }

        var entry = new Held { Key = key, DownMs = ms };
        held[pointer] = entry;
        if (chordKeys.Contains(key.Name)) { entry.Chord = true; chord.Add(key.Name); return steps; }

        if (Enabled && layout.Combos.Count > 0)
        {
            var live = held.Where(kv => !kv.Value.Consumed).ToList();
            foreach (var combo in layout.Combos)
            {
                var members = live.Where(kv => combo.Keys.Contains(kv.Value.Key.Name)).ToList();
                if (members.Count != combo.Keys.Count || members.Select(m => m.Value.Key.Name).Distinct().Count() != combo.Keys.Count) continue;
                if (members.Max(m => m.Value.DownMs) - members.Min(m => m.Value.DownMs) > combo.WindowMs) continue;
                foreach (var m in members)
                {
                    if (m.Value.Holding && m.Value.ModTap is { } mt) steps.Add(new(StepKind.HoldOff, mt.Hold));
                    m.Value.Consumed = true;
                    m.Value.ModTap = null;
                }
                steps.RemoveAll(s => s.Kind == StepKind.HoldOn);
                steps.Add(new(StepKind.Do, combo.Action));
                return steps;
            }
        }

        if (Enabled && key.Behavior is ModTap modTap) entry.ModTap = modTap;
        else if (key.Tap is LayerAction { Mode: LayerMode.MO } mo) { entry.MoHold = mo; steps.Add(new(StepKind.HoldOn, mo)); }
        return steps;
    }

    /// <summary>The pointer is done. <paramref name="resolved"/> is what the gesture maps to (tap, flick, long-press...).</summary>
    public List<Step> Release(int pointer, Key key, KeyAction resolved, long ms)
    {
        if (!held.Remove(pointer, out var h)) return resolved is NoneAction ? [] : [new(StepKind.Do, resolved)];
        if (h.Chord)
        {
            if (held.Values.Any(o => o.Chord)) return []; // the chord ends when its last key is lifted
            var hit = layout.Chords.Find(c => chord.SetEquals(c.Keys))?.Action ?? (chord.Count == 1 ? resolved : new NoneAction());
            chord.Clear();
            return hit is NoneAction ? [] : [new(StepKind.Do, hit)];
        }
        if (h.Consumed) return [];
        if (h.MoHold is { } mo) return [new(StepKind.HoldOff, mo)];
        if (h.ModTap is { } mt)
        {
            if (h.Holding) return [new(StepKind.HoldOff, mt.Hold)];
            if (ms - h.DownMs >= mt.TermMs) return [new(StepKind.HoldOn, mt.Hold), new(StepKind.HoldOff, mt.Hold)];
            return [new(StepKind.Do, resolved)];
        }
        if (Enabled && key.Behavior is TapDance td && td.Actions.Count > 0 && resolved == key.Tap)
        {
            int count = dance is { } d && d.Key == key && ms - d.LastMs <= td.WindowMs ? d.Count + 1 : 1;
            if (count >= td.Actions.Count) { dance = null; return [new(StepKind.Do, td.Actions[^1])]; }
            dance = (key, td, count, ms);
            return [];
        }
        return resolved is NoneAction ? [] : [new(StepKind.Do, resolved)];
    }

    /// <summary>Time-based transitions: mod-tap reaching its term, tap-dance window closing, leader timeout.</summary>
    public List<Step> Tick(long ms)
    {
        var steps = new List<Step>();
        foreach (var h in held.Values)
            if (h.ModTap is { } mt && !h.Holding && ms - h.DownMs >= mt.TermMs) { h.Holding = true; steps.Add(new(StepKind.HoldOn, mt.Hold)); }
        if (dance is { } d && ms - d.LastMs > d.Dance.WindowMs) { steps.Add(new(StepKind.Do, d.Dance.Actions[d.Count - 1])); dance = null; }
        if (leader is not null && ms - leaderMs > LeaderTimeoutMs) leader = null;
        return steps;
    }

    public void StartLeader(long ms) => (leader, leaderMs) = ("", ms);

    /// <summary>While a leader sequence is active, text goes here. Returns (swallowed, action to fire).</summary>
    public (bool Consumed, KeyAction? Fire) FeedLeader(string text, long ms)
    {
        if (leader is null) return (false, null);
        leader += text;
        leaderMs = ms;
        if (layout.Leaders.Find(l => l.Sequence == leader) is { } hit) { leader = null; return (true, hit.Action); }
        if (!layout.Leaders.Any(l => l.Sequence.StartsWith(leader, StringComparison.Ordinal))) leader = null;
        return (true, null);
    }
}

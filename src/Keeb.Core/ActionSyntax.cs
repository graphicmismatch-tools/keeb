namespace Keeb.Core;

/// <summary>
/// A one-line, QMK-keycode-like text form of actions for editors: "a", "@shift", "@mo:symbols", "@key:Left",
/// "@mod:Ctrl", "@toggle:Swipe", "@macro:h|i|@enter". Anything not starting with '@' is text; "@@" is a literal '@'.
/// Behaviors: "@modtap:&lt;hold&gt;[:ms]", "@dance:a|b|c".
/// </summary>
public static class ActionSyntax
{
    /// <summary>Tokens for editor pickers.</summary>
    public static readonly string[] Examples =
    [
        "@shift", "@caps", "@bksp", "@enter", "@space", "@next", "@mo:symbols", "@tg:symbols", "@to:base", "@osl:symbols",
        "@key:Left", "@key:Tab", "@key:Esc", "@mod:Ctrl", "@mod:Alt", "@toggle:Swipe", "@macro:a|b", "@hex", "@leader",
        "@convert", "@kana", "@none",
        "@cut", "@copy", "@paste", "@selectall", "@undo", "@redo", "@wordleft", "@wordright", "@deleteword", "@capsword",
        "@togglecase", "@repeat", "@macrorecord", "@macroplay", "@mediaplaypause", "@volumeup", "@hidekeyboard", "@onehanded",
    ];

    public static KeyAction Parse(string s)
    {
        if (s.StartsWith("@@")) return new TextAction(s[1..]);
        if (!s.StartsWith('@')) return s.Length == 0 ? new NoneAction() : new TextAction(s);
        var (head, arg) = s.IndexOf(':') is var i and > 0 ? (s[1..i], s[(i + 1)..]) : (s[1..], "");
        return head.ToLowerInvariant() switch
        {
            "shift" => new ShiftAction(), "caps" => new CapsLockAction(), "bksp" => new BackspaceAction(),
            "enter" => new EnterAction(), "space" => new SpaceAction(), "next" => new NextLayoutAction(),
            "hex" => new UnicodeHexAction(), "leader" => new LeaderAction(), "convert" => new ConvertAction(),
            "kana" => new KanaCycleAction(), "none" => new NoneAction(),
            "mo" => new LayerAction(LayerMode.MO, Need(arg)), "tg" => new LayerAction(LayerMode.TG, Need(arg)),
            "to" => new LayerAction(LayerMode.TO, Need(arg)), "osl" => new LayerAction(LayerMode.OSL, Need(arg)),
            "key" => new KeyCodeAction(Enum.Parse<KeyCode>(arg, true)),
            "mod" => new ModifierAction(Enum.Parse<Mods>(arg, true)),
            "toggle" => new ToggleFeatureAction(Enum.Parse<Feature>(arg, true)),
            // ponytail: '|' separates macro steps, so a macro can't type a literal '|'; use JSON for that.
            "macro" => new MacroAction([.. arg.Split('|').Select(Parse)]),
            // Utilities by name: "@copy", "@selectall", "@capsword", "@mediaplaypause"…
            _ when arg.Length == 0 && Enum.TryParse<Util>(head, true, out var u) && !int.TryParse(head, out _) => new UtilAction(u),
            _ => throw new FormatException($"unknown action '@{head}'"),
        };
        static string Need(string a) => a.Length > 0 ? a : throw new FormatException("missing layer name");
    }

    public static string Format(KeyAction a) => a switch
    {
        TextAction t => t.Text.StartsWith('@') ? "@" + t.Text : t.Text,
        ShiftAction => "@shift", CapsLockAction => "@caps", BackspaceAction => "@bksp", EnterAction => "@enter",
        SpaceAction => "@space", NextLayoutAction => "@next", UnicodeHexAction => "@hex", LeaderAction => "@leader",
        ConvertAction => "@convert", KanaCycleAction => "@kana", NoneAction => "@none",
        LayerAction l => $"@{l.Mode.ToString().ToLowerInvariant()}:{l.Target}",
        KeyCodeAction k => $"@key:{k.Code}",
        ModifierAction m => $"@mod:{m.Modifier}",
        ToggleFeatureAction f => $"@toggle:{f.Feature}",
        MacroAction m => "@macro:" + string.Join('|', m.Actions.Select(Format)),
        UtilAction u => "@" + u.Util.ToString().ToLowerInvariant(),
        _ => "@none",
    };

    public static KeyBehavior? ParseBehavior(string s)
    {
        s = s.Trim();
        if (s.Length == 0) return null;
        if (s.StartsWith("@dance:")) return new TapDance([.. s[7..].Split('|').Select(Parse)]);
        // QMK LT(layer, kc): "@lt:nav" or "@lt:nav:250" is a mod-tap whose hold is that layer, held.
        if (s.StartsWith("@lt:"))
        {
            var parts = s[4..].Split(':');
            return parts is [var layer] && layer.Length > 0 ? new ModTap(new LayerAction(LayerMode.MO, layer))
                : parts is [var l, var t] && l.Length > 0 && int.TryParse(t, out var term) ? new ModTap(new LayerAction(LayerMode.MO, l), term)
                : throw new FormatException("layer-tap must be @lt:<layer>[:ms]");
        }
        if (s.StartsWith("@modtap:"))
        {
            var rest = s[8..];
            // "@modtap:@mo:nav:250" → hold @mo:nav, 250 ms; the term is only taken when the last part is a number.
            int colon = rest.LastIndexOf(':');
            if (colon > 0 && int.TryParse(rest[(colon + 1)..], out var ms)) return new ModTap(Parse(rest[..colon]), ms);
            return new ModTap(Parse(rest));
        }
        throw new FormatException("behavior must be @modtap:<action>[:ms], @lt:<layer>[:ms] or @dance:a|b|c");
    }

    public static string FormatBehavior(KeyBehavior? b) => b switch
    {
        ModTap m => $"@modtap:{Format(m.Hold)}:{m.TermMs}",
        TapDance t => "@dance:" + string.Join('|', t.Actions.Select(Format)),
        _ => "",
    };

    /// <summary>Chords one per line, "d1 d2 = b": the keys' names (Key.Name), then the action. Blank lines are skipped.</summary>
    public static List<Chord> ParseChords(string s) => [.. s.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(line =>
    {
        // ponytail: the first '=' splits, so a key named "=" can't be in a chord here; use JSON for that.
        var parts = line.Split('=', 2);
        var keys = parts[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 || keys.Length == 0) throw new FormatException($"chord '{line}' must look like 'd1 d2 = b'");
        return new Chord([.. keys], Parse(parts[1].Trim()));
    })];

    public static string FormatChords(IEnumerable<Chord> chords) =>
        string.Join('\n', chords.Select(c => $"{string.Join(' ', c.Keys)} = {Format(c.Action)}"));

    /// <summary>Flick zones as "N=45-135 E=315-45 S=225-315"; blank = null (use the layout's, or the default sectors).</summary>
    public static Dictionary<FlickDir, FlickZone>? ParseZones(string s)
    {
        var parts = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;
        var zones = new Dictionary<FlickDir, FlickZone>();
        foreach (var p in parts)
        {
            var kv = p.Split('=', 2);
            // "315-45" or "-45-45": the separator is the first '-' after the first character.
            int dash = kv.Length == 2 && kv[1].Length > 1 ? kv[1].IndexOf('-', 1) : -1;
            string[] range = dash > 0 ? [kv[1][..dash], kv[1][(dash + 1)..]] : [];
            if (range.Length != 2 || !Enum.TryParse<FlickDir>(kv[0], true, out var dir) || dir == FlickDir.Return
                || !float.TryParse(range[0], System.Globalization.CultureInfo.InvariantCulture, out var from)
                || !float.TryParse(range[1], System.Globalization.CultureInfo.InvariantCulture, out var to))
                throw new FormatException($"flick zone '{p}' must look like N=45-135 (degrees, 0 = east, counter-clockwise)");
            zones[dir] = new FlickZone(FlickZone.Norm(from), FlickZone.Norm(to));
        }
        return zones;
    }

    public static string FormatZones(IReadOnlyDictionary<FlickDir, FlickZone>? zones) =>
        zones is null ? "" : string.Join(' ', zones.OrderBy(z => z.Key).Select(z =>
            FormattableString.Invariant($"{z.Key}={z.Value.From:0.#}-{z.Value.To:0.#}")));

    /// <summary>"N=A NE=@shift": one action per direction, space separated. Blank is none.</summary>
    public static Dictionary<FlickDir, KeyAction> ParseDirs(string s)
    {
        var dirs = new Dictionary<FlickDir, KeyAction>();
        foreach (var p in s.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = p.Split('=', 2);
            if (kv.Length != 2 || kv[1].Length == 0 || !Enum.TryParse<FlickDir>(kv[0], true, out var dir) || dir == FlickDir.Return)
                throw new FormatException($"'{p}' must look like N=A (a direction, =, an action)");
            dirs[dir] = Parse(kv[1]);
        }
        return dirs;
    }

    public static string FormatDirs(IReadOnlyDictionary<FlickDir, KeyAction> dirs) =>
        string.Join(' ', dirs.OrderBy(d => d.Key).Select(d => $"{d.Key}={Format(d.Value)}"));
}

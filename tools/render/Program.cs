using Keeb.Core;
using Keeb.Render;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Skia;

// Draws keyboard pages with keeb's own renderer (KeyboardDrawable, the one the phone uses) into PNGs, through Skia, so
// layouts can be checked, or screenshots made, without a phone:
//   dotnet run --project tools/render -- out/ qwerty:base qwerty:symbols:light "qwerty:emoji:dark:Noto Color Emoji"
// Each item is layout:layer[:theme[:font]], and layer@rows draws a scrolling page scrolled that far ("emoji@12.5"); the emoji pages are generated as on the phone. Skia doesn't fall back
// between fonts the way Android does, so emoji pages need an emoji font named, and scripts the default font lacks
// show as boxes.
var outDir = args[0];
float w = 411, h = 280; // a phone's keys area in dp (about 1080 px wide at 2.6x)
foreach (var spec in args.Skip(1))
{
    var parts = spec.Split(':');
    var layout = Emoji.Expand(Json.BuiltinLayout(parts[0]));
    var theme = Themes.Presets.GetValueOrDefault(parts.Length > 2 ? parts[2] : "dark") ?? Themes.Dark;
    var (layer, scroll) = parts[1].Split('@') is [var l, var at] ? (l, float.Parse(at, System.Globalization.CultureInfo.InvariantCulture)) : (parts[1], 0f);
    var geo = new Geometry(layout, layer, w, h, scroll: scroll);
    var kb = new KeyboardState([layout], new Settings(), _ => null, _ => null);
    var d = new KeyboardDrawable { Geometry = geo, Theme = theme, KeyLabel = kb.LabelFor, ActionLabel = kb.LabelFor };
    d.Icon = a => Icons.For(a);
    if (Environment.GetEnvironmentVariable("KEEB_INCOGNITO") == "1") d.SpaceIcon = () => "domino_mask"; // the incognito space bar
    using var ctx = new SkiaBitmapExportContext((int)(w * 2), (int)(h * 2), 2);
    var canvas = ctx.Canvas;
    canvas.Scale(2, 2);
    if (parts.Length > 3) canvas.Font = new Microsoft.Maui.Graphics.Font(parts[3]); // Skia has no per-glyph fallback: emoji pages need the emoji font
    d.Draw(canvas, new RectF(0, 0, w, h));
    var file = Path.Combine(outDir, $"{parts[0]}_{parts[1].Replace('@', '-')}_{(parts.Length > 2 ? parts[2] : "dark")}{(parts.Length > 3 ? "_font" : "")}.png");
    ctx.WriteToFile(file);
    Console.WriteLine(file);
}

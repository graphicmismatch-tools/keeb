using Android.Graphics;
using Android.Graphics.Drawables;
using Keeb.Render;
using APath = Android.Graphics.Path;
using Paint = Android.Graphics.Paint;
using Color = Android.Graphics.Color;
using Canvas = Android.Graphics.Canvas;

namespace Keeb.App;

/// <summary>
/// One of keeb's Material Symbols icons (Keeb.Render.Icons) as an Android drawable, for text views: the search mark in
/// the suggestion row and the GIF panel, the pin on pinned clips. Sized in pixels, tinted with one color.
/// </summary>
public sealed class IconDrawable : Drawable
{
    readonly APath path = new();
    readonly Paint paint = new(PaintFlags.AntiAlias);
    readonly int size;

    public IconDrawable(string name, int color, int sizePx)
    {
        size = sizePx;
        paint.Color = new Color(color);
        if (Icons.Path(name) is not { } p) return;
        int pt = 0;
        foreach (var op in p.SegmentTypes)
            switch (op)
            {
                case Microsoft.Maui.Graphics.PathOperation.Move: path.MoveTo(p[pt].X, p[pt].Y); pt++; break;
                case Microsoft.Maui.Graphics.PathOperation.Line: path.LineTo(p[pt].X, p[pt].Y); pt++; break;
                case Microsoft.Maui.Graphics.PathOperation.Quad: path.QuadTo(p[pt].X, p[pt].Y, p[pt + 1].X, p[pt + 1].Y); pt += 2; break;
                case Microsoft.Maui.Graphics.PathOperation.Cubic: path.CubicTo(p[pt].X, p[pt].Y, p[pt + 1].X, p[pt + 1].Y, p[pt + 2].X, p[pt + 2].Y); pt += 3; break;
                case Microsoft.Maui.Graphics.PathOperation.Close: path.Close(); break;
            }
        SetBounds(0, 0, size, size);
    }

    public override int IntrinsicWidth => size;
    public override int IntrinsicHeight => size;

    public override void Draw(Canvas canvas)
    {
        var b = Bounds;
        canvas.Save();
        canvas.Translate(b.Left, b.Top + b.Height()); // the icon's box is y ∈ [-960, 0]
        canvas.Scale(b.Width() / 960f, b.Height() / 960f);
        canvas.DrawPath(path, paint);
        canvas.Restore();
    }

    public override void SetAlpha(int alpha) => paint.Alpha = alpha;
    public override void SetColorFilter(ColorFilter? colorFilter) => paint.SetColorFilter(colorFilter);
#pragma warning disable CS0672, CA1422 // required by Drawable on every API level
    public override int Opacity => (int)Format.Translucent;
#pragma warning restore CS0672, CA1422
}

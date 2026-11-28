using QRCoder;

namespace Keeb.App;

/// <summary>QR codes for sharing layouts (Core.LayoutCode): drawing them, and reading them from pictures the user picks.</summary>
public static class Qr
{
    /// <summary>A black-on-white PNG of the code, with its quiet zone, so it reads whatever the theme.</summary>
    public static ImageSource Image(string text)
    {
        using var data = QRCodeGenerator.GenerateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(8);
        return ImageSource.FromStream(() => new MemoryStream(png));
    }

    /// <summary>
    /// The text of every QR code in the pictures: several codes per picture are fine (a screenshot of all of a layout's
    /// codes at once). Only the picked files are read; keeb doesn't use the camera.
    /// </summary>
    public static async Task<List<string>> Read(IEnumerable<FileResult> pictures)
    {
        var texts = new List<string>();
        foreach (var pic in pictures)
        {
            await using var s = await pic.OpenReadAsync();
            var (gray, w, h) = Gray(s);
            if (gray is null) continue;
            var bitmap = new ZXing.BinaryBitmap(new ZXing.Common.HybridBinarizer(new ZXing.RGBLuminanceSource(gray, w, h, ZXing.RGBLuminanceSource.BitmapFormat.Gray8)));
            var hints = new Dictionary<ZXing.DecodeHintType, object> { [ZXing.DecodeHintType.TRY_HARDER] = true };
            var found = new ZXing.Multi.QrCode.QRCodeMultiReader().decodeMultiple(bitmap, hints);
            if (found is not null) texts.AddRange(found.Select(r => r.Text));
        }
        return texts;
    }

    /// <summary>The picture as 8-bit gray, scaled down to at most 3000 px on its long side.</summary>
    static (byte[]? Gray, int W, int H) Gray(Stream s)
    {
#if ANDROID
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        var bytes = ms.ToArray();
        var bounds = new Android.Graphics.BitmapFactory.Options { InJustDecodeBounds = true };
        Android.Graphics.BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, bounds);
        int sample = 1;
        while (Math.Max(bounds.OutWidth, bounds.OutHeight) / sample > 3000) sample *= 2;
        using var bmp = Android.Graphics.BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, new Android.Graphics.BitmapFactory.Options { InSampleSize = sample });
        if (bmp is null) return (null, 0, 0);
        int w = bmp.Width, h = bmp.Height;
        var px = new int[w * h];
        bmp.GetPixels(px, 0, w, 0, 0, w, h);
        var gray = new byte[w * h];
        for (int i = 0; i < px.Length; i++)
        {
            int c = px[i];
            gray[i] = (byte)((((c >> 16) & 0xFF) * 77 + ((c >> 8) & 0xFF) * 150 + (c & 0xFF) * 29) >> 8);
        }
        return (gray, w, h);
#else
        return (null, 0, 0); // ponytail: Android only for now; iOS would decode with UIImage the same way
#endif
    }
}

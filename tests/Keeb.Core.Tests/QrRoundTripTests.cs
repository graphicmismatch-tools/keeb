using Keeb.Core;
using QRCoder;

/// <summary>What the phone does, without the phone: all of a layout's codes in one picture, read back with ZXing.</summary>
public class QrRoundTripTests
{
    [Theory]
    [InlineData("qwerty", 8)]
    [InlineData("thumbkey-en", 4)] // 4 px per module, about what a half-width code on a phone screenshot gets
    public void AScreenshotOfAllCodesImportsTheLayout(string name, int px)
    {
        var layout = Json.BuiltinLayout(name);
        var parts = LayoutCode.Encode(layout);
        var matrices = parts.Select(p => QRCodeGenerator.GenerateQrCode(p, QRCodeGenerator.ECCLevel.M).ModuleMatrix).ToList();
        int size = matrices.Max(m => m.Count) * px, gap = 4 * px;
        int w = matrices.Count * (size + gap) + gap, h = size + 2 * gap;
        var gray = Enumerable.Repeat((byte)255, w * h).ToArray();
        for (int i = 0; i < matrices.Count; i++)
        {
            var m = matrices[i];
            int x0 = gap + i * (size + gap);
            for (int y = 0; y < m.Count; y++)
                for (int x = 0; x < m.Count; x++)
                    if (m[y][x])
                        for (int dy = 0; dy < px; dy++)
                            for (int dx = 0; dx < px; dx++) gray[(gap + y * px + dy) * w + x0 + x * px + dx] = 0;
        }
        var bitmap = new ZXing.BinaryBitmap(new ZXing.Common.HybridBinarizer(new ZXing.RGBLuminanceSource(gray, w, h, ZXing.RGBLuminanceSource.BitmapFormat.Gray8)));
        var found = new ZXing.Multi.QrCode.QRCodeMultiReader().decodeMultiple(bitmap, new Dictionary<ZXing.DecodeHintType, object> { [ZXing.DecodeHintType.TRY_HARDER] = true });
        Assert.NotNull(found);
        Assert.Equal(parts.Count, found.Length);
        Assert.Equal(Json.Save(layout), Json.Save(LayoutCode.Decode(found.Select(r => r.Text))));
    }
}

using SkiaSharp;

namespace GosTek.Services;

internal static class ScanImage
{
    internal static (int Width, int Height) Dimensions(byte[] source)
    {
        using var stream = new MemoryStream(source, writable: false);
        using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException("Не удалось прочитать снимок.");
        return (codec.Info.Width, codec.Info.Height);
    }

    internal static byte[] Crop(byte[] source, Point[] selection)
    {
        if (selection.Length is not (2 or 4) ||
            selection.Any(p => !(p.X >= 0 && p.X <= 1 && p.Y >= 0 && p.Y <= 1)))
            throw new InvalidDataException("Выберите углы внутри снимка.");
        var (width, height) = Dimensions(source);
        if ((long)width * height > 32_000_000) throw new InvalidDataException("Снимок слишком большой.");
        var p = selection.Select(v => new Point(v.X * width, v.Y * height)).ToArray();
        if (p.Length == 2)
        {
            var left = Math.Round(Math.Min(p[0].X, p[1].X));
            var top = Math.Round(Math.Min(p[0].Y, p[1].Y));
            var right = Math.Round(Math.Max(p[0].X, p[1].X));
            var bottom = Math.Round(Math.Max(p[0].Y, p[1].Y));
            p = [new(left, top), new(right, top), new(right, bottom), new(left, bottom)];
        }
        for (int i = 0; i < 4; i++)
        {
            var a = p[i];
            var b = p[(i + 1) % 4];
            var c = p[(i + 2) % 4];
            if ((b.X-a.X)*(c.Y-b.Y) - (b.Y-a.Y)*(c.X-b.X) < 16 || a.Distance(b) < 4)
                throw new InvalidDataException("Выберите область крупнее. Углы листа отмечайте по часовой стрелке.");
        }
        int w = (int)Math.Round(Math.Max(p[0].Distance(p[1]), p[3].Distance(p[2])));
        int h = (int)Math.Round(Math.Max(p[0].Distance(p[3]), p[1].Distance(p[2])));
        if ((long)w * h > 32_000_000) throw new InvalidDataException("Выберите меньшую область.");

        // Map the rectangular output back to the four corners, then invert for Skia.
        var dx1 = p[1].X - p[2].X;
        var dx2 = p[3].X - p[2].X;
        var dy1 = p[1].Y - p[2].Y;
        var dy2 = p[3].Y - p[2].Y;
        var sx = p[0].X - p[1].X + p[2].X - p[3].X;
        var sy = p[0].Y - p[1].Y + p[2].Y - p[3].Y;
        var det = dx1 * dy2 - dx2 * dy1;
        var g = (sx * dy2 - dx2 * sy) / det;
        var k = (dx1 * sy - sx * dy1) / det;
        var map = new SKMatrix(
            (float)(((1+g)*p[1].X-p[0].X)/w), (float)(((1+k)*p[3].X-p[0].X)/h), (float)p[0].X,
            (float)(((1+g)*p[1].Y-p[0].Y)/w), (float)(((1+k)*p[3].Y-p[0].Y)/h), (float)p[0].Y,
            (float)(g/w), (float)(k/h), 1);
        if (!map.TryInvert(out var inverse)) throw new InvalidDataException("Уточните расположение углов.");
        using var bitmap = SKBitmap.Decode(source) ?? throw new InvalidDataException("Повреждённое изображение.");
        using var output = new SKBitmap(w, h);
        using var canvas = new SKCanvas(output);
        canvas.Clear(SKColors.White);
        canvas.SetMatrix(inverse);
        canvas.DrawBitmap(bitmap, 0, 0, new SKSamplingOptions(SKFilterMode.Linear), null);
        using var png = output.Encode(SKEncodedImageFormat.Png, 100);
        return png?.ToArray() ?? throw new InvalidDataException("Не удалось сохранить выделенную область.");
    }

    // Always render from the original, never from a previously enhanced preview.
    internal static byte[] Render(byte[] source, int turns, bool contrast)
    {
        using var data = SKData.CreateCopy(source);
        using var codec = SKCodec.Create(data) ?? throw new InvalidDataException("Не удалось прочитать изображение.");
        var info = codec.Info;
        if ((long)info.Width * info.Height > 32_000_000)
            throw new InvalidDataException("Снимок больше 32 мегапикселей. Выберите копию меньшего размера.");
        turns = ((turns % 4) + 4) % 4;
        if (turns == 0 && !contrast) return source;
        using var image = SKBitmap.Decode(codec) ?? throw new InvalidDataException("Повреждённое изображение.");
        bool swap = turns % 2 != 0;
        using var result = new SKBitmap(swap ? image.Height : image.Width, swap ? image.Width : image.Height);
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.White);
        canvas.Translate(result.Width / 2f, result.Height / 2f);
        canvas.RotateDegrees(90 * turns);
        using var paint = new SKPaint();
        using var filter = contrast ? SKColorFilter.CreateColorMatrix(new float[] {
            1.4f, 0, 0, 0, -.2f, 0, 1.4f, 0, 0, -.2f, 0, 0, 1.4f, 0, -.2f, 0, 0, 0, 1, 0
        }) : null;
        paint.ColorFilter = filter;
        canvas.DrawBitmap(image, -image.Width / 2f, -image.Height / 2f, SKSamplingOptions.Default, paint);
        using var encoded = result.Encode(SKEncodedImageFormat.Png, 100);
        return encoded?.ToArray() ?? throw new InvalidDataException("Не удалось подготовить снимок.");
    }
}

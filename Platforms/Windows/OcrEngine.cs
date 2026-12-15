/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Платформенная реализация оптического распознавания (OCR) на Windows через WinRT Windows.Media.Ocr
 * СОДЕРЖИМОЕ: OcrEngine
 * ЗАВИСИМОСТИ: Windows.Media.Ocr, Windows.Graphics.Imaging, SkiaSharp, GosTek.Services.OcrService
 * ==============================================================================
 */
using SkiaSharp;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace GosTek.Services;

public static partial class OcrService
{
    public static partial Task<string> RecognizeTextAsync(Stream photoStream, CancellationToken cancellationToken)
        => RecognizeAsync(photoStream, cancellationToken, passport: true);

    public static Task<string> RecognizeDocumentAsync(Stream photoStream, CancellationToken cancellationToken = default)
        => RecognizeAsync(photoStream, cancellationToken, passport: false);

    private static async Task<string> RecognizeAsync(Stream photoStream, CancellationToken cancellationToken, bool passport)
    {
        // Для паспортов используем двухзонное распознавание:
        // Верхняя часть (визуальная зона) — русский язык (ru-RU).
        // Нижняя часть (MRZ) — английский язык (en-US).
        var ruEngine = OcrEngine.TryCreateFromLanguage(new Language("ru-RU"))
                     ?? OcrEngine.TryCreateFromLanguage(new Language("ru"))
                     ?? OcrEngine.TryCreateFromUserProfileLanguages();

        var enEngine = OcrEngine.TryCreateFromLanguage(new Language("en-US"))
                     ?? OcrEngine.TryCreateFromLanguage(new Language("en"))
                     ?? OcrEngine.TryCreateFromUserProfileLanguages();

        if (ruEngine is null && enEngine is null)
        {
            throw new InvalidOperationException(
                "В Windows не установлен языковой пакет для распознавания текста. " +
                "Параметры → Время и язык → Язык → Русский/Английский → Параметры → «Распознавание текста».");
        }

        using var memory = new MemoryStream();
        cancellationToken.ThrowIfCancellationRequested();
        await photoStream.CopyToAsync(memory, cancellationToken);
        byte[] bytes = memory.ToArray();

        if (!passport)
        {
            var engine = ruEngine ?? enEngine!;
            var text = await ReadDocumentAsync(bytes, engine, cancellationToken);
            if (!string.IsNullOrWhiteSpace(text))
                return text;
            var enhanced = await ImagePreprocessor.Instance.PreprocessForOcrAsync(bytes);
            return await ReadDocumentAsync(enhanced, engine, cancellationToken);
        }

        // Предварительная обработка изображения (выравнивание наклона, оттенки серого, бинаризация)
        bytes = await ImagePreprocessor.Instance.PreprocessForOcrAsync(bytes);
        cancellationToken.ThrowIfCancellationRequested();

        using var original = SKBitmap.Decode(bytes);
        if (original is null)
            return string.Empty;

        // Относительное разделение: верхняя зона 0..75% высоты (визуальная), нижняя 75..100% (MRZ)
        int splitY = Math.Max(1, (int)(original.Height * 0.75));
        var topRect = new SKRectI(0, 0, original.Width, splitY);
        var bottomRect = new SKRectI(0, splitY, original.Width, original.Height);

        using var topBitmap = new SKBitmap(topRect.Width, topRect.Height);
        original.ExtractSubset(topBitmap, topRect);

        using var bottomBitmap = new SKBitmap(bottomRect.Width, bottomRect.Height);
        original.ExtractSubset(bottomBitmap, bottomRect);

        string topText = string.Empty;
        if (ruEngine is not null && topBitmap.Width > 0 && topBitmap.Height > 0)
        {
            using var topSoftwareBitmap = await ToSoftwareBitmapAsync(topBitmap);
            var topResult = await ruEngine.RecognizeAsync(topSoftwareBitmap);
            topText = topResult.Text ?? string.Empty;
        }

        cancellationToken.ThrowIfCancellationRequested();

        string bottomText = string.Empty;
        var mrzEngine = enEngine ?? ruEngine;
        if (mrzEngine is not null && bottomBitmap.Width > 0 && bottomBitmap.Height > 0)
        {
            using var bottomSoftwareBitmap = await ToSoftwareBitmapAsync(bottomBitmap);
            var bottomResult = await mrzEngine.RecognizeAsync(bottomSoftwareBitmap);
            bottomText = bottomResult.Text ?? string.Empty;
        }

        if (string.IsNullOrWhiteSpace(topText))
            return bottomText;
        if (string.IsNullOrWhiteSpace(bottomText))
            return topText;

        return $"{topText}\n{bottomText}";
    }

    private static async Task<string> ReadDocumentAsync(byte[] bytes, OcrEngine engine, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var original = SKBitmap.Decode(bytes);
        if (original is null)
            return string.Empty;

        int maxSide = Math.Max(original.Width, original.Height);
        double scale = Math.Min(1d, (double)OcrEngine.MaxImageDimension / maxSide);
        using var resized = scale < 1 ? original.Resize(new SKImageInfo(
            Math.Max(1, (int)(original.Width * scale)),
            Math.Max(1, (int)(original.Height * scale))), SKSamplingOptions.Default) : null;
        using var bitmap = await ToSoftwareBitmapAsync(resized ?? original);
        var result = await engine.RecognizeAsync(bitmap);
        token.ThrowIfCancellationRequested();
        return PreserveColumns(result.Lines.Select(line => new ScanLine(line.Text,
            line.Words.Select(word => new ScanWord(word.Text, word.BoundingRect.X,
                word.BoundingRect.Width, word.BoundingRect.Height)).ToArray())).ToArray());
    }

    internal record ScanWord(string Text, double Left, double Width, double Height);
    internal record ScanLine(string Text, ScanWord[] Words);

    internal static string PreserveColumns(ScanLine[] lines)
    {
        // Keep the engine's original punctuation and spacing outside confirmed gaps.
        var gaps = lines.Select(line =>
        {
            var candidates = new List<(int Start, int End, double X, double Height)>();
            int end = 0;
            for (int i = 0; i < line.Words.Length; i++)
            {
                var word = line.Words[i];
                int start = line.Text.IndexOf(word.Text, end, StringComparison.Ordinal);
                if (start < 0) { candidates.Clear(); break; }
                if (i > 0)
                {
                    var previous = line.Words[i-1];
                    double height = Math.Max(word.Height, previous.Height);
                    if (height > 0 && word.Left - previous.Left - previous.Width > 2 * height &&
                        line.Text.AsSpan(end, start - end).Trim().IsEmpty)
                        candidates.Add((end, start, word.Left, height));
                }
                end = start + word.Text.Length;
            }
            return candidates;
        }).ToArray();

        bool Matches(int a, int b) => b >= 0 && b < gaps.Length && gaps[a].Count == gaps[b].Count &&
            gaps[a].Zip(gaps[b]).All(pair =>
                Math.Abs(pair.First.X - pair.Second.X) <= Math.Max(pair.First.Height, pair.Second.Height));

        return string.Join("\n", lines.Select((line, i) =>
        {
            if (gaps[i].Count is 0 or > 11 || !(Matches(i, i-1) || Matches(i, i+1))) return line.Text;
            var row = new System.Text.StringBuilder(line.Text);
            foreach (var gap in gaps[i].AsEnumerable().Reverse())
                row.Remove(gap.Start, gap.End - gap.Start).Insert(gap.Start, '\t');
            return row.ToString();
        }));
    }

    private static async Task<SoftwareBitmap> ToSoftwareBitmapAsync(SKBitmap bitmap)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = data.AsStream();

        using var randomAccessStream = new InMemoryRandomAccessStream();
        using (var output = randomAccessStream.GetOutputStreamAt(0))
        {
            using var writer = new DataWriter(output);
            byte[] buffer = new byte[stream.Length];
            stream.Read(buffer, 0, buffer.Length);
            writer.WriteBytes(buffer);
            await writer.StoreAsync();
            await output.FlushAsync();
        }
        randomAccessStream.Seek(0);

        var decoder = await BitmapDecoder.CreateAsync(randomAccessStream);
        var decoded = await decoder.GetSoftwareBitmapAsync();

        if (decoded.BitmapPixelFormat != BitmapPixelFormat.Bgra8 ||
            decoded.BitmapAlphaMode == BitmapAlphaMode.Straight)
        {
            var converted = SoftwareBitmap.Convert(decoded, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
            decoded.Dispose();
            return converted;
        }

        return decoded;
    }
}

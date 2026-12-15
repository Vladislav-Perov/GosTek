/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Модульные тесты для сервиса предобработки изображений ImagePreprocessor
 * СОДЕРЖИМОЕ: ImagePreprocessorTests
 * ЗАВИСИМОСТИ: Xunit, SkiaSharp, GosTek.Services
 * ==============================================================================
 */
using GosTek.Services;
using SkiaSharp;
using Xunit;

namespace GosTek.Tests;

public class ImagePreprocessorTests
{
    [Fact]
    public void RectangleCropAcceptsReverseCorners()
    {
        using var image = new SKBitmap(100, 80);
        image.Erase(SKColors.White);
        image.SetPixel(10, 16, SKColors.Red);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        using var result = SKBitmap.Decode(ScanImage.Crop(png.ToArray(), [new(.7, .8), new(.1, .2)]));
        Assert.Equal((60, 48), (result.Width, result.Height));
        Assert.Equal(SKColors.Red, result.GetPixel(0, 0));
    }

    [Fact]
    public void PerspectiveKeepsBothEdgesAndRejectsCrossedCorners()
    {
        using var image = new SKBitmap(100, 100);
        using var canvas = new SKCanvas(image);
        canvas.Clear(SKColors.White);
        using var paint = new SKPaint { Color = SKColors.Red };
        canvas.DrawRect(17, 7, 10, 10, paint);
        paint.Color = SKColors.Blue;
        canvas.DrawRect(84, 84, 10, 10, paint);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        var bytes = png.ToArray();
        using var result = SKBitmap.Decode(ScanImage.Crop(bytes,
            [new(.2, .1), new(.8, .1), new(.9, .9), new(.1, .9)]));
        Assert.Equal((80, 81), (result.Width, result.Height));
        Assert.Equal(SKColors.Red, result.GetPixel(2, 2));
        Assert.Equal(SKColors.Blue, result.GetPixel(78, 79));
        Assert.Throws<InvalidDataException>(() => ScanImage.Crop(bytes,
            [new(0, 0), new(1, 1), new(1, 0), new(0, 1)]));
        Assert.Throws<InvalidDataException>(() => ScanImage.Crop(bytes, [new(.1, .1), new(.1, .1)]));
    }

    [Fact]
    public void RotateAndEnhanceKeepsOriginalAndTurnsClockwise()
    {
        using var source = new SKBitmap(4, 3);
        source.Erase(SKColors.White);
        source.SetPixel(0, 0, new SKColor(80, 80, 80));
        using var png = source.Encode(SKEncodedImageFormat.Png, 100);
        var bytes = png.ToArray();
        using var rotated = SKBitmap.Decode(ScanImage.Render(bytes, 1, true));
        Assert.Equal((3, 4), (rotated.Width, rotated.Height));
        Assert.True(rotated.GetPixel(2, 0).Red < 80);
        Assert.Equal(SKColors.White, rotated.GetPixel(0, 0));
        Assert.Equal(png.ToArray(), ScanImage.Render(bytes, 4, false));
    }

    [Fact]
    public void BrokenImageIsRejectedBeforeReplacingCurrentScan()
        => Assert.Throws<InvalidDataException>(() => ScanImage.Render([1, 2, 3], 0, false));

    private readonly IImagePreprocessor _preprocessor = new ImagePreprocessor();

    [Fact]
    public async Task ToGrayscale_ThrowsOnNullOrEmpty()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _preprocessor.ToGrayscale(null!));
        await Assert.ThrowsAsync<ArgumentException>(() => _preprocessor.ToGrayscale(Array.Empty<byte>()));
    }

    [Fact]
    public async Task ToGrayscale_ConvertsColorImageToGrayscale()
    {
        byte[] samplePng = CreateSyntheticColorBitmap(20, 20);

        byte[] result = await _preprocessor.ToGrayscale(samplePng);

        Assert.NotNull(result);
        Assert.NotEmpty(result);

        using var bitmap = SKBitmap.Decode(result);
        Assert.NotNull(bitmap);
        Assert.Equal(20, bitmap.Width);
        Assert.Equal(20, bitmap.Height);

        // В оттенках серого значения R, G, B равны (с допустимой погрешностью округления 1)
        for (int y = 0; y < bitmap.Height; y++) {
            for (int x = 0; x < bitmap.Width; x++) {
                var color = bitmap.GetPixel(x, y);
                Assert.InRange(Math.Abs(color.Red - color.Green), 0, 1);
                Assert.InRange(Math.Abs(color.Green - color.Blue), 0, 1);
            }
        }
    }

    [Fact]
    public async Task Binarize_ProducesPureBlackAndWhitePixels()
    {
        byte[] samplePng = CreateSyntheticColorBitmap(30, 30);

        byte[] result = await _preprocessor.Binarize(samplePng);

        Assert.NotNull(result);
        Assert.NotEmpty(result);

        using var bitmap = SKBitmap.Decode(result);
        Assert.NotNull(bitmap);

        for (int y = 0; y < bitmap.Height; y++) {
            for (int x = 0; x < bitmap.Width; x++) {
                var color = bitmap.GetPixel(x, y);
                bool isBlack = color.Red == 0 && color.Green == 0 && color.Blue == 0;
                bool isWhite = color.Red == 255 && color.Green == 255 && color.Blue == 255;
                Assert.True(isBlack || isWhite, $"Пиксель ({x},{y}) не черно-белый: R={color.Red}, G={color.Green}, B={color.Blue}");
            }
        }
    }

    [Fact]
    public async Task Binarize_ThrowsOnNullOrEmpty()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _preprocessor.Binarize(null!));
        await Assert.ThrowsAsync<ArgumentException>(() => _preprocessor.Binarize(Array.Empty<byte>()));
    }

    [Fact]
    public void CalculateOtsuThreshold_ComputesOptimumSeparation()
    {
        // Бимодальная гистограмма: пик на темных (50) и светлых (200) значениях
        int[] hist = new int[256];
        hist[40] = 50;
        hist[50] = 100;
        hist[60] = 50;

        hist[190] = 50;
        hist[200] = 100;
        hist[210] = 50;

        int total = 400;
        byte threshold = ImagePreprocessor.CalculateOtsuThreshold(hist, total);

        Assert.InRange(threshold, 50, 190);
    }

    [Fact]
    public async Task Deskew_ThrowsOnNullOrEmpty()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _preprocessor.Deskew(null!));
        await Assert.ThrowsAsync<ArgumentException>(() => _preprocessor.Deskew(Array.Empty<byte>()));
    }

    [Fact]
    public async Task Deskew_StraightImage_ReturnsValidPng()
    {
        byte[] samplePng = CreateSyntheticDocumentBitmap(60, 60);

        byte[] result = await _preprocessor.Deskew(samplePng);

        Assert.NotNull(result);
        Assert.NotEmpty(result);

        using var bitmap = SKBitmap.Decode(result);
        Assert.NotNull(bitmap);
        Assert.Equal(60, bitmap.Width);
        Assert.Equal(60, bitmap.Height);
    }

    [Fact]
    public async Task PreprocessForOcrAsync_PipelineExecution_Success()
    {
        byte[] samplePng = CreateSyntheticDocumentBitmap(40, 40);

        byte[] result = await _preprocessor.PreprocessForOcrAsync(samplePng);

        Assert.NotNull(result);
        Assert.NotEmpty(result);

        using var bitmap = SKBitmap.Decode(result);
        Assert.NotNull(bitmap);

        // Результат бинаризован
        var color = bitmap.GetPixel(5, 5);
        bool isPureBw = (color.Red == 0 || color.Red == 255) && color.Red == color.Green && color.Green == color.Blue;
        Assert.True(isPureBw);
    }

    [Fact]
    public async Task PreprocessForOcrAsync_ReturnsEmptyOnNullOrEmptyInput()
    {
        var resultNull = await _preprocessor.PreprocessForOcrAsync(null!);
        Assert.Empty(resultNull);

        var resultEmpty = await _preprocessor.PreprocessForOcrAsync(Array.Empty<byte>());
        Assert.Empty(resultEmpty);
    }

    private static byte[] CreateSyntheticColorBitmap(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bitmap)) {
            canvas.Clear(SKColors.White);

            using var redPaint = new SKPaint { Color = SKColors.Red };
            canvas.DrawRect(0, 0, width / 2f, height, redPaint);

            using var bluePaint = new SKPaint { Color = SKColors.Blue };
            canvas.DrawRect(width / 2f, 0, width / 2f, height, bluePaint);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static byte[] CreateSyntheticDocumentBitmap(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bitmap)) {
            canvas.Clear(SKColors.White);

            using var textPaint = new SKPaint { Color = SKColors.Black, StrokeWidth = 2 };
            // Горизонтальные линии, имитирующие строки текста документа
            for (int y = 8; y < height; y += 8) {
                canvas.DrawLine(4, y, width - 4, y, textPaint);
            }
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}

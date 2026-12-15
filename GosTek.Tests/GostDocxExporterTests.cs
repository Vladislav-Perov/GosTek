/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Unit-тесты генератора документов DOCX по ГОСТ (GostDocxExporter)
 * ==============================================================================
 */
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using GosTek.Models;
using GosTek.Services;
using SkiaSharp;
using Xunit;

namespace GosTek.Tests;

public class GostDocxExporterTests : IDisposable
{
    private readonly string _testDir;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TableRecoveryPreservesCellsAndAdjacentText(bool preserve)
    {
        var path = Path.Combine(_testDir, "table.docx");
        GostDocxExporter.ExportToDocx(path,
            "Поставка.\nТовар   Количество   Единица\nБумага\t2\tпачки\nКарандаш\t\tшт.\nИтого.",
            new() { RestoreTables = true, PreserveLineBreaks = preserve });
        using var doc = WordprocessingDocument.Open(path, false);
        var body = doc.MainDocumentPart!.Document.Body!;
        var table = Assert.Single(body.Elements<Table>());
        Assert.Equal(3, table.Elements<TableRow>().Count());
        Assert.Equal(new[] { "Товар", "Количество", "Единица", "Бумага", "2", "пачки", "Карандаш", "", "шт." },
            table.Descendants<TableCell>().Select(c => c.InnerText));
        Assert.Equal(new[] { "Поставка.", "Итого." }, body.Elements<Paragraph>().Select(p => p.InnerText));
    }

    [Fact]
    public void InconsistentColumnsStayAsText()
    {
        var blocks = UniversalDocumentParser.Parse("Товар   Количество\nБумага   2   шт.", true, true);
        Assert.All(blocks, b => Assert.Null(b.Rows));
    }

    private sealed class RussianOcrFactAttribute : FactAttribute
    {
        public RussianOcrFactAttribute()
        {
            if (!OperatingSystem.IsWindows() ||
                !Windows.Media.Ocr.OcrEngine.IsLanguageSupported(new Windows.Globalization.Language("ru-RU")))
                Skip = "Нужен русский языковой пакет Windows OCR.";
        }
    }

    [RussianOcrFact]
    public async Task WindowsOcrFromRotatedScanToWord()
    {
        using var bitmap = new SKBitmap(1060, 270);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        using var face = SKTypeface.FromFamilyName("Arial");
        using var font = new SKFont(face, 46);
        using var paint = new SKPaint { Color = new SKColor(95, 95, 95), IsAntialias = true };
        string[] lines = ["Первая строка 123", "Вторая строка 456"];
        for (int i = 0; i < lines.Length; i++)
            canvas.DrawText(lines[i], 50, 90 + i * 90, SKTextAlign.Left, font, paint);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        var sideways = ScanImage.Render(png.ToArray(), 3, false);
        using var upright = new MemoryStream(ScanImage.Render(sideways, 1, true));
        var recognized = await OcrService.RecognizeDocumentAsync(upright);
        var path = Path.Combine(_testDir, "ocr.docx");
        GostDocxExporter.ExportToDocx(path, recognized, new());
        using var word = WordprocessingDocument.Open(path, false);
        Assert.Equal(lines, word.MainDocumentPart!.Document.Body!.Elements<Paragraph>().Select(p => p.InnerText));
    }

    public GostDocxExporterTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), $"gost_export_tests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_testDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_testDir))
                Directory.Delete(_testDir, true);
        }
        catch
        {
            // ignore
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ScanKeepsContactAndTableRowsInWord(bool preserve)
    {
        string path = Path.Combine(_testDir, "rows.docx");
        string[] rows = ["Адрес: г. Минск", "Телефон: 1234567", "УНП: 123456789",
                         "Товар   Количество", "Бумага   2", "Ручки   3"];
        GostDocxExporter.ExportToDocx(path, string.Join("\r\n", rows), new() { PreserveLineBreaks = preserve });
        using var doc = WordprocessingDocument.Open(path, false);
        Assert.Equal(rows, doc.MainDocumentPart!.Document.Body!.Elements<Paragraph>().Select(p => p.InnerText));
    }

    [Fact]
    public void ScanKeepsSeparateLinesAndBlankParagraphInWord()
    {
        string path = Path.Combine(_testDir, "scan.docx");
        GostDocxExporter.ExportToDocx(path, "GosTek 12345\r\nДокумент 67890\n\nАдрес получателя", new());
        using var doc = WordprocessingDocument.Open(path, false);
        var paragraphs = doc.MainDocumentPart!.Document.Body!.Elements<Paragraph>().Select(p => p.InnerText);
        Assert.Equal(new[] { "GosTek 12345", "Документ 67890", "", "Адрес получателя" }, paragraphs);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public void PreviewSupportsPreservationAndJoining(string separator)
    {
        var text = "Первая строка" + separator + "продолжение";
        Assert.Equal(2, UniversalDocumentParser.Parse(text, preserveLineBreaks: true).Count);
        Assert.Equal("Первая строка продолжение", Assert.Single(
            UniversalDocumentParser.Parse(text, preserveLineBreaks: false)).Text);
    }

    [Fact]
    public void ExportToDocx_CreatesValidFileWithGostProperties()
    {
        string filePath = Path.Combine(_testDir, "test_doc.docx");
        string rawText = @"ПРИКАЗ
17 ноября 2026 г. № 102
О назначении ответственных лиц

В соответствии с правилами пожарной безопасности
приказываю:
1. Назначить Иванова И.И. ответственным за пожарную безопасность.
2. Контроль возложить на заместителя директора.

Директор";

        var options = new GostFormattingOptions
        {
            FontFamily = "Times New Roman",
            FontSizePt = 14.0,
            LineSpacing = 1.5,
            FirstLineIndentCm = 1.25,
            MarginLeftMm = 30.0,
            MarginRightMm = 15.0
        };

        GostDocxExporter.ExportToDocx(filePath, rawText, options);

        Assert.True(File.Exists(filePath));
        var fileInfo = new FileInfo(filePath);
        Assert.True(fileInfo.Length > 0);

        // Проверяем структуру OpenXML
        using var doc = WordprocessingDocument.Open(filePath, false);
        Assert.NotNull(doc.MainDocumentPart);
        Assert.NotNull(doc.MainDocumentPart.Document);
        Assert.NotNull(doc.MainDocumentPart.Document.Body);

        var sectionProps = doc.MainDocumentPart.Document.Body.Elements<SectionProperties>().FirstOrDefault();
        Assert.NotNull(sectionProps);

        var margin = sectionProps.Elements<PageMargin>().FirstOrDefault();
        Assert.NotNull(margin);
        // 30 мм * 56.7 = ~1701 dxa
        Assert.True(margin.Left?.Value >= 1700);

        // Проверяем параграфы
        var paragraphs = doc.MainDocumentPart.Document.Body.Elements<Paragraph>().ToList();
        Assert.NotEmpty(paragraphs);
    }
}

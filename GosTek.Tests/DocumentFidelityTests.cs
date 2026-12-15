using GosTek.Services;

namespace GosTek.Tests;

public class DocumentFidelityTests
{
    [Fact]
    public void OcrKeepsAlignedColumnsButIgnoresIsolatedGaps()
    {
        OcrService.ScanLine Row(string name, int x) =>
            new(name + " 2", [new(name, 0, 70, 20), new("2", x, 10, 20)]);
        var text = OcrService.PreserveColumns([Row("Номер", 310), Row("Бумага", 190),
            Row("Ручки", 194), Row("Остаток", 77)]);
        Assert.Equal("Номер 2\nБумага\t2\nРучки\t2\nОстаток 2", text);
        var table = Assert.Single(UniversalDocumentParser.Parse(text, true, true), b => b.Rows != null);
        Assert.Equal("Ручки", table.Rows![1][0]);
    }

    [Fact]
    public void AdditionalScanKeepsEditedTextAndSeparatesPages()
    {
        var text = Views.ScanPage.AppendPage("Правка\r\nСтрока 2\r\n", "\nСтраница 2");
        Assert.Equal("Правка\r\nСтрока 2\n\nСтраница 2", text);
        Assert.Equal("Страница 1", Views.ScanPage.AppendPage(null, "Страница 1"));
    }

    [Theory]
    [InlineData("Встреча 12 марта.", "Встреча весной.")]
    [InlineData("Я не получил ответ.", "Я получил ответ.")]
    [InlineData("Адресат [ФИО_1].", "Адресат неизвестен.")]
    [InlineData("Срок 5 дней.", "Срок 5.")]
    public void EditsMustKeepOriginalData(string original, string changed)
    {
        foreach (var mode in new[] { Models.WritingMode.Proofread, Models.WritingMode.Formalize })
        {
            var request = new GenerationRequest("Исправь текст", "document_text", original) { Mode = mode };
            GenerationQuality.Validate(request, original);
            Assert.Throws<AiAssistantException>(() => GenerationQuality.Validate(request, changed));
        }
    }

    [Theory]
    [InlineData("С 12 марта по 15 апреля.", "С 15 марта по 12 апреля.")]
    [InlineData("С 1 мая 2025 по 1 июня 2026.", "С 1 мая 2026 по 1 июня 2025.")]
    [InlineData("На 1,5 часа и 2,5 дня.", "На 1,5 дня и 2,5 часа.")]
    [InlineData("Я не получил ответ.", "Я получил ответ.")]
    public void RejectsChangedFacts(string source, string answer)
    {
        var request = new GenerationRequest(source, "explanation", null);
        Assert.Throws<AiAssistantException>(() => GenerationQuality.Validate(request, answer));
    }

    [Fact]
    public void AllowsUnchangedFactsWithDifferentSpacing()
    {
        var request = new GenerationRequest("С 12 марта на 2 часа.", "explanation", null);
        GenerationQuality.Validate(request, "С 12\u00a0марта на 2 ч.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OpeningRequestWithoutTitleIsBody(bool preserve)
    {
        var blocks = UniversalDocumentParser.Parse("Директору школы\nПрошу выдать справку.", preserve);
        Assert.Contains(blocks, b => b.Type == DocumentBlockType.HeaderRight);
        Assert.DoesNotContain(blocks, b => b.Type == DocumentBlockType.Title);
        Assert.Contains(blocks, b => b.Type == DocumentBlockType.Paragraph && b.Text == "Прошу выдать справку.");
    }

    [Fact]
    public void NumericLineDoesNotBecomeHeading()
    {
        var blocks = UniversalDocumentParser.Parse("Номер заявки\n12345\nДополнение", true);
        Assert.All(blocks, b => Assert.Equal(DocumentBlockType.Paragraph, b.Type));
    }

    [Fact]
    public void AutoParagraphsKeepContactDetailsAndTableRowsSeparate()
    {
        string[] lines = ["Адрес: г. Минск", "Телефон: 1234567", "УНП: 123456789",
                          "Товар\tКоличество", "Бумага\t2", "Ручки\t3", "Текст продолжается", "на второй строке."];
        var blocks = UniversalDocumentParser.Parse(string.Join("\n", lines));
        Assert.Equal(lines.Take(6).Append("Текст продолжается на второй строке."), blocks.Select(b => b.Text));
    }
}

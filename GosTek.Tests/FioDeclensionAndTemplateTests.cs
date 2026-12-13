using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using GosTek.Models;
using GosTek.Services;
using Xunit;

namespace GosTek.Tests;

public class FioDeclensionAndTemplateTests
{
    [Theory]
    [InlineData("Иванов Иван Иванович", FioCase.Genitive, "Иванова Ивана Ивановича")]
    [InlineData("Иванов Иван Иванович", FioCase.Dative, "Иванову Ивану Ивановичу")]
    [InlineData("Иванов Иван Иванович", FioCase.Accusative, "Иванова Ивана Ивановича")]
    [InlineData("Иванов Иван Иванович", FioCase.Instrumental, "Ивановым Иваном Ивановичем")]
    [InlineData("Иванов Иван Иванович", FioCase.Prepositional, "Иванове Иване Ивановиче")]
    [InlineData("Петрова Анна Сергеевна", FioCase.Genitive, "Петровой Анны Сергеевны")]
    [InlineData("Петрова Анна Сергеевна", FioCase.Dative, "Петровой Анне Сергеевне")]
    [InlineData("Петрова Анна Сергеевна", FioCase.Accusative, "Петрову Анну Сергеевну")]
    [InlineData("Петрова Анна Сергеевна", FioCase.Instrumental, "Петровой Анной Сергеевной")]
    [InlineData("Шевченко Пётр Николаевич", FioCase.Genitive, "Шевченко Петра Николаевича")]
    [InlineData("Бондаренко Ольга Андреевна", FioCase.Dative, "Бондаренко Ольге Андреевне")]
    [InlineData("Ковалёнок Мария Петровна", FioCase.Genitive, "Ковалёнок Марии Петровны")]
    [InlineData("Черных Олег Дмитриевич", FioCase.Prepositional, "Черных Олеге Дмитриевиче")]
    [InlineData("Дмитрий", FioCase.Prepositional, "Дмитрии")]
    [InlineData("Петров-Водкин Кузьма Сергеевич", FioCase.Genitive, "Петрова-Водкина Кузьмы Сергеевича")]
    [InlineData("Иванов И. И.", FioCase.Genitive, "Иванова И. И.")]
    [InlineData("Иванова И. И.", FioCase.Dative, "Ивановой И. И.")]
    [InlineData("ИВАНОВ ИВАН ИВАНОВИЧ", FioCase.Genitive, "ИВАНОВА ИВАНА ИВАНОВИЧА")]
    public void DeclineFio_HandlesCasesGenderAndIndeclinableSurnames(string input, FioCase fioCase, string expected)
    {
        Assert.Equal(expected, RuFormat.DeclineFio(input, fioCase));
    }

    [Fact]
    public void ParseTokenFull_SupportsCaseAndOptionalDirectivesInAnyOrder()
    {
        var p1 = TemplateEngine.ParseTokenFull("ФИО|род");
        Assert.Equal("ФИО", p1.Label);
        Assert.Equal(FioCase.Genitive, p1.Case);
        Assert.False(p1.IsOptional);

        var p2 = TemplateEngine.ParseTokenFull("ФИО-Иванов И.И.|дат|необязательно");
        Assert.Equal("ФИО", p2.Label);
        Assert.Equal("Иванов И.И.", p2.Hint);
        Assert.Equal(FioCase.Dative, p2.Case);
        Assert.True(p2.IsOptional);

        var p3 = TemplateEngine.ParseTokenFull("ФИО|необязательно|твор");
        Assert.Equal("ФИО", p3.Label);
        Assert.Equal(FioCase.Instrumental, p3.Case);
        Assert.True(p3.IsOptional);

        // Первый сегмент «Род» не должен восприниматься как директива падежа
        var p4 = TemplateEngine.ParseTokenFull("Род|мужской");
        Assert.Equal("Род", p4.Label);
        Assert.Equal("мужской", p4.Hint);
        Assert.Equal(FioCase.Nominative, p4.Case);
    }

    [Fact]
    public void ScanAndFillTo_SingleFieldInMultipleCases_DeclinesPerOccurrence()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"fio_decl_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var templatePath = Path.Combine(dir, "Заявления_Тест.docx");
            var outputPath = Path.Combine(dir, "filled.docx");

            using (var doc = WordprocessingDocument.Create(templatePath, WordprocessingDocumentType.Document))
            {
                var main = doc.AddMainDocumentPart();
                main.Document = new Document(new Body(
                    new Paragraph(new Run(new Text("От [ФИО|род]"))),
                    new Paragraph(new Run(new Text("Выдать [ФИО|дат|необязательно]"))),
                    new Paragraph(new Run(new Text("Подпись: [ФИО]")))));
                main.Document.Save();
            }

            var scanned = TemplateEngine.Scan(dir);
            var def = Assert.Single(scanned);

            // Все три маркера объединяются в одно поле ввода ФИО
            var field = Assert.Single(def.Fields);
            Assert.Equal("фио", field.Id);
            Assert.True(field.IsOptional);

            var preview = TemplateEngine.ReadPreview(templatePath);
            Assert.Equal(FioCase.Genitive, preview[0].Parts[1].Case);
            Assert.Equal(FioCase.Dative, preview[1].Parts[1].Case);
            Assert.Equal(FioCase.Nominative, preview[2].Parts[1].Case);

            TemplateEngine.FillTo(def, new Dictionary<string, string>
            {
                ["фио"] = "Иванов Иван Иванович"
            }, outputPath);

            using var outDoc = WordprocessingDocument.Open(outputPath, false);
            var text = outDoc.MainDocumentPart!.Document!.Body!.InnerText;
            Assert.Contains("От Иванова Ивана Ивановича", text);
            Assert.Contains("Выдать Иванову Ивану Ивановичу", text);
            Assert.Contains("Подпись: Иванов Иван Иванович", text);
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, true);
        }
    }
}

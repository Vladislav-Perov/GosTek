using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using GosTek.Models;

namespace GosTek.Tests;

public class OfficialFormsTests
{
    [Fact]
    public void MnsFormsUseDirectOfficialDownloads()
    {
        var forms = OfficialForms.Items;

        Assert.Equal(3, forms.Count);
        Assert.Equal(forms.Count, forms.Select(form => form.Id).Distinct().Count());
        Assert.All(forms, form =>
        {
            Assert.Equal(OfficialForms.Category, form.Category);
            Assert.NotNull(form.OriginalDocument);
            Assert.Equal(Uri.UriSchemeHttps, form.OriginalDocument.Scheme);
            Assert.Equal("nalog.gov.by", form.OriginalDocument.Host);
            Assert.StartsWith("/upload/", form.OriginalDocument.AbsolutePath);
            Assert.Contains("МНС", form.Description);
        });
        Assert.Single(forms, form => form.OriginalDocument!.AbsolutePath.EndsWith(".docx", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(2, forms.Count(form => form.OriginalDocument!.AbsolutePath.EndsWith(".xls", StringComparison.OrdinalIgnoreCase)));
    }

    [Theory]
    [InlineData("28", "02", "Х", true)]
    [InlineData("29", "02", "", false)]
    [InlineData("02", "04", "Х", false)]
    [InlineData("28", "02", "да", false)]
    public void MnsExtractRequiresValidDatesAndAnExplicitNotificationMark(
        string startDay, string startMonth, string notification, bool valid)
    {
        var fields = new Dictionary<string, string>
        {
            ["день начала"] = startDay, ["месяц начала"] = startMonth, ["год начала"] = "2026",
            ["день окончания"] = "31", ["месяц окончания"] = "03", ["год окончания"] = "2026",
            ["день подписания"] = "10", ["месяц подписания"] = "12", ["год подписания"] = "2026",
            ["отметка для личного кабинета"] = notification
        };
        Assert.Equal(valid, OfficialForms.ValidateExtract(fields) is null);
    }

    [Fact]
    public void MnsExtractFillsTableCellsAndPreservesThePaperForm()
    {
        var folder = Directory.CreateTempSubdirectory("gostek-mns-");
        try
        {
            string source = Path.Combine(folder.FullName, OfficialForms.ExtractAsset);
            File.Copy(Path.Combine(AppContext.BaseDirectory, OfficialForms.ExtractAsset), source);
            var form = Assert.Single(TemplateEngine.Scan(folder.FullName));
            Assert.Equal(21, form.Fields.Length);
            Assert.Contains(form.Fields, field => field.Label == "УНП" && field.IsOptional);

            var example = new Dictionary<string, string>
            {
                ["Район или город инспекции"] = "Советскому району г. Минска",
                ["ФИО или наименование плательщика"] = "Тестов Алексей Сергеевич",
                ["Адрес места жительства или нахождения"] = "г. Минск, ул. Примерная, д. 10",
                ["День начала"] = "01",
                ["Месяц начала"] = "01",
                ["Год начала"] = "2024",
                ["День окончания"] = "31",
                ["Месяц окончания"] = "12",
                ["Год окончания"] = "2024",
                ["Отметка для личного кабинета"] = "Х",
                ["Инициалы и фамилия подписанта"] = "А. С. Тестов",
                ["День подписания"] = "10",
                ["Месяц подписания"] = "12",
                ["Год подписания"] = "2026"
            };
            foreach (var field in form.Fields.Where(field => !field.IsOptional))
                Assert.Contains(field.Label, example.Keys);

            string output = Path.Combine(folder.FullName, "filled.docx");
            TemplateEngine.FillTo(form, example.ToDictionary(p => TemplateEngine.FieldId(p.Key), p => p.Value), output);
            using var original = WordprocessingDocument.Open(source, false);
            using var edited = WordprocessingDocument.Open(output, false);
            var sourceBody = original.MainDocumentPart!.Document.Body!;
            var result = edited.MainDocumentPart!.Document.Body!;
            var tables = result.Elements<Table>().ToArray();

            Assert.Equal(8, tables.Length);
            Assert.Equal(sourceBody.GetFirstChild<SectionProperties>()!.OuterXml,
                result.GetFirstChild<SectionProperties>()!.OuterXml);
            Assert.Equal(sourceBody.Descendants<TableCellProperties>().Select(p => p.OuterXml),
                result.Descendants<TableCellProperties>().Select(p => p.OuterXml));
            Assert.Equal("Тестов Алексей Сергеевич", tables[3].Descendants<TableCell>().First().InnerText);
            Assert.Equal(new[] { "01", "01", "2024" },
                tables[4].Elements<TableRow>().First().Elements<TableCell>().Skip(1).Take(3).Select(cell => cell.InnerText));
            Assert.Contains("(подпись)", tables[6].InnerText);
            Assert.Contains("Указывается необходимое количество налоговых периодов.", result.InnerText);
            Assert.DoesNotContain('{', result.InnerText);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}

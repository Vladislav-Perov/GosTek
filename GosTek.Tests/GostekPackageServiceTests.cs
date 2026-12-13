using System.IO.Compression;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using GosTek.Models;
using GosTek.Services;
using Xunit;

namespace GosTek.Tests;

public class GostekPackageServiceTests
{
    private static void CreateValidDocx(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var doc = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document);
        var main = doc.AddMainDocumentPart();
        main.Document = new Document(new Body(new Paragraph(new Run(new Text(text)))));
        main.Document.Save();
    }

    [Fact]
    public async Task ExportInspectAndImport_RoundtripsTemplatesAndRulesSafely()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"pkg_test_{Guid.NewGuid():N}");
        var srcDir = Path.Combine(tempRoot, "src");
        var dstTemplates = Path.Combine(tempRoot, "dst_templates");
        var srcRulesPath = Path.Combine(tempRoot, "src_rules.json");
        var dstRulesPath = Path.Combine(tempRoot, "dst_rules.json");
        var pkgPath = Path.Combine(tempRoot, "bundle.zip");

        try
        {
            var t1Path = Path.Combine(srcDir, "Учёба", "Учёба_Заявление.docx");
            var t2Path = Path.Combine(srcDir, "Договоры", "Договоры_Услуга.docx");
            CreateValidDocx(t1Path, "Заявление [ФИО]");
            CreateValidDocx(t2Path, "Договор [Организация]");

            var templates = new[]
            {
                new TemplateDef("t1", "Заявление", "Учёба", t1Path, Array.Empty<TemplateField>()),
                new TemplateDef("t2", "Услуга", "Договоры", t2Path, Array.Empty<TemplateField>())
            };

            var customRule = RuleSets.MasterRule with
            {
                Id = "bgtu_custom",
                Title = "Стандарт БГТУ",
                IsCustom = true,
                FontSizePt = 14
            };

            await GostekPackageService.ExportPackageAsync(pkgPath, "Пакет кафедры", templates, new[] { customRule });
            Assert.True(File.Exists(pkgPath));

            var dstRulesService = new CustomRulesService(dstRulesPath);
            await dstRulesService.LoadRulesAsync();

            using (var inspectStream = File.OpenRead(pkgPath))
            {
                var summary = GostekPackageService.InspectPackage(inspectStream, dstTemplates, dstRulesService);
                Assert.Equal("Пакет кафедры", summary.PackageName);
                Assert.Equal(2, summary.TemplateCount);
                Assert.Equal(1, summary.RuleCount);
                Assert.Equal(0, summary.TotalConflicts);
            }

            using (var importStream = File.OpenRead(pkgPath))
            {
                var result = await GostekPackageService.ImportPackageAsync(
                    importStream, dstTemplates, dstRulesService, PackageConflictMode.Skip);

                Assert.Equal(2, result.ImportedTemplates);
                Assert.Equal(1, result.ImportedRules);
            }

            Assert.True(File.Exists(Path.Combine(dstTemplates, "Учёба", "Учёба_Заявление.docx")));
            Assert.True(File.Exists(Path.Combine(dstTemplates, "Договоры", "Договоры_Услуга.docx")));
            Assert.Contains(dstRulesService.GetCustomRules(), r => r.Title == "Стандарт БГТУ");

            // Повторный импорт в режиме KeepBoth создаёт копии и не перезаписывает исходник
            using (var conflictInspect = File.OpenRead(pkgPath))
            {
                var conflictSummary = GostekPackageService.InspectPackage(conflictInspect, dstTemplates, dstRulesService);
                Assert.Equal(2, conflictSummary.ConflictingTemplatesCount);
                Assert.Equal(1, conflictSummary.ConflictingRulesCount);
            }

            using (var keepBothStream = File.OpenRead(pkgPath))
            {
                var keepResult = await GostekPackageService.ImportPackageAsync(
                    keepBothStream, dstTemplates, dstRulesService, PackageConflictMode.KeepBoth);
                Assert.Equal(2, keepResult.ImportedTemplates);
                Assert.Equal(1, keepResult.ImportedRules);
            }

            Assert.True(File.Exists(Path.Combine(dstTemplates, "Учёба", "Учёба_Заявление (2).docx")));
            Assert.Contains(dstRulesService.GetCustomRules(), r => r.Title == "Стандарт БГТУ (2)");
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, true);
        }
    }

    [Fact]
    public async Task ImportPackage_RejectsDisallowedFilesZipSlipAndFakeDocx()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"pkg_sec_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        var rulesPath = Path.Combine(tempRoot, "rules.json");
        var rulesService = new CustomRulesService(rulesPath);
        await rulesService.LoadRulesAsync();

        try
        {
            // 1. Посторонний исполняемый файл
            using (var exePkg = new MemoryStream())
            {
                using (var archive = new ZipArchive(exePkg, ZipArchiveMode.Create, leaveOpen: true))
                {
                    var entry = archive.CreateEntry("templates/payload.exe");
                    using var w = new StreamWriter(entry.Open());
                    w.Write("MZ");
                }
                exePkg.Position = 0;
                Assert.Throws<InvalidDataException>(() => GostekPackageService.InspectPackage(exePkg, tempRoot, rulesService));
            }

            // 2. Zip Slip (../)
            using (var slipPkg = new MemoryStream())
            {
                using (var archive = new ZipArchive(slipPkg, ZipArchiveMode.Create, leaveOpen: true))
                {
                    var entry = archive.CreateEntry("templates/../../evil.docx");
                    using var w = new StreamWriter(entry.Open());
                    w.Write("bad");
                }
                slipPkg.Position = 0;
                Assert.Throws<InvalidDataException>(() => GostekPackageService.InspectPackage(slipPkg, tempRoot, rulesService));
            }

            // 3. Поддельный .docx (невалидный OpenXML)
            using (var fakeDocxPkg = new MemoryStream())
            {
                using (var archive = new ZipArchive(fakeDocxPkg, ZipArchiveMode.Create, leaveOpen: true))
                {
                    var entry = archive.CreateEntry("templates/Тест/fake.docx");
                    using var w = new StreamWriter(entry.Open());
                    w.Write("not-a-docx");
                }
                fakeDocxPkg.Position = 0;
                await Assert.ThrowsAnyAsync<Exception>(() =>
                    GostekPackageService.ImportPackageAsync(fakeDocxPkg, tempRoot, rulesService, PackageConflictMode.Skip));
            }
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, true);
        }
    }

    [Fact]
    public async Task ImportPackage_PlainExplorerZipWithDocxFiles_ImportsCleanly()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"pkg_plain_{Guid.NewGuid():N}");
        var srcDir = Path.Combine(tempRoot, "src");
        var dstDir = Path.Combine(tempRoot, "dst");
        var zipPath = Path.Combine(tempRoot, "manual_templates.zip");
        var rulesPath = Path.Combine(tempRoot, "rules.json");

        try
        {
            var doc1 = Path.Combine(srcDir, "Договор.docx");
            var doc2 = Path.Combine(srcDir, "Заявление.docx");
            CreateValidDocx(doc1, "Тест 1 [ФИО]");
            CreateValidDocx(doc2, "Тест 2 [Дата]");

            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                zip.CreateEntryFromFile(doc1, "Договор.docx");
                zip.CreateEntryFromFile(doc2, "Учёба/Заявление.docx");
                var macMeta = zip.CreateEntry("__MACOSX/._Договор.docx");
                using var w = new StreamWriter(macMeta.Open());
                w.Write("meta");
            }

            var rulesService = new CustomRulesService(rulesPath);
            await rulesService.LoadRulesAsync();

            using (var inspectStream = File.OpenRead(zipPath))
            {
                var summary = GostekPackageService.InspectPackage(inspectStream, dstDir, rulesService);
                Assert.Equal(2, summary.TemplateCount);
                Assert.Equal(0, summary.RuleCount);
            }

            using (var importStream = File.OpenRead(zipPath))
            {
                var result = await GostekPackageService.ImportPackageAsync(
                    importStream, dstDir, rulesService, PackageConflictMode.KeepBoth);
                Assert.Equal(2, result.ImportedTemplates);
            }

            Assert.True(File.Exists(Path.Combine(dstDir, "Мои шаблоны", "Договор.docx")));
            Assert.True(File.Exists(Path.Combine(dstDir, "Учёба", "Заявление.docx")));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, true);
        }
    }

    [Theory]
    [InlineData("bundle.zip", true)]
    [InlineData("BUNDLE.ZIP", true)]
    [InlineData("bundle.gostek", false)]
    [InlineData("template.docx", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsPackageExtension_AllowsOnlyZip(string? fileName, bool expected)
    {
        Assert.Equal(expected, GostekPackageService.IsPackageExtension(fileName));
    }

    [Fact]
    public void WindowsPickerFilters_RemoveGostekAndConfigureComDialog()
    {
        var packageFilters = Views.DocumentPicker.ResolveWindowsFilters(Views.DocumentPicker.PackageFiles);
        Assert.NotNull(packageFilters);
        Assert.Equal(2, packageFilters!.Count);
        Assert.Equal("*.zip", packageFilters[0].Pattern);
        Assert.Equal("*.*", packageFilters[1].Pattern);

        var combinedFilters = Views.DocumentPicker.ResolveWindowsFilters(Views.DocumentPicker.TemplateOrPackageFiles);
        Assert.NotNull(combinedFilters);
        Assert.DoesNotContain(combinedFilters!, f => f.Pattern.Contains("gostek", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(combinedFilters!, f => f.Pattern == "*.docx;*.zip");
        Assert.Contains(combinedFilters!, f => f.Pattern == "*.zip");
        Assert.Contains(combinedFilters!, f => f.Pattern == "*.*");

        bool configured = false;
        uint selectedIndex = 0;
        Exception? threadEx = null;
        var staThread = new Thread(() =>
        {
            try
            {
                configured = Platforms.Windows.WindowsFilePicker.TryVerifyDialogConfiguration(
                    "Выберите пакет (.zip)", packageFilters, out selectedIndex);
            }
            catch (Exception ex)
            {
                threadEx = ex;
            }
        });
        staThread.SetApartmentState(ApartmentState.STA);
        staThread.Start();
        staThread.Join();

        Assert.Null(threadEx);
        Assert.True(configured);
        Assert.Equal(1u, selectedIndex);
    }

    [Fact]
    public async Task FailedPackageRestoresOverwrittenDocumentAndRemovesAddedDocument()
    {
        var root = Directory.CreateTempSubdirectory("gostek-rollback-").FullName;
        try
        {
            var target = Path.Combine(root, "templates");
            var original = Path.Combine(target, "a.docx");
            CreateValidDocx(original, "Старый текст");
            var before = File.ReadAllBytes(original);
            var source = Path.Combine(root, "new.docx");
            CreateValidDocx(source, "Новый текст");
            using var buffer = new MemoryStream();
            using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
                foreach (var name in new[] { "templates/a.docx", "templates/b.docx", "templates/blocked/c.docx" })
                    zip.CreateEntryFromFile(source, name);
            buffer.Position = 0;
            File.WriteAllText(Path.Combine(target, "blocked"), "Файл вместо каталога");
            var rules = new CustomRulesService(Path.Combine(root, "rules.json"));
            await Assert.ThrowsAnyAsync<IOException>(() =>
                GostekPackageService.ImportPackageAsync(buffer, target, rules, PackageConflictMode.Overwrite));
            Assert.Equal(before, File.ReadAllBytes(original));
            Assert.False(File.Exists(Path.Combine(target, "b.docx")));
        }
        finally { Directory.Delete(root, true); }
    }
}

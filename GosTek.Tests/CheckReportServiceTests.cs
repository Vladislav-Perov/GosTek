using GosTek.Models;
using GosTek.Services;
using Xunit;

namespace GosTek.Tests;

public class CheckReportServiceTests
{
    [Fact]
    public void SummarySeparatesImportantGroups()
    {
        Assert.Contains("замечаний нет", CheckReportService.Summary([]));
        var issue = new CheckIssue(IssueKind.FontName, IssueSeverity.Important, "Шрифт", "Arial", CanFix: true, AffectedCount: 10);
        Assert.Equal("Важных групп: 1. Остальных: 0.", CheckReportService.Summary([issue]));
    }

    [Fact]
    public void BuildReport_IncludesBeforeAfterCountsFixesAndRemainingIssues()
    {
        var remaining = new[]
        {
            new CheckIssue(IssueKind.MissingSection, IssueSeverity.Warning, "Список литературы", "Раздел не найден", CanFix: false)
        };

        var report = CheckReportService.BuildReport(
            fileName: "Курсовая.docx",
            ruleSet: RuleSets.MasterRule,
            info: new DocumentInfo(Pages: 12, Paragraphs: 110),
            fileSizeBytes: 42 * 1024,
            initialGroups: 3,
            appliedFixes: ["Шрифт (Arial → Times New Roman)", "Левое поле (2 см → 3 см)"],
            remainingIssues: remaining,
            hiddenCount: 1,
            timestamp: new DateTime(2026, 12, 13, 18, 30, 0));

        Assert.Contains("Курсовая.docx", report);
        Assert.Contains("Основной ГОСТ", report);
        Assert.Contains("Было 3, осталось 1", report);
        Assert.Contains("Шрифт (Arial → Times New Roman)", report);
        Assert.Contains("Требуют ручной правки в Word (1):", report);
        Assert.Contains("Список литературы", report);
        Assert.Contains("скрыто пользователем в интерфейсе замечаний — 1", report);
    }
}

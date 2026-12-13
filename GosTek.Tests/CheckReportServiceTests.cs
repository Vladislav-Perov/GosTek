using GosTek.Models;
using GosTek.Services;
using Xunit;

namespace GosTek.Tests;

public class CheckReportServiceTests
{
    [Fact]
    public void CalculateComplianceScore_ReturnsExpectedRanges()
    {
        Assert.Equal(100, CheckReportService.CalculateComplianceScore(Array.Empty<CheckIssue>()));

        var oneWarning = new[]
        {
            new CheckIssue(IssueKind.MissingSection, IssueSeverity.Warning, "Список литературы", "Не найден", CanFix: false)
        };
        int warningScore = CheckReportService.CalculateComplianceScore(oneWarning);
        Assert.InRange(warningScore, 85, 98);

        var oneImportant = new[]
        {
            new CheckIssue(IssueKind.FontName, IssueSeverity.Important, "Шрифт", "Затронуто абзацев: 10 из 10", CanFix: true, Actual: "Arial", Expected: "Times New Roman", AffectedCount: 10)
        };
        int importantScore = CheckReportService.CalculateComplianceScore(oneImportant);
        Assert.InRange(importantScore, 70, 95);
        Assert.True(importantScore < warningScore);
    }

    [Fact]
    public void BuildReport_IncludesBeforeAfterScoresFixesAndRemainingIssues()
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
            initialScore: 48,
            currentScore: 94,
            appliedFixes: ["Шрифт (Arial → Times New Roman)", "Левое поле (2 см → 3 см)"],
            remainingIssues: remaining,
            hiddenCount: 1,
            timestamp: new DateTime(2026, 12, 13, 18, 30, 0));

        Assert.Contains("Курсовая.docx", report);
        Assert.Contains("Основной ГОСТ", report);
        Assert.Contains("Было 48% → Стало 94%", report);
        Assert.Contains("Шрифт (Arial → Times New Roman)", report);
        Assert.Contains("Требуют ручной правки в Word (1):", report);
        Assert.Contains("Список литературы", report);
        Assert.Contains("скрыто пользователем в интерфейсе замечаний — 1", report);
    }
}

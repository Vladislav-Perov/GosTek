/*
 * ==============================================================================
 * НАЗНАНИЕ: Расчёт индекса соответствия ГОСТ (%) и формирование текстовой справки о проверке
 * СОДЕРЖИМОЕ: CheckReportService
 * ЗАВИСИМОСТИ: GosTek.Models.CheckIssue, GosTek.Models.RuleSet, GosTek.Services.DocumentInfo
 * ==============================================================================
 */
using System.Text;
using GosTek.Models;

namespace GosTek.Services;

/// <summary>
/// Вычисляет индекс соответствия документа правилам ГОСТ (0–100%)
/// и формирует структурированную справку о проверке и применённых исправлениях.
/// </summary>
public static class CheckReportService
{
    public static int CalculateComplianceScore(IReadOnlyList<CheckIssue>? issues)
    {
        if (issues is null || issues.Count == 0)
            return 100;

        double penalty = 0;
        bool hasImportant = false;

        foreach (var issue in issues)
        {
            int count = Math.Max(1, issue.AffectedCount ?? issue.Items?.Count ?? 1);
            if (issue.Severity == IssueSeverity.Important)
            {
                hasImportant = true;
                penalty += 14.0 + Math.Min(6.0, (count - 1) * 1.0);
            }
            else
            {
                penalty += 6.0 + Math.Min(4.0, (count - 1) * 0.5);
            }
        }

        int score = Math.Clamp((int)Math.Round(100.0 - penalty), 0, 100);
        return hasImportant ? Math.Min(score, 95) : Math.Min(score, 98);
    }

    public static string BuildReport(
        string fileName,
        RuleSet ruleSet,
        DocumentInfo info,
        long fileSizeBytes,
        int initialScore,
        int currentScore,
        IReadOnlyList<string> appliedFixes,
        IReadOnlyList<CheckIssue> remainingIssues,
        int hiddenCount = 0,
        DateTime? timestamp = null)
    {
        var when = timestamp ?? DateTime.Now;
        var sb = new StringBuilder();

        sb.AppendLine("СПРАВКА О ПРОВЕРКЕ ОФОРМЛЕНИЯ (GosTek)");
        sb.AppendLine(new string('=', 46));
        sb.AppendLine($"Файл: {fileName}");

        var metaParts = new List<string> { RuFormat.FileSize(fileSizeBytes) };
        if (info.Pages is { } pages)
            metaParts.Add(RuFormat.Count(pages, "страница", "страницы", "страниц"));
        if (info.Paragraphs > 0)
            metaParts.Add(RuFormat.Count(info.Paragraphs, "абзац", "абзаца", "абзацев"));
        sb.AppendLine($"Параметры файла: {string.Join(" • ", metaParts)}");

        sb.AppendLine($"Дата проверки: {when:dd.MM.yyyy HH:mm}");
        sb.AppendLine($"Стандарт / правило: {ruleSet.Title}");

        if (appliedFixes.Count > 0 || initialScore != currentScore)
            sb.AppendLine($"Индекс соответствия: Было {initialScore}% → Стало {currentScore}%");
        else
            sb.AppendLine($"Индекс соответствия: {currentScore}%");

        sb.AppendLine();
        sb.AppendLine("Применённые автоматические исправления:");
        if (appliedFixes.Count == 0)
        {
            sb.AppendLine("  — Не применялись");
        }
        else
        {
            foreach (var fix in appliedFixes)
                sb.AppendLine($"  • {fix}");
        }

        sb.AppendLine();
        if (remainingIssues.Count == 0)
        {
            sb.AppendLine("Оставшиеся замечания: замечаний по выбранному набору правил нет.");
        }
        else
        {
            var autoFixable = remainingIssues.Where(i => i.CanFix).ToList();
            var manualOnly = remainingIssues.Where(i => !i.CanFix).ToList();

            if (autoFixable.Count > 0)
            {
                sb.AppendLine($"Можно исправить автоматически ({autoFixable.Count}):");
                foreach (var issue in autoFixable)
                    AppendIssueLine(sb, issue);
            }

            if (manualOnly.Count > 0)
            {
                if (autoFixable.Count > 0)
                    sb.AppendLine();
                sb.AppendLine($"Требуют ручной правки в Word ({manualOnly.Count}):");
                foreach (var issue in manualOnly)
                    AppendIssueLine(sb, issue);
            }
        }

        if (hiddenCount > 0)
        {
            sb.AppendLine();
            sb.AppendLine($"Примечание: скрыто пользователем в интерфейсе замечаний — {hiddenCount}.");
        }

        return sb.ToString().TrimEnd();
    }

    private static void AppendIssueLine(StringBuilder sb, CheckIssue issue)
    {
        var severity = issue.Severity == IssueSeverity.Important ? "Важное" : "Желательно";
        var diff = issue.HasDiff ? $" ({issue.Actual ?? "—"} → {issue.Expected ?? "—"})" : "";
        var where = string.IsNullOrWhiteSpace(issue.Where) ? "" : $" [{issue.Where}]";
        sb.AppendLine($"  • [{severity}] {issue.Title}{diff}{where}");
    }
}

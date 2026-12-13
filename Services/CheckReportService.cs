using System.Text;
using GosTek.Models;

namespace GosTek.Services;

public static class CheckReportService
{
    public static string BuildReport(
        string fileName,
        RuleSet ruleSet,
        DocumentInfo info,
        long fileSizeBytes,
        int initialGroups,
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

        sb.AppendLine($"Группы замечаний. Было {initialGroups}, осталось {remainingIssues.Count}.");
        sb.AppendLine(Summary(remainingIssues));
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

    public static string Summary(IReadOnlyList<CheckIssue> issues)
    {
        if (issues.Count == 0) return "По выбранным правилам замечаний нет.";
        var important = issues.Count(i => i.Severity == IssueSeverity.Important);
        return $"Важных групп: {important}. Остальных: {issues.Count - important}.";
    }
}

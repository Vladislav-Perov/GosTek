/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Оркестратор экспорта документов (DOCX, PDF), санитизация имен файлов и диалоги шеринга
 * СОДЕРЖИМОЕ: ExportService
 * ЗАВИСИМОСТИ: GosTek.Models, GosTek.FileSaveService, GosTek.Views.Dialogs
 * ==============================================================================
 */
using GosTek.Models;
using GosTek.Views;

namespace GosTek.Services;

public static class ExportService
{
    public static string DefaultFileName(TemplateDef template)
    {
        var name = template.Title.Replace(' ', '_');
        return SettingsService.Name == NameMode.TemplateDate ? $"{name}_{DateTime.Today:yyyy-MM-dd}" : name;
    }

    public static string SafeFileName(string? input, string fallback)
    {
        var raw = (input ?? "").Trim();
        var name = Path.GetFileName(raw);
        while (name.Contains(".."))
            name = name.Replace("..", "");
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        if (name.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
            name = name[..^5];
        if (name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            name = name[..^4];
        if (name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            name = name[..^4];
        if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            name = name[..^4];
        name = name.Trim();
        return string.IsNullOrWhiteSpace(name) ? fallback : name;
    }

    public static Task<SaveResult?> SaveDocxAsync(TemplateDef template, IReadOnlyDictionary<string, string> values, string name, DocumentFormatting? formatting = null)
        => SaveAsync(name + ".docx", (fileName, overwrite) => FileSaveService.Save(template, values, fileName, overwrite, formatting));

    public static Task<SaveResult?> SavePdfAsync(TemplateDef template, IReadOnlyDictionary<string, string> values, string name, DocumentFormatting? formatting = null)
        => SaveAsync(name + ".pdf", (fileName, overwrite) => FileSaveService.SavePdf(template, values, fileName, overwrite, formatting));

    public static Task<SaveResult?> SaveCopyAsync(string sourcePath, string name, string extension = ".docx")
        => SaveAsync(name + extension, (fileName, overwrite) => FileSaveService.SaveCopy(sourcePath, fileName, overwrite));

    private static async Task<SaveResult?> SaveAsync(string fileName, Func<string, bool, SaveResult> save)
    {
        bool overwrite = false;
        if (FileSaveService.Exists(fileName)) {
            var mode = SettingsService.Conflict;
            if (mode == ConflictMode.Ask) {
                DialogButton[] choices = FileSaveService.SupportsOverwrite
                    ? [new("Добавить номер", DialogButtonStyle.Primary),
                       new("Заменить", DialogButtonStyle.DangerOutline), new("Отмена")]
                    : [new("Добавить номер", DialogButtonStyle.Primary), new("Отмена")];
                var answer = await Dialogs.ChoiceAsync(
                    $"Файл «{fileName}» уже есть", "Что сделать с новым документом?", DialogKind.Question,
                    choices);
                if (answer == 0) mode = ConflictMode.Number;
                else if (answer == 1 && FileSaveService.SupportsOverwrite) mode = ConflictMode.Overwrite;
                else return null;
            }
            if (mode == ConflictMode.Overwrite && FileSaveService.SupportsOverwrite) overwrite = true;
            else fileName = FileSaveService.FreeName(fileName);
        }
        var result = save(fileName, overwrite);
        await RecentDocuments.Default.RecordAsync(result.Location, OperatingSystem.IsWindows() ? result.FilePath : null);
        return result;
    }

    public static Task ShareFileAsync(string path)
        => Share.Default.RequestAsync(new ShareFileRequest { Title = "Документ", File = new ShareFile(path) });

    public static Task<bool> OpenFileAsync(string path)
        => Launcher.Default.OpenAsync(new OpenFileRequest("Документ", new ReadOnlyFile(path)));

    public static Task RevealFileInExplorerAsync(string path)
    {
#if WINDOWS
        var fullPath = Path.GetFullPath(path);
        var folderPath = Path.GetDirectoryName(fullPath);

        if (File.Exists(fullPath) && !fullPath.Contains('"', StringComparison.Ordinal))
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                "explorer.exe", $"/select,\"{fullPath}\"") { UseShellExecute = true });
        }
        else if (!string.IsNullOrWhiteSpace(folderPath) && Directory.Exists(folderPath) && !folderPath.Contains('"', StringComparison.Ordinal))
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                "explorer.exe", $"\"{folderPath}\"") { UseShellExecute = true });
        }
#endif
        return Task.CompletedTask;
    }

    public static async Task AfterSavePackageAsync(SaveResult result)
    {
        var action = SettingsService.AfterSave;

        if (OperatingSystem.IsWindows())
        {
            if (action == AfterSaveAction.Nothing)
                return;

            if (action == AfterSaveAction.Ask)
            {
                var choice = await Dialogs.ChoiceAsync(
                    "Пакет .zip сохранён",
                    result.Location,
                    DialogKind.Success,
                    new DialogButton("Показать в проводнике", DialogButtonStyle.Primary),
                    new DialogButton("Закрыть"));

                if (choice != 0)
                    return;
            }

            try
            {
                await RevealFileInExplorerAsync(result.FilePath);
            }
            catch (Exception ex)
            {
                await Dialogs.AlertAsync("Не удалось открыть проводник", ex.Message, DialogKind.Danger);
            }
            return;
        }

        if (action == AfterSaveAction.Ask)
        {
            var choice = await Dialogs.ChoiceAsync(
                "Пакет .zip сохранён",
                result.Location,
                DialogKind.Success,
                new DialogButton("Поделиться", DialogButtonStyle.Primary),
                new DialogButton("Открыть"),
                new DialogButton("Закрыть"));
            action = choice switch
            {
                0 => AfterSaveAction.Share,
                1 => AfterSaveAction.Open,
                _ => AfterSaveAction.Nothing
            };
        }

        switch (action)
        {
            case AfterSaveAction.Share: await ShareFileAsync(result.FilePath); break;
            case AfterSaveAction.Open: await OpenFileAsync(result.FilePath); break;
        }
    }

    public static async Task AfterSaveAsync(SaveResult result)
    {
        var action = SettingsService.AfterSave;
        if (action == AfterSaveAction.Ask) {
            var choice = await Dialogs.ChoiceAsync(
                "Документ сохранён", result.Location, DialogKind.Success,
                new DialogButton("Открыть", DialogButtonStyle.Primary),
                new DialogButton("Поделиться"),
                new DialogButton("Закрыть"));
            action = choice switch { 0 => AfterSaveAction.Open, 1 => AfterSaveAction.Share, _ => AfterSaveAction.Nothing };
        }
        switch (action) {
            case AfterSaveAction.Open: await OpenFileAsync(result.FilePath); break;
            case AfterSaveAction.Share: await ShareFileAsync(result.FilePath); break;
        }
    }
}

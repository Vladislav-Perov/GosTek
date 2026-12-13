/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Каталог шаблонов, отслеживание хеш-сигнатуры изменений директории и группировка
 * СОДЕРЖИМОЕ: TemplateCatalog
 * ЗАВИСИМОСТИ: GosTek.Models.TemplateDef, GosTek.SettingsService
 * ==============================================================================
 */
namespace GosTek.Models;

/// <summary>
/// Каталог включает локальные DOCX из настроенной папки и ссылки на бланки госорганов.
/// Имя файла: «Категория_Название.docx» (подробнее в TemplateEngine).
/// </summary>
public static class TemplateCatalog
{
    public const string NoCategory = "Прочее";

    static TemplateCatalog()
    {
        SettingsService.Changed += Refresh;
    }

    private static Dictionary<string, TemplateDef> _defs = new();
    private static TemplateDef? _officialExtract;

    public static TemplateItem[] Items { get; private set; } = Array.Empty<TemplateItem>();

    public static string[] Categories =>
        Items.Select(i => i.Category).Distinct().OrderBy(c => c, StringComparer.CurrentCultureIgnoreCase).ToArray();

    /// <summary>Заново просканировать папку шаблонов (вызывается при открытии экранов).</summary>
    public static void Refresh()
    {
        var defs = TemplateEngine.Scan(SettingsService.TemplatesFolder);
        _defs = defs.ToDictionary(d => d.Id);
        Items = defs.Select(d =>
        {
            string modifiedText = ".docx";
            try
            {
                if (!string.IsNullOrEmpty(d.FilePath) && File.Exists(d.FilePath))
                {
                    var dt = File.GetLastWriteTime(d.FilePath);
                    var now = DateTime.Now;
                    if (dt.Date == now.Date)
                        modifiedText = $"Изменен сегодня, {dt:HH:mm} • .docx";
                    else if (dt.Date == now.Date.AddDays(-1))
                        modifiedText = "Изменен вчера • .docx";
                    else
                        modifiedText = $"Изменен {dt:dd.MM.yyyy} • .docx";
                }
            }
            catch
            {
                modifiedText = ".docx";
            }

            string fieldsText = d.Fields.Length == 0 ? "Без полей" : $"Полей: {d.Fields.Length}";
            string subtitle = string.IsNullOrWhiteSpace(d.Category) || d.Category == NoCategory
                ? (d.Fields.Length == 0 ? "Без полей для заполнения" : $"Полей для заполнения: {d.Fields.Length}")
                : $"{d.Category} • {fieldsText}";

            return new TemplateItem(
                d.Id,
                d.Title.Replace('_', ' '),
                subtitle,
                d.Category,
                modifiedText);
        }).Concat(OfficialForms.Items).ToArray();
    }

    /// <summary>
    /// Быстрый «отпечаток» папки шаблонов (имена, размеры, даты). Если он изменился,
    /// в папку добавили, удалили или заменили файл. Работает и на Windows, и на Android.
    /// </summary>
    public static string FolderSignature()
    {
        try {
            var folder = SettingsService.TemplatesFolder;
            if (!Directory.Exists(folder))
                return "";

            var sb = new System.Text.StringBuilder();
            foreach (var file in Directory.EnumerateFiles(folder, "*.docx", SearchOption.AllDirectories).OrderBy(f => f)) {
                if (Path.GetFileName(file).StartsWith("~$"))
                    continue;
                var info = new FileInfo(file);
                sb.Append(file).Append('|').Append(info.Length).Append('|').Append(info.LastWriteTimeUtc.Ticks).Append(';');
            }
            return sb.ToString();
        } catch {
            return "";
        }
    }

    /// <summary>null, если такого шаблона больше нет (файл удалили или переименовали).</summary>
    public static TemplateDef? Find(string? id)
    {
        if (id is null)
            return null;
        if (id == OfficialForms.ExtractId)
            return _officialExtract;
        if (_defs.Count == 0)
            Refresh();
        return _defs.TryGetValue(id, out var d) ? d : null;
    }

    public static async Task PrepareOfficialExtractAsync(TemplateItem item)
    {
        var folder = Path.Combine(FileSystem.CacheDirectory, "OfficialForms");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, OfficialForms.ExtractAsset);
        var temporary = Path.Combine(folder, $".{Guid.NewGuid():N}.tmp");

        try
        {
            using (var source = await FileSystem.OpenAppPackageFileAsync(OfficialForms.ExtractAsset))
            using (var target = File.Create(temporary))
                await source.CopyToAsync(target);

            File.Move(temporary, path, overwrite: true);
            var form = await Task.Run(() => TemplateEngine.Scan(folder).SingleOrDefault(d => d.FilePath == path));
            if (form is null || form.Fields.Length == 0)
                throw new InvalidDataException("Поля официального бланка не найдены.");

            _officialExtract = form with { Id = item.Id, Title = item.Title, Category = item.Category };
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>Значение по умолчанию: сегодняшняя дата для полей вида [Дата-00.00.0000] или {{Date}}.</summary>
    public static string? DefaultFor(TemplateField f)
    {
        var l = f.Label.ToLowerInvariant();
        if ((l.Contains("дата") || l.Contains("date"))
           && (string.IsNullOrWhiteSpace(f.Placeholder)
               || System.Text.RegularExpressions.Regex.IsMatch(f.Placeholder, @"^[0-9дмгДМГ]{2}\.[0-9дмгДМГ]{2}\.[0-9дмгДМГ]{4}$")
               || f.Placeholder.Contains("00.00.0000")
               || f.Placeholder.Contains("дд.мм.гггг")
               || f.Placeholder.Contains("dd.mm.yyyy")))
        {
            return DateTime.Today.ToString("dd.MM.yyyy");
        }
        return null;
    }

    public static string FromProfile(ProfileSource source, ProfileData p) => source switch {
        ProfileSource.FullName => p.FullName,
        ProfileSource.ShortName => ShortName(p.FullName),
        ProfileSource.Passport => p.Passport,
        ProfileSource.Address => p.Address,
        ProfileSource.OrgName => p.OrgName,
        ProfileSource.Unp => p.Unp,
        ProfileSource.Phone => p.Phone,
        ProfileSource.Account => p.Account,
        _ => "",
    };

    // «Иванов Иван Иванович» -> «Иванов И. И.»
    public static string ShortName(string full)
    {
        var parts = full.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return "";

        var result = parts[0];
        for (int i = 1; i < parts.Length && i < 3; i++)
            result += $" {char.ToUpper(parts[i][0])}.";

        return result;
    }
}

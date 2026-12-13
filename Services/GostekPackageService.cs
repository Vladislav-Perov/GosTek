/*
 * ==============================================================================
 * НАЗНАНИЕ: Безопасный пакетный экспорт и импорт шаблонов DOCX и правил ГОСТ (.zip)
 * СОДЕРЖИМОЕ: GostekPackageService, PackageConflictMode, GostekPackageSummary, GostekPackageImportResult
 * ЗАВИСИМОСТИ: System.IO.Compression, System.Text.Json, DocumentFormat.OpenXml, GosTek.Models
 * ==============================================================================
 */
using System.IO.Compression;
using System.Text.Json;
using DocumentFormat.OpenXml.Packaging;
using GosTek.Models;

namespace GosTek.Services;

public enum PackageConflictMode
{
    Skip,
    Overwrite,
    KeepBoth
}

public sealed record GostekPackageTemplateManifest(string RelativePath, string Category, string Title);

public sealed record GostekPackageRuleManifest(string FileName, string Id, string Title);

public sealed record GostekPackageManifest(
    int FormatVersion,
    string PackageName,
    DateTime CreatedAtUtc,
    List<GostekPackageTemplateManifest> Templates,
    List<GostekPackageRuleManifest> Rules);

public sealed record GostekPackageSummary(
    string PackageName,
    int TemplateCount,
    int RuleCount,
    IReadOnlyList<string> TemplateTitles,
    IReadOnlyList<string> RuleTitles,
    int ConflictingTemplatesCount,
    int ConflictingRulesCount)
{
    public int TotalConflicts => ConflictingTemplatesCount + ConflictingRulesCount;
}

public sealed record GostekPackageImportResult(
    string PackageName,
    int ImportedTemplates,
    int SkippedTemplates,
    int ImportedRules,
    int SkippedRules);

/// <summary>
/// Упаковывает и безопасно распаковывает наборы шаблонов (.docx) и правил ГОСТ (.json) в один ZIP-пакет (.zip).
/// </summary>
public static class GostekPackageService
{
    public const string Extension = ".zip";
    public const int MaxEntries = 200;
    public const long MaxUncompressedBytes = 50L * 1024 * 1024;
    public const long MaxCompressedBytes = 50L * 1024 * 1024;
    public const double MaxCompressionRatio = 100.0;

    public static bool IsPackageExtension(string? fileName)
        => string.Equals(Path.GetExtension(fileName ?? ""), Extension, StringComparison.OrdinalIgnoreCase);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static readonly HashSet<string> ProtectedRuleIds = new(StringComparer.OrdinalIgnoreCase)
    {
        RuleSets.MasterRuleId,
        "universal",
        "study_bgtu",
        "applications",
        "contracts"
    };

    public static async Task ExportPackageAsync(
        string outputPath,
        string packageName,
        IReadOnlyList<TemplateDef> templates,
        IReadOnlyList<RuleSet> rules)
    {
        if ((templates is null || templates.Count == 0) && (rules is null || rules.Count == 0))
            throw new InvalidOperationException("Выберите хотя бы один шаблон или правило ГОСТ для пакета.");

        var cleanPackageName = string.IsNullOrWhiteSpace(packageName) ? "Пакет GosTek" : packageName.Trim();
        var fullOutput = Path.GetFullPath(outputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullOutput)!);
        var temporary = Path.Combine(Path.GetDirectoryName(fullOutput)!, $".zip-pkg-{Guid.NewGuid():N}.tmp");

        try
        {
            await Task.Run(() =>
            {
                using (var fs = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var archive = new ZipArchive(fs, ZipArchiveMode.Create, leaveOpen: false))
                {
                    var manifestTemplates = new List<GostekPackageTemplateManifest>();
                    var manifestRules = new List<GostekPackageRuleManifest>();
                    var usedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    foreach (var template in templates ?? Array.Empty<TemplateDef>())
                    {
                        if (string.IsNullOrWhiteSpace(template.FilePath) || !File.Exists(template.FilePath))
                            continue;

                        var safeCategory = SanitizeSegment(template.Category, TemplateCatalog.NoCategory);
                        var safeFileName = SanitizeFileName(Path.GetFileName(template.FilePath), "Шаблон.docx");
                        if (!safeFileName.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
                            safeFileName += ".docx";

                        var relativePath = $"{safeCategory}/{safeFileName}";
                        int suffix = 2;
                        while (!usedPaths.Add("templates/" + relativePath))
                        {
                            var stem = Path.GetFileNameWithoutExtension(safeFileName);
                            relativePath = $"{safeCategory}/{stem} ({suffix++}).docx";
                        }

                        var entry = archive.CreateEntry("templates/" + relativePath, CompressionLevel.Optimal);
                        using (var entryStream = entry.Open())
                        using (var source = new FileStream(template.FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        {
                            source.CopyTo(entryStream);
                        }

                        manifestTemplates.Add(new GostekPackageTemplateManifest(relativePath, template.Category, template.Title));
                    }

                    foreach (var rule in rules ?? Array.Empty<RuleSet>())
                    {
                        var dto = rule.ToDto();
                        var baseId = SanitizeSegment(string.IsNullOrWhiteSpace(dto.Id) ? dto.Title : dto.Id, "rule");
                        var ruleFileName = $"{baseId}.json";
                        int suffix = 2;
                        while (!usedPaths.Add("rules/" + ruleFileName))
                            ruleFileName = $"{baseId}_{suffix++}.json";

                        var entry = archive.CreateEntry("rules/" + ruleFileName, CompressionLevel.Optimal);
                        using (var entryStream = entry.Open())
                        {
                            JsonSerializer.Serialize(entryStream, dto, JsonOptions);
                        }

                        manifestRules.Add(new GostekPackageRuleManifest(ruleFileName, dto.Id, dto.Title));
                    }

                    if (manifestTemplates.Count == 0 && manifestRules.Count == 0)
                        throw new InvalidOperationException("Не удалось добавить в пакет ни одного доступного шаблона или правила.");

                    var manifest = new GostekPackageManifest(
                        FormatVersion: 1,
                        PackageName: cleanPackageName,
                        CreatedAtUtc: DateTime.UtcNow,
                        Templates: manifestTemplates,
                        Rules: manifestRules);

                    var manifestEntry = archive.CreateEntry("manifest.json", CompressionLevel.Optimal);
                    using var manifestStream = manifestEntry.Open();
                    JsonSerializer.Serialize(manifestStream, manifest, JsonOptions);
                }

                File.Move(temporary, fullOutput, overwrite: true);
            }).ConfigureAwait(false);
        }
        finally
        {
            try { File.Delete(temporary); } catch { }
        }
    }

    public static GostekPackageSummary InspectPackage(
        Stream packageStream,
        string templatesFolder,
        ICustomRulesService rulesService)
    {
        using var buffer = BufferAndValidateArchiveStream(packageStream);
        using var archive = new ZipArchive(buffer, ZipArchiveMode.Read, leaveOpen: true);

        var entries = ValidateArchiveEntries(archive);
        var manifest = ReadManifest(entries.ManifestEntry);

        var existingCustomRules = rulesService.GetCustomRules();
        var templateTitles = new List<string>();
        var ruleTitles = new List<string>();
        int conflictingTemplates = 0;
        int conflictingRules = 0;

        foreach (var entry in entries.TemplateEntries)
        {
            var rel = NormalizeTemplateRelativePath(entry.FullName);
            var target = Path.Combine(templatesFolder, rel.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(target))
                conflictingTemplates++;

            var title = manifest?.Templates.FirstOrDefault(t =>
                string.Equals(t.RelativePath.Replace('\\', '/'), rel, StringComparison.OrdinalIgnoreCase))?.Title
                ?? Path.GetFileNameWithoutExtension(rel);
            templateTitles.Add(title);
        }

        foreach (var entry in entries.RuleEntries)
        {
            var dto = ReadRuleDto(entry);
            var normalizedTitle = NormalizeImportedRuleTitle(dto);
            ruleTitles.Add(normalizedTitle);

            if (HasRuleConflict(dto.Id, normalizedTitle, existingCustomRules))
                conflictingRules++;
        }

        if (templateTitles.Count == 0 && ruleTitles.Count == 0)
            throw new InvalidDataException("Пакет не содержит шаблонов или правил ГОСТ.");

        var pkgName = !string.IsNullOrWhiteSpace(manifest?.PackageName)
            ? manifest!.PackageName
            : "Пакет GosTek";

        return new GostekPackageSummary(
            PackageName: pkgName,
            TemplateCount: templateTitles.Count,
            RuleCount: ruleTitles.Count,
            TemplateTitles: templateTitles,
            RuleTitles: ruleTitles,
            ConflictingTemplatesCount: conflictingTemplates,
            ConflictingRulesCount: conflictingRules);
    }

    private static readonly SemaphoreSlim ImportLock = new(1, 1);

    public static async Task<GostekPackageImportResult> ImportPackageAsync(
        Stream packageStream,
        string templatesFolder,
        ICustomRulesService rulesService,
        PackageConflictMode conflictMode)
    {
        await ImportLock.WaitAsync().ConfigureAwait(false);
        try
        {
            return await ImportCoreAsync(packageStream, templatesFolder, rulesService, conflictMode).ConfigureAwait(false);
        }
        finally
        {
            ImportLock.Release();
        }
    }

    private static async Task<GostekPackageImportResult> ImportCoreAsync(
        Stream packageStream, string templatesFolder, ICustomRulesService rulesService, PackageConflictMode conflictMode)
    {
        using var buffer = BufferAndValidateArchiveStream(packageStream);
        using var archive = new ZipArchive(buffer, ZipArchiveMode.Read, leaveOpen: true);
        var entries = ValidateArchiveEntries(archive);
        var manifest = ReadManifest(entries.ManifestEntry);

        if (entries.TemplateEntries.Count == 0 && entries.RuleEntries.Count == 0)
            throw new InvalidDataException("Пакет не содержит шаблонов или правил ГОСТ.");

        await rulesService.LoadRulesAsync().ConfigureAwait(false);
        Directory.CreateDirectory(templatesFolder);

        var stagingDir = Path.Combine(Path.GetTempPath(), $"zip_pkg_stage_{Guid.NewGuid():N}");
        Directory.CreateDirectory(stagingDir);
        var undo = new Stack<Func<Task>>();
        bool keepBackup = false;

        try
        {
            var stagedTemplates = new List<(string StagedPath, string RelativePath)>();
            var stagedRules = new List<CustomRuleDto>();

            // 1. Сначала полностью распаковываем и проверяем все файлы во временную папку
            foreach (var entry in entries.TemplateEntries)
            {
                var rel = NormalizeTemplateRelativePath(entry.FullName);
                var stagedPath = Path.Combine(stagingDir, rel.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(stagedPath)!);

                using (var input = entry.Open())
                using (var output = new FileStream(stagedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    await CopyBoundedAsync(input, output, MaxUncompressedBytes).ConfigureAwait(false);
                }

                // Проверка целостности DOCX
                using (var doc = WordprocessingDocument.Open(stagedPath, false))
                {
                    if (doc.MainDocumentPart?.Document?.Body is null)
                        throw new InvalidDataException($"Файл «{rel}» не является корректным документом Word.");
                }

                stagedTemplates.Add((stagedPath, rel));
            }

            foreach (var entry in entries.RuleEntries)
            {
                stagedRules.Add(ReadRuleDto(entry));
            }

            // 2. Переносим шаблоны с учётом политики конфликтов
            int importedTemplates = 0;
            int skippedTemplates = 0;
            var fullRoot = Path.GetFullPath(templatesFolder);

            foreach (var (stagedPath, rel) in stagedTemplates)
            {
                var targetPath = Path.GetFullPath(Path.Combine(fullRoot, rel.Replace('/', Path.DirectorySeparatorChar)));
                if (!targetPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Обнаружен недопустимый путь файла в пакете.");

                Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);

                if (File.Exists(targetPath))
                {
                    if (conflictMode == PackageConflictMode.Skip)
                    {
                        skippedTemplates++;
                        continue;
                    }
                    if (conflictMode == PackageConflictMode.KeepBoth)
                    {
                        targetPath = GetFreeTemplatePath(targetPath);
                    }
                }

                var backup = File.Exists(targetPath) && conflictMode == PackageConflictMode.Overwrite
                    ? Path.Combine(stagingDir, Guid.NewGuid().ToString("N") + ".bak")
                    : null;
                if (backup is not null)
                    File.Copy(targetPath, backup);
                File.Move(stagedPath, targetPath, overwrite: backup is not null);
                undo.Push(() =>
                {
                    if (backup is null)
                        File.Delete(targetPath);
                    else
                        File.Copy(backup, targetPath, overwrite: true);
                    return Task.CompletedTask;
                });
                importedTemplates++;
            }

            // 3. Импортируем правила ГОСТ
            int importedRules = 0;
            int skippedRules = 0;

            foreach (var dto in stagedRules)
            {
                var existingCustom = rulesService.GetCustomRules();
                var title = NormalizeImportedRuleTitle(dto);
                var targetId = ProtectedRuleIds.Contains(dto.Id) || string.IsNullOrWhiteSpace(dto.Id)
                    ? GenerateRuleId()
                    : dto.Id.Trim();

                var collision = FindRuleConflict(targetId, title, existingCustom);
                if (collision is not null)
                {
                    if (conflictMode == PackageConflictMode.Skip)
                    {
                        skippedRules++;
                        continue;
                    }

                    if (conflictMode == PackageConflictMode.Overwrite)
                    {
                        targetId = collision.Id;
                    }
                    else
                    {
                        targetId = GenerateRuleId();
                        title = GetFreeRuleTitle(title, existingCustom);
                    }
                }

                var ruleToSave = RuleSet.FromDto(dto) with
                {
                    Id = targetId,
                    Title = title,
                    IsCustom = true,
                    IsBuiltIn = false
                };

                var previous = existingCustom.FirstOrDefault(r => r.Id.Equals(targetId, StringComparison.OrdinalIgnoreCase));
                if (!await rulesService.SaveRuleAsync(ruleToSave).ConfigureAwait(false))
                    throw new IOException("Не удалось записать правило оформления. Импорт отменён.");
                undo.Push(async () =>
                {
                    bool restored = previous is null
                        ? await rulesService.DeleteRuleAsync(targetId).ConfigureAwait(false)
                        : await rulesService.SaveRuleAsync(previous).ConfigureAwait(false);
                    if (!restored) throw new IOException("Не удалось восстановить правила.");
                });
                importedRules++;
            }

            var pkgName = !string.IsNullOrWhiteSpace(manifest?.PackageName)
                ? manifest!.PackageName
                : "Пакет GosTek";

            return new GostekPackageImportResult(
                PackageName: pkgName,
                ImportedTemplates: importedTemplates,
                SkippedTemplates: skippedTemplates,
                ImportedRules: importedRules,
                SkippedRules: skippedRules);
        }
        catch (Exception failure)
        {
            while (undo.TryPop(out var restore))
            {
                try { await restore().ConfigureAwait(false); }
                catch (Exception) { keepBackup = true; }
            }
            if (keepBackup)
                throw new IOException($"Импорт прерван. Часть изменений не удалось отменить. Проверьте шаблоны и правила. Папка восстановления: {stagingDir}", failure);
            throw;
        }
        finally
        {
            if (!keepBackup)
            {
                try { Directory.Delete(stagingDir, recursive: true); }
                catch (IOException) { System.Diagnostics.Debug.WriteLine("Не удалось очистить временные файлы импорта."); }
                catch (UnauthorizedAccessException) { System.Diagnostics.Debug.WriteLine("Нет доступа к временным файлам импорта."); }
            }
        }
    }

    private sealed record ArchiveEntries(
        ZipArchiveEntry? ManifestEntry,
        List<ZipArchiveEntry> TemplateEntries,
        List<ZipArchiveEntry> RuleEntries);

    private static MemoryStream BufferAndValidateArchiveStream(Stream source)
    {
        if (source is null)
            throw new ArgumentNullException(nameof(source));

        var ms = new MemoryStream();
        byte[] buffer = new byte[81920];
        long totalRead = 0;
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            totalRead += read;
            if (totalRead > MaxCompressedBytes)
                throw new InvalidDataException("Размер пакета превышает допустимый лимит (50 МБ).");
            ms.Write(buffer, 0, read);
        }

        ms.Position = 0;
        return ms;
    }

    private static ArchiveEntries ValidateArchiveEntries(ZipArchive archive)
    {
        if (archive.Entries.Count > MaxEntries)
            throw new InvalidDataException("Пакет содержит слишком много файлов.");

        long totalUncompressed = 0;
        ZipArchiveEntry? manifestEntry = null;
        var templateEntries = new List<ZipArchiveEntry>();
        var ruleEntries = new List<ZipArchiveEntry>();

        foreach (var entry in archive.Entries)
        {
            var normalized = entry.FullName.Replace('\\', '/');
            if (normalized.EndsWith("/", StringComparison.Ordinal) ||
                normalized.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase))
                continue;

            ValidateSafeRelativePath(normalized);

            if (entry.Length < 0)
                throw new InvalidDataException("Пакет повреждён.");

            totalUncompressed += entry.Length;
            if (totalUncompressed > MaxUncompressedBytes)
                throw new InvalidDataException("Размер содержимого пакета превышает 50 МБ.");

            if (entry.Length > 1024)
            {
                if (entry.CompressedLength <= 0 || ((double)entry.Length / entry.CompressedLength) > MaxCompressionRatio)
                    throw new InvalidDataException("Обнаружена подозрительная степень сжатия в пакете.");
            }

            if (normalized.Equals("manifest.json", StringComparison.OrdinalIgnoreCase))
            {
                manifestEntry = entry;
            }
            else if (normalized.StartsWith("rules/", StringComparison.OrdinalIgnoreCase))
            {
                if (!normalized.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Недопустимый файл правил в пакете: {normalized}");
                ruleEntries.Add(entry);
            }
            else if (normalized.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
            {
                var fileName = Path.GetFileName(normalized);
                if (fileName.StartsWith("~$", StringComparison.Ordinal))
                    continue;
                templateEntries.Add(entry);
            }
            else if (normalized.StartsWith("templates/", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Недопустимый файл шаблона в пакете: {normalized}");
            }
            else
            {
                throw new InvalidDataException($"Архив содержит посторонний файл: {normalized}");
            }
        }

        return new ArchiveEntries(manifestEntry, templateEntries, ruleEntries);
    }

    private static void ValidateSafeRelativePath(string normalized)
    {
        if (string.IsNullOrWhiteSpace(normalized) ||
            normalized.StartsWith("/", StringComparison.Ordinal) ||
            normalized.Contains(':', StringComparison.Ordinal) ||
            normalized.Contains('\0', StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Небезопасный путь в архиве: {normalized}");
        }

        var segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
            throw new InvalidDataException("Пустой путь в архиве.");

        var invalidChars = Path.GetInvalidFileNameChars();
        foreach (var seg in segments)
        {
            if (seg is "." or ".." || seg.IndexOfAny(invalidChars) >= 0)
                throw new InvalidDataException($"Небезопасный путь в архиве: {normalized}");
        }
    }

    private static string NormalizeTemplateRelativePath(string fullName)
    {
        var normalized = fullName.Replace('\\', '/');
        if (normalized.StartsWith("templates/", StringComparison.OrdinalIgnoreCase))
            return normalized["templates/".Length..];

        // Обычный ZIP-архив без папки templates/: если файл в корне и без разделителя категории в имени,
        // кладём его в категорию «Мои шаблоны».
        if (!normalized.Contains('/'))
        {
            var stem = Path.GetFileNameWithoutExtension(normalized);
            if (!stem.Contains('_') && !stem.Contains(" - ", StringComparison.Ordinal))
                return $"{TemplateImport.Category}/{normalized}";
        }

        return normalized;
    }

    private static GostekPackageManifest? ReadManifest(ZipArchiveEntry? entry)
    {
        if (entry is null)
            return null;

        using var stream = entry.Open();
        return JsonSerializer.Deserialize<GostekPackageManifest>(stream, JsonOptions);
    }

    private static CustomRuleDto ReadRuleDto(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        var dto = JsonSerializer.Deserialize<CustomRuleDto>(stream, JsonOptions);
        if (dto is null || string.IsNullOrWhiteSpace(dto.Title))
            throw new InvalidDataException($"Некорректный файл правила ГОСТ: {entry.FullName}");
        return dto;
    }

    private static string NormalizeImportedRuleTitle(CustomRuleDto dto)
    {
        var title = dto.Title.Trim();
        if (ProtectedRuleIds.Contains(dto.Id) &&
            title.Equals(RuleSets.MasterRule.Title, StringComparison.OrdinalIgnoreCase))
        {
            return $"{title} (импорт)";
        }
        return title;
    }

    private static bool HasRuleConflict(string id, string title, IReadOnlyList<RuleSet> existingCustom)
        => FindRuleConflict(id, title, existingCustom) is not null;

    private static RuleSet? FindRuleConflict(string id, string title, IReadOnlyList<RuleSet> existingCustom)
        => existingCustom.FirstOrDefault(r =>
            (!string.IsNullOrWhiteSpace(id) && r.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) ||
            r.Title.Equals(title, StringComparison.OrdinalIgnoreCase));

    private static string GetFreeTemplatePath(string path)
    {
        var dir = Path.GetDirectoryName(path)!;
        var stem = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (int i = 2; i < 1000; i++)
        {
            var candidate = Path.Combine(dir, $"{stem} ({i}){ext}");
            if (!File.Exists(candidate))
                return candidate;
        }
        return Path.Combine(dir, $"{stem}_{Guid.NewGuid():N}{ext}");
    }

    private static string GetFreeRuleTitle(string title, IReadOnlyList<RuleSet> existingCustom)
    {
        for (int i = 2; i < 1000; i++)
        {
            var candidate = $"{title} ({i})";
            if (!existingCustom.Any(r => r.Title.Equals(candidate, StringComparison.OrdinalIgnoreCase)))
                return candidate;
        }
        return $"{title} ({DateTime.Now:HHmmss})";
    }

    private static string GenerateRuleId() => Guid.NewGuid().ToString("N")[..8];

    private static string SanitizeSegment(string? input, string fallback)
    {
        var value = (input ?? "").Trim();
        foreach (var c in Path.GetInvalidFileNameChars())
            value = value.Replace(c, '_');
        value = value.Replace("..", "_").Trim('.', ' ');
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }

    private static string SanitizeFileName(string? input, string fallback)
    {
        var value = Path.GetFileName((input ?? "").Trim());
        foreach (var c in Path.GetInvalidFileNameChars())
            value = value.Replace(c, '_');
        value = value.Replace("..", "_").Trim();
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }

    private static async Task CopyBoundedAsync(Stream input, Stream output, long limitBytes)
    {
        byte[] buf = new byte[81920];
        long total = 0;
        int read;
        while ((read = await input.ReadAsync(buf).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (total > limitBytes)
                throw new InvalidDataException("Файл в пакете превышает допустимый размер.");
            await output.WriteAsync(buf.AsMemory(0, read)).ConfigureAwait(false);
        }
    }
}

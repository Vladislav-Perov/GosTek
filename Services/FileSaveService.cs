/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Кроссплатформенное сохранение документов (Word, PDF) на Windows и Android MediaStore
 * СОДЕРЖИМОЕ: FileSaveService, SaveResult
 * ЗАВИСИМОСТИ: GosTek.Models, GosTek.Services.PdfExportService, Android MediaStore / WinRT
 * ==============================================================================
 */
using GosTek.Models;

#if ANDROID
using Android.Content;
using Android.Provider;
#endif

namespace GosTek;

/// <summary>
/// Результат сохранения.
/// Location — что показать пользователю («Документы/GosTek/Файл.docx» или путь на ПК).
/// FilePath — файл, который можно открыть или отправить (на Android это копия в кэше).
/// </summary>
public sealed record SaveResult(string Location, string FilePath);

/// <summary>
/// Куда и как сохраняется готовый документ.
/// ПК: выбранная в настройках папка (по умолчанию Документы\GosTek).
/// Android: публичная папка Документы/GosTek через MediaStore (Android 10+, разрешения не нужны).
/// </summary>
public static class FileSaveService
{
    private const string AndroidFolder = "Документы/GosTek";

    internal static void WriteCompleteFile(string path, bool overwrite, Action<string> write)
    {
        var destination = Path.GetFullPath(path);
        var temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".gostek-{Guid.NewGuid():N}.tmp");
        try
        {
            write(temporary);
            File.Move(temporary, destination, overwrite);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Debug.WriteLine($"[FileSaveService] {ex.Message}");
            }
        }
    }

#if ANDROID
    private const string RelativePath = "Documents/GosTek/";
    private const string CacheExportsFolder = "GosTekExports";
    private const string DocxMime = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
    private const string PdfMime = "application/pdf";
    private const string TextMime = "text/plain";
    private const string PackageMime = "application/zip";
#endif
    internal static bool SupportsOverwrite => !OperatingSystem.IsAndroid();

    /// <summary>Где окажется файл: для строки в настройках и сообщений.</summary>
    public static string LocationHint =>
#if ANDROID
        AndroidFolder;
#else
        SettingsService.SaveFolder;
#endif

    /// <summary>Есть ли уже файл с таким именем (с расширением) в папке сохранения.</summary>
    public static bool Exists(string fileName)
    {
#if ANDROID
        return FindAndroid(fileName) is not null;
#else
        return File.Exists(Path.Combine(ResolveFolder(), fileName));
#endif
    }

    /// <summary>Свободное имя: «Файл.docx» → «Файл (1).docx», «Файл (2).docx» и так далее.</summary>
    public static string FreeName(string fileName)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);

        for (int i = 1; i < 1000; i++) {
            var candidate = $"{stem} ({i}){ext}";
            if (!Exists(candidate))
                return candidate;
        }

        return $"{stem}_{DateTime.Now:HHmmss}{ext}";
    }

    /// <summary>Собирает .docx и сохраняет. overwrite = true: заменить существующий файл.</summary>
    public static SaveResult Save(TemplateDef template, IReadOnlyDictionary<string, string> values,
                                  string fileName, bool overwrite, DocumentFormatting? formatting = null)
    {
#if ANDROID
        return SaveAndroidFile(fileName, DocxMime, temporary => TemplateEngine.FillTo(template, values, temporary, formatting));
#else
        var path = Path.Combine(ResolveFolder(), fileName);
        TemplateEngine.FillTo(template, values, path, formatting, overwrite);
        return new SaveResult(path, path);
#endif
    }

    /// <summary>Собирает PDF и сохраняет. overwrite = true: заменить существующий файл.</summary>
    public static SaveResult SavePdf(TemplateDef template, IReadOnlyDictionary<string, string> values,
                                     string fileName, bool overwrite, DocumentFormatting? formatting = null)
    {
#if ANDROID
        return SaveAndroidFile(fileName, PdfMime, temporary => Services.PdfExportService.GeneratePdf(template, values, temporary, formatting));
#else
        var path = Path.Combine(ResolveFolder(), fileName);
        Services.PdfExportService.GeneratePdf(template, values, path, formatting, overwrite);
        return new SaveResult(path, path);
#endif
    }

    /// <summary>
    /// Сохраняет уже готовый файл (например, исправленную копию с экрана «Проверка») по тем же правилам,
    /// что и Save: ПК — в папку из настроек, Android — в Документы/GosTek.
    /// </summary>
    public static SaveResult SaveCopy(string sourcePath, string fileName, bool overwrite)
    {
#if ANDROID
        var ext = Path.GetExtension(fileName);
        var mimeType = ext.Equals(".pdf", StringComparison.OrdinalIgnoreCase) ? PdfMime
            : ext.Equals(".txt", StringComparison.OrdinalIgnoreCase) ? TextMime
            : ext.Equals(".zip", StringComparison.OrdinalIgnoreCase) ? PackageMime
            : DocxMime;
        return SaveAndroidFile(fileName, mimeType, temporary => File.Copy(sourcePath, temporary));
#else
        var path = Path.Combine(ResolveFolder(), fileName);
        if (string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Выберите другое имя для копии.");
        WriteCompleteFile(path, overwrite, temporary => File.Copy(sourcePath, temporary));
        return new SaveResult(path, path);
#endif
    }

    public static Func<string>? CacheDirectoryResolver { get; set; }

    public static string CacheDirectory
    {
        get
        {
            if (CacheDirectoryResolver != null)
                return CacheDirectoryResolver();

            try
            {
                return FileSystem.CacheDirectory;
            }
            catch
            {
                return Path.Combine(Path.GetTempPath(), "GosTek_Cache");
            }
        }
    }

    /// <summary>Удаляет временные файлы (.docx, .pdf, .jpg, .jpeg, .png, .bmp, .tmp) из кэша приложения. Возвращает, сколько удалено.</summary>
    public static int ClearTemp()
    {
        int count = 0;

        try {
            var cacheDir = CacheDirectory;
            if (!Directory.Exists(cacheDir))
                return 0;

            foreach (var pattern in new[] { "*.docx", "*.pdf", "*.jpg", "*.jpeg", "*.png", "*.bmp", "*.tmp" }) {
                foreach (var file in Directory.EnumerateFiles(cacheDir, pattern)) {
                    try {
                        File.Delete(file);
                        count++;
                    } catch (Exception ex) {
                        // Файл занят (например, открыт в другой программе), пропускаем
                        System.Diagnostics.Debug.WriteLine("Ошибка: " + ex.Message);
                    }
                }
            }
#if ANDROID
            var exportsFolder = Path.Combine(cacheDir, CacheExportsFolder);
            if (Directory.Exists(exportsFolder))
            {
                foreach (var folder in Directory.EnumerateDirectories(exportsFolder))
                {
                    if (Guid.TryParseExact(Path.GetFileName(folder), "N", out _))
                        count += CleanExportFolder(folder);
                }
            }
#endif
        } catch (Exception ex) {
            // Кэш недоступен: удалять нечего
            System.Diagnostics.Debug.WriteLine("Ошибка: " + ex.Message);
        }

        return count;
    }

#if !ANDROID
    // Папка из настроек; если создать её нельзя (диск отключён, нет прав), берём папку по умолчанию
    private static string ResolveFolder()
    {
        var folder = SettingsService.SaveFolder;

        try {
            Directory.CreateDirectory(folder);
            return folder;
        } catch {
            var fallback = SettingsService.DefaultFolder;
            Directory.CreateDirectory(fallback);
            return fallback;
        }
    }
#endif

#if ANDROID
    private static int CleanExportFolder(string folder)
    {
        int count = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                File.Delete(file);
                count++;
            }
            Directory.Delete(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"[FileSaveService] {ex.Message}");
        }
        return count;
    }

    // Ищем наш файл в Документы/GosTek. Без разрешений Android показывает приложению только его собственные файлы
    private static Android.Net.Uri? FindAndroid(string fileName)
    {
        var resolver = Platform.AppContext.ContentResolver;
        var collection = MediaStore.Files.GetContentUri("external");
        if (resolver is null || collection is null)
            return null;

        using var cursor = resolver.Query(
            collection,
            new[] { "_id" },
            "relative_path=? AND _display_name=?",
            new[] { RelativePath, fileName },
            null);

        if (cursor is not null && cursor.MoveToFirst())
            return ContentUris.WithAppendedId(collection, cursor.GetLong(0));

        return null;
    }

    // MediaStore не заменяет содержимое существующего документа атомарно.
    // Сохраняем новую запись и открываем к ней доступ только после полной записи.
    private static SaveResult SaveAndroidFile(string fileName, string mimeType, Action<string> write)
    {
        var resolver = Platform.AppContext.ContentResolver
            ?? throw new InvalidOperationException("Хранилище устройства недоступно.");
        var collection = MediaStore.Files.GetContentUri("external")
            ?? throw new InvalidOperationException("Хранилище устройства недоступно.");

        if (Exists(fileName))
            fileName = FreeName(fileName);
        var folder = Path.Combine(CacheDirectory, CacheExportsFolder, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var temp = Path.Combine(folder, fileName);
        Android.Net.Uri? target = null;
        try
        {
            write(temp);

            using var info = new ContentValues();
            info.Put("_display_name", fileName);
            info.Put("mime_type", mimeType);
            info.Put("relative_path", RelativePath);
            info.Put("is_pending", 1);
            target = resolver.Insert(collection, info)
                ?? throw new InvalidOperationException("Не удалось создать файл в папке «Документы».");

            using (var output = resolver.OpenOutputStream(target, "w")
                ?? throw new InvalidOperationException("Не удалось открыть файл для записи."))
            using (var input = File.OpenRead(temp))
                input.CopyTo(output);

            using var cursor = resolver.Query(target, new[] { "_display_name" }, null, null, null);
            if (cursor is not null && cursor.MoveToFirst() && cursor.GetString(0) is { Length: > 0 } actualName)
            {
                var renamed = Path.Combine(folder, Path.GetFileName(actualName));
                if (temp != renamed)
                {
                    File.Move(temp, renamed);
                    temp = renamed;
                    fileName = Path.GetFileName(actualName);
                }
            }

            using var done = new ContentValues();
            done.Put("is_pending", 0);
            if (resolver.Update(target, done, null, null) != 1)
                throw new IOException("Не удалось завершить сохранение.");
            return new SaveResult($"{AndroidFolder}/{fileName}", temp);
        }
        catch
        {
            if (target is not null)
            {
                try { resolver.Delete(target, null, null); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[FileSaveService] {ex.Message}"); }
            }
            CleanExportFolder(folder);
            throw;
        }
    }
#endif
}

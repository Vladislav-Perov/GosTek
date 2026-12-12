using System.Diagnostics;
using GosTek.Models;

namespace GosTek.Services;

public sealed record ImportedCheckDocument(string Path, long Size, DocumentInfo Info, List<CheckIssue> Issues);

public static class CheckDocumentImport
{
    private const int DiskFull = unchecked((int)0x80070070);
    private const int HandleDiskFull = unchecked((int)0x80070027);

    public static async Task<ImportedCheckDocument> LoadAsync(
        string cacheDirectory, Func<Task<Stream>> openReadAsync, RuleSet rules)
    {
        var path = Path.Combine(cacheDirectory, $"check_{Guid.NewGuid():N}.docx");
        try
        {
            await using (var input = await openReadAsync())
            await using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                bufferSize: 81920, useAsync: true))
            {
                await input.CopyToAsync(output);
            }

            return await Task.Run(() =>
            {
                var (issues, info) = DocumentChecker.CheckWithInfo(path, rules);
                return new ImportedCheckDocument(path, new FileInfo(path).Length, info, issues);
            });
        }
        catch (IOException ex) when (ex.HResult is DiskFull or HandleDiskFull)
        {
            DeleteWorkingCopy(path);
            var location = OperatingSystem.IsWindows()
                ? $"на диске {Path.GetPathRoot(path)?.TrimEnd(Path.DirectorySeparatorChar)}"
                : "в хранилище приложения";
            throw new IOException(
                $"Недостаточно места {location} для рабочей копии. Освободите место и повторите проверку.", ex);
        }
        catch
        {
            DeleteWorkingCopy(path);
            throw;
        }
    }

    public static void DeleteWorkingCopy(string? path)
    {
        if (path is null)
            return;

        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"[CheckDocumentImport] {ex}");
        }
    }
}

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GosTek.Services;

internal sealed record RecentDocument(string Name, DateTimeOffset SavedAt, string? FilePath = null)
{
    [JsonIgnore]
    public string LocalTime => SavedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm");

    [JsonIgnore]
    public string? OpenPath => SupportedPath(FilePath);

    [JsonIgnore]
    public bool CanOpen => OpenPath is not null;

    internal static string? SupportedPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            return null;

        return Path.GetExtension(path).ToUpperInvariant() is ".DOCX" or ".PDF" or ".TXT" ? path : null;
    }
}

[JsonSerializable(typeof(RecentDocument[]))]
internal partial class RecentDocumentJson : JsonSerializerContext { }

internal sealed class RecentDocuments(ISecureStorageProvider storage)
{
    internal static RecentDocuments Default { get; } = new(MauiSecureStorageProvider.Instance);
    private const string Key = "recent_documents_v1";
    private const int Limit = 5;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public Task<RecentDocument[]> LoadAsync() => ReadOrUpdateAsync(null);

    public Task RecordAsync(string location, string? filePath = null)
    {
        string name = Path.GetFileName(location);
        return string.IsNullOrWhiteSpace(name)
            ? Task.CompletedTask
            : ReadOrUpdateAsync(new RecentDocument(name, DateTimeOffset.UtcNow, RecentDocument.SupportedPath(filePath)));
    }

    private async Task<RecentDocument[]> ReadOrUpdateAsync(RecentDocument? saved)
    {
        await _gate.WaitAsync();
        try
        {
            var json = await storage.GetAsync(Key);
            var type = RecentDocumentJson.Default.RecentDocumentArray;
            RecentDocument[] items;
            try
            {
                items = json is null ? [] : JsonSerializer.Deserialize(json, type) ?? [];
            }
            catch (JsonException)
            {
                // Только ошибка разбора допускает замену истории при следующем экспорте.
                items = [];
            }
            var recent = items.Where(item => !string.IsNullOrWhiteSpace(item?.Name));
            if (saved is null)
                return recent.Take(Limit).ToArray();

            var updated = recent.Where(item => !Matches(item, saved)).Prepend(saved).Take(Limit).ToArray();
            await storage.SetAsync(Key, JsonSerializer.Serialize(updated, type));
            return updated;
        }
        catch (Exception ex)
        {
            // Сбой истории не должен превращать успешный экспорт в ошибку.
            System.Diagnostics.Trace.TraceWarning("RecentDocuments: {0}", ex.GetType().Name);
            return [];
        }
        finally { _gate.Release(); }
    }

    private static bool Matches(RecentDocument item, RecentDocument saved) =>
        item.OpenPath is { } itemPath && saved.OpenPath is { } savedPath
            ? string.Equals(itemPath, savedPath, StringComparison.OrdinalIgnoreCase)
            : item.OpenPath is null && string.Equals(item.Name, saved.Name, StringComparison.OrdinalIgnoreCase);

    public async Task ClearAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (!storage.Remove(Key) && await storage.GetAsync(Key) is not null)
                throw new IOException("Не удалось очистить список недавних документов.");
        }
        finally { _gate.Release(); }
    }
}

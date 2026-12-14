using System.Text.Json;
using System.Text.Json.Serialization;

namespace GosTek.Services;

internal sealed record RecentDocument(string Name, DateTimeOffset SavedAt)
{
    public string LocalTime => SavedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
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

    public Task RecordAsync(string location) => ReadOrUpdateAsync(Path.GetFileName(location));

    private async Task<RecentDocument[]> ReadOrUpdateAsync(string? savedName)
    {
        await _gate.WaitAsync();
        try
        {
            var json = await storage.GetAsync(Key);
            var type = RecentDocumentJson.Default.RecentDocumentArray;
            RecentDocument[] items = json is null ? [] : JsonSerializer.Deserialize(json, type) ?? [];
            var recent = items.Where(item => !string.IsNullOrWhiteSpace(item?.Name)
                && !string.Equals(item.Name, savedName, StringComparison.OrdinalIgnoreCase));
            if (savedName is null)
                return recent.Take(Limit).ToArray();

            var updated = recent.Prepend(new(savedName, DateTimeOffset.UtcNow)).Take(Limit).ToArray();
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

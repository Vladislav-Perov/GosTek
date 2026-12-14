using System.Text.Json;
using System.Text.Json.Serialization;

namespace GosTek.Models;

internal sealed record FormSnapshot(string Id, Dictionary<string, string> Fields, DateTimeOffset? EditedAt = null);

[JsonSerializable(typeof(List<FormSnapshot>))]
internal partial class DraftJsonContext : JsonSerializerContext { }

// Изменения принимает UI-поток. Запись получает только отдельный снимок полей.
public sealed class DraftRecovery(Func<Task<string?>> read, Func<string?, Task> write)
{
    private readonly List<FormSnapshot> _forms = [];
    private readonly SemaphoreSlim _writer = new(1, 1);
    private Task? _loading;
    private long _version;
    private long _savedVersion;
    private readonly HashSet<string> _edited = [];
    private bool _unreadable;

    public bool HasDrafts => _forms.Count != 0;
    public string? LatestId => _forms.LastOrDefault()?.Id;
    public IEnumerable<string> RecentIds => _forms.AsEnumerable().Reverse().Select(form => form.Id);
    // Старые черновики используют идентификатор шаблона без суффикса.
    public static string NewId(string templateId) => $"{templateId}~{Guid.NewGuid():N}";
    public static string TemplateFor(string id) =>
        id.Length > 33 && id[^33] == '~' && Guid.TryParseExact(id[^32..], "N", out _)
            ? id[..^33] : id;
    public DateTimeOffset? EditedAt(string id) => _forms.Find(form => form.Id == id)?.EditedAt;
    public bool Contains(string id) => _forms.Exists(form => form.Id == id);
    public bool HasSessionChanges => _edited.Count != 0;
    public event Action? StorageFailed;

    public Task LoadAsync() => _loading ??= LoadCoreAsync();

    private async Task LoadCoreAsync()
    {
        try
        {
            var json = await read();
            if (json is null)
                return;
            var forms = JsonSerializer.Deserialize(json, DraftJsonContext.Default.ListFormSnapshot)
                ?? throw new JsonException();
            var ids = new HashSet<string>();
            foreach (var form in forms)
                if (form is null || string.IsNullOrWhiteSpace(form.Id) || !ids.Add(form.Id)
                    || form.Fields is null || form.Fields.Values.Any(value => value is null))
                    throw new JsonException();
            _forms.AddRange(forms);
        }
        catch (Exception)
        {
            // До явной очистки не затираем данные, которые не удалось расшифровать.
            _unreadable = true;
            StorageFailed?.Invoke();
        }
    }

    public Dictionary<string, string>? Restore(string id)
    {
        var match = _forms.Find(form => form.Id == id);
        return match is null ? null : new(match.Fields);
    }

    public void Edit(string id, Dictionary<string, string> fields)
    {
        _forms.RemoveAll(form => form.Id == id);
        _forms.Add(new(id, new(fields), DateTimeOffset.UtcNow));
        _edited.Add(id);
        _ = SaveAfterPauseAsync(++_version);
    }

    private async Task SaveAfterPauseAsync(long version)
    {
        await Task.Delay(450);
        if (version == _version)
            await FlushAsync();
    }

    public async Task<bool> ExportedAsync(string id, Dictionary<string, string> exported)
    {
        var form = _forms.Find(item => item.Id == id);
        if (form is null || form.Fields.Count != exported.Count ||
            form.Fields.Any(pair => !exported.TryGetValue(pair.Key, out var value) || pair.Value != value))
            return true;

        _forms.Remove(form);
        _edited.Remove(id);
        _version++;
        return await FlushAsync();
    }

    public async Task<bool> ClearAsync()
    {
        await LoadAsync();
        _forms.Clear();
        _edited.Clear();
        _unreadable = false;
        _version++;
        return await FlushAsync();
    }

    public async Task<bool> FlushAsync()
    {
        await LoadAsync();
        await _writer.WaitAsync();
        try
        {
            if (_unreadable)
                return false;
            while (_savedVersion != _version)
            {
                var version = _version;
                var json = HasDrafts ? JsonSerializer.Serialize(_forms, DraftJsonContext.Default.ListFormSnapshot) : null;
                await write(json);
                _savedVersion = version;
            }
            return true;
        }
        catch (Exception)
        {
            StorageFailed?.Invoke();
            return false;
        }
        finally
        {
            _writer.Release();
        }
    }
}

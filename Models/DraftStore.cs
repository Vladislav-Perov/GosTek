namespace GosTek.Models;

/// <summary>
/// Рабочие значения доступны на UI-потоке. Для восстановления сохраняются
/// только формы, в которых пользователь редактировал поля.
/// </summary>
public static class DraftStore
{
    private static readonly Dictionary<string, Dictionary<string, string>> Data = new();
    private const string Key = "form_drafts_v1";
    public static DraftRecovery Recovery { get; } = new(
        () => SecureStorage.Default.GetAsync(Key),
        async json =>
        {
            if (json is not null)
                await SecureStorage.Default.SetAsync(Key, json);
            else if (!SecureStorage.Default.Remove(Key) && await SecureStorage.Default.GetAsync(Key) is not null)
                throw new IOException("Не удалось удалить черновики.");
        });
    private static string? _active;
    public static string? LatestTemplateId => Recovery.LatestId ?? _active;

    /// <summary>Распознанный текст из сканера для переноса в шаблон документа.</summary>
    public static string? PendingOcrText { get; set; }

    public static Dictionary<string, string> For(string templateId)
    {
        if (!Data.TryGetValue(templateId, out var draft))
            Data[templateId] = draft = Recovery.Restore(templateId) ?? new();

        return draft;
    }

    public static void MarkActive(string templateId) => _active = templateId;

    public static void MarkEdited(string templateId, Dictionary<string, string> fields)
    {
        if (!Data.TryGetValue(templateId, out var current) || !ReferenceEquals(current, fields))
            return;
        MarkActive(templateId);
        Recovery.Edit(templateId, fields);
    }

    /// <summary>Забыть все введённые значения (кнопка «Удалить все данные»).</summary>
    public static async Task ClearAsync()
    {
        Data.Clear();
        _active = null;
        PendingOcrText = null;
        if (!await Recovery.ClearAsync())
            throw new IOException("Не удалось удалить защищённую копию черновиков. Повторите очистку.");
    }
}

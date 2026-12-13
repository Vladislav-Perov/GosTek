/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Защищенное хранение персональных данных профиля, кастомных полей и принятых флагов в SecureStorage
 * СОДЕРЖИМОЕ: ProfileData, ProfileStorage, ProfileLoadStatus
 * ЗАВИСИМОСТИ: Microsoft.Maui.Storage.SecureStorage, Microsoft.Maui.Storage.Preferences, GosTek.Views.ProfileRules
 * ==============================================================================
 */
using System.Text.Json;
using Microsoft.Maui.Storage;

namespace GosTek;

public record ProfileData(
    string FullName = "",
    string OrgName = "",
    string Unp = "",
    string Address = "",
    string Phone = "",
    string Passport = "",
    string Account = "",
    Dictionary<string, string>? CustomFields = null,
    List<string>? AcceptedFields = null)
{
    public Dictionary<string, string> CustomFields { get; init; } =
        CustomFields != null
            ? new Dictionary<string, string>(CustomFields, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public List<string> AcceptedFields { get; init; } =
        AcceptedFields != null ? new List<string>(AcceptedFields) : new List<string>();
}

/// <summary>Запись одного локального профиля (идентификатор, отображаемое название, реквизиты).</summary>
public sealed record ProfileEntry(string Id, string Name, ProfileData Data);

/// <summary>Итог чтения профиля: нет данных — это не то же самое, что не удалось прочитать.</summary>
public enum ProfileLoadStatus { Ok, Empty, Failed }

/// <summary>Абстракция защищённого key-value хранилища для тестируемости ProfileStorage.</summary>
public interface ISecureStorageProvider
{
    Task<string?> GetAsync(string key);
    Task SetAsync(string key, string value);
    bool Remove(string key);
}

internal sealed class MauiSecureStorageProvider : ISecureStorageProvider
{
    public static readonly MauiSecureStorageProvider Instance = new();
    public Task<string?> GetAsync(string key) => SecureStorage.Default.GetAsync(key);
    public Task SetAsync(string key, string value) => SecureStorage.Default.SetAsync(key, value);
    public bool Remove(string key) => SecureStorage.Default.Remove(key);
}

/// <summary>
/// Хранение одного или нескольких профилей только на устройстве (без паролей и аккаунтов).
/// Данные лежат в SecureStorage (Android Keystore / Windows DPAPI) в зашифрованном виде.
/// Поддерживает миграцию со старого ключа user_profile_v1 и принятые ошибки валидации для каждого профиля.
/// </summary>
public static class ProfileStorage
{
    private const string LegacyKey = "user_profile_v1";
    private const string IndexKey = "user_profiles_index_v2";
    private const string ItemKeyPrefix = "user_profile_item_";
    private const string DefaultProfileId = "default";
    private const string DefaultProfileName = "Основной";

    private sealed record ProfileIndexItem(string Id, string Name);
    private sealed record ProfileStoreIndex(string ActiveProfileId, List<ProfileIndexItem> Profiles);

    private static readonly SemaphoreSlim StoreLock = new(1, 1);
    private static readonly HashSet<string> KnownProfileIds = new(StringComparer.Ordinal) { DefaultProfileId };
    private static ISecureStorageProvider _provider = MauiSecureStorageProvider.Instance;

    public static ISecureStorageProvider Provider
    {
        get => _provider;
        set
        {
            _provider = value ?? MauiSecureStorageProvider.Instance;
            KnownProfileIds.Clear();
            KnownProfileIds.Add(DefaultProfileId);
        }
    }

    /// <summary>Вызывается при создании, переименовании, удалении или переключении активного профиля.</summary>
    public static event Action? ActiveProfileChanged;

    private static string ItemKey(string id) => ItemKeyPrefix + id;

    private static ProfileData EmptyData() =>
        new(CustomFields: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));

    private static ProfileData NormalizeData(ProfileData data)
    {
        var custom = data.CustomFields is not null
            ? new Dictionary<string, string>(data.CustomFields, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var accepted = data.AcceptedFields != null ? new List<string>(data.AcceptedFields) : new List<string>();
        return data with { CustomFields = custom, AcceptedFields = accepted };
    }

    private static bool MigrateLegacyAcceptedPreferences(ProfileData data, out ProfileData updated)
    {
        updated = data;
        if (data.AcceptedFields.Count != 0)
            return false;

        var accepted = new List<string>();
        bool migrated = false;
        try
        {
            foreach (GosTek.Views.ProfileField pf in Enum.GetValues<GosTek.Views.ProfileField>())
            {
                string oldKey = "accepted_" + pf;
                if (GosTek.Views.ProfileRules.Prefs.ContainsKey(oldKey) && GosTek.Views.ProfileRules.Prefs.Get(oldKey, false))
                {
                    accepted.Add(pf.ToString());
                    migrated = true;
                }
            }
        }
        catch
        {
            // В unit-тестах без MAUI Preferences просто пропускаем миграцию старых флагов.
        }

        if (migrated)
            updated = data with { AcceptedFields = accepted };

        return migrated;
    }

    private static void ClearMigratedPreferences(ProfileData data)
    {
        foreach (var field in data.AcceptedFields)
        {
            try { GosTek.Views.ProfileRules.Prefs.Remove("accepted_" + field); }
            catch (Exception) { System.Diagnostics.Debug.WriteLine("Не удалось очистить старую настройку профиля."); }
        }
    }

    private static async Task<(ProfileStoreIndex? Index, ProfileLoadStatus Status)> ReadIndexAsync()
    {
        string? rawIndex;
        try
        {
            rawIndex = await Provider.GetAsync(IndexKey).ConfigureAwait(false);
        }
        catch
        {
            return (null, ProfileLoadStatus.Failed);
        }

        if (!string.IsNullOrEmpty(rawIndex))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<ProfileStoreIndex>(rawIndex);
                if (parsed is null || parsed.Profiles is null || parsed.Profiles.Count == 0 ||
                    parsed.Profiles.Any(p => p is null || string.IsNullOrWhiteSpace(p.Id)) ||
                    parsed.Profiles.Select(p => p.Id).Distinct().Count() != parsed.Profiles.Count)
                    return (null, ProfileLoadStatus.Failed);

                foreach (var item in parsed.Profiles)
                    KnownProfileIds.Add(item.Id);

                return (parsed, ProfileLoadStatus.Ok);
            }
            catch (JsonException)
            {
                return (null, ProfileLoadStatus.Failed);
            }
        }

        // Проверяем старый одиночный ключ user_profile_v1
        string? legacyJson;
        try
        {
            legacyJson = await Provider.GetAsync(LegacyKey).ConfigureAwait(false);
        }
        catch
        {
            return (null, ProfileLoadStatus.Failed);
        }

        if (string.IsNullOrEmpty(legacyJson))
            return (null, ProfileLoadStatus.Empty);

        try
        {
            var legacyData = JsonSerializer.Deserialize<ProfileData>(legacyJson);
            if (legacyData is null)
                return (null, ProfileLoadStatus.Failed);

            var normalized = NormalizeData(legacyData);
            var moved = MigrateLegacyAcceptedPreferences(normalized, out normalized);

            var migratedIndex = new ProfileStoreIndex(
                DefaultProfileId,
                new List<ProfileIndexItem> { new(DefaultProfileId, DefaultProfileName) });

            await Provider.SetAsync(ItemKey(DefaultProfileId), JsonSerializer.Serialize(normalized)).ConfigureAwait(false);
            await Provider.SetAsync(IndexKey, JsonSerializer.Serialize(migratedIndex)).ConfigureAwait(false);
            if (moved) ClearMigratedPreferences(normalized);
            Provider.Remove(LegacyKey);
            KnownProfileIds.Add(DefaultProfileId);

            return (migratedIndex, ProfileLoadStatus.Ok);
        }
        catch (Exception)
        {
            return (null, ProfileLoadStatus.Failed);
        }
    }

    private static async Task<(ProfileData Data, ProfileLoadStatus Status)> ReadProfileItemAsync(string id)
    {
        string? json;
        try
        {
            json = await Provider.GetAsync(ItemKey(id)).ConfigureAwait(false);
        }
        catch
        {
            return (EmptyData(), ProfileLoadStatus.Failed);
        }

        if (string.IsNullOrEmpty(json))
            return (EmptyData(), ProfileLoadStatus.Empty);

        try
        {
            var data = JsonSerializer.Deserialize<ProfileData>(json);
            if (data is null)
                return (EmptyData(), ProfileLoadStatus.Failed);

            var normalized = NormalizeData(data);
            if (id == DefaultProfileId && MigrateLegacyAcceptedPreferences(normalized, out normalized))
            {
                await Provider.SetAsync(ItemKey(id), JsonSerializer.Serialize(normalized)).ConfigureAwait(false);
                ClearMigratedPreferences(normalized);
            }

            return (normalized, ProfileLoadStatus.Ok);
        }
        catch (Exception)
        {
            return (EmptyData(), ProfileLoadStatus.Failed);
        }
    }

    /// <summary>Возвращает все сохранённые профили и идентификатор активного профиля.</summary>
    public static async Task<(IReadOnlyList<ProfileEntry> Profiles, string ActiveId, ProfileLoadStatus Status)> LoadAllAsync()
    {
        await StoreLock.WaitAsync().ConfigureAwait(false);
        try
        {
            var (index, indexStatus) = await ReadIndexAsync().ConfigureAwait(false);
            if (indexStatus == ProfileLoadStatus.Failed)
                return (new[] { new ProfileEntry(DefaultProfileId, DefaultProfileName, EmptyData()) }, DefaultProfileId, ProfileLoadStatus.Failed);

            if (index is null)
                return (new[] { new ProfileEntry(DefaultProfileId, DefaultProfileName, EmptyData()) }, DefaultProfileId, ProfileLoadStatus.Empty);

            var list = new List<ProfileEntry>(index.Profiles.Count);
            var overallStatus = ProfileLoadStatus.Ok;
            foreach (var item in index.Profiles)
            {
                var (data, itemStatus) = await ReadProfileItemAsync(item.Id).ConfigureAwait(false);
                if (itemStatus == ProfileLoadStatus.Failed)
                    overallStatus = ProfileLoadStatus.Failed;
                list.Add(new ProfileEntry(item.Id, item.Name, data));
            }

            string activeId = list.Any(p => p.Id == index.ActiveProfileId)
                ? index.ActiveProfileId
                : list[0].Id;

            var activeEntry = list.First(p => p.Id == activeId);
            GosTek.Views.ProfileRules.LoadAccepted(activeEntry.Data.AcceptedFields);

            return (list, activeId, overallStatus);
        }
        finally
        {
            StoreLock.Release();
        }
    }

    /// <summary>Возвращает активный профиль с его названием и статусом чтения.</summary>
    public static async Task<(ProfileEntry Entry, ProfileLoadStatus Status)> LoadActiveEntryAsync()
    {
        var (profiles, activeId, status) = await LoadAllAsync().ConfigureAwait(false);
        var active = profiles.FirstOrDefault(p => p.Id == activeId) ?? profiles[0];
        return (active, status);
    }

    /// <summary>
    /// Читает активный профиль и сообщает, как прошло чтение. Failed: данные есть, но расшифровать
    /// или разобрать их не удалось (повреждены, перенесены с другого устройства).
    /// </summary>
    public static async Task<(ProfileData Data, ProfileLoadStatus Status)> LoadWithStatusAsync()
    {
        var (entry, status) = await LoadActiveEntryAsync().ConfigureAwait(false);
        return (entry.Data, status);
    }

    public static async Task<ProfileData> LoadAsync()
        => (await LoadWithStatusAsync().ConfigureAwait(false)).Data;

    /// <summary>Создаёт новый профиль, делает его активным и сохраняет в SecureStorage.</summary>
    public static async Task<ProfileEntry> CreateProfileAsync(string name, ProfileData? initialData = null)
    {
        var cleanName = string.IsNullOrWhiteSpace(name) ? "Новый профиль" : name.Trim();
        ProfileEntry created;
        await StoreLock.WaitAsync().ConfigureAwait(false);
        try
        {
            var (index, status) = await ReadIndexAsync().ConfigureAwait(false);
            if (status == ProfileLoadStatus.Failed)
                throw new InvalidDataException("Список профилей недоступен. Создание отменено.");
            var items = index?.Profiles.ToList()
                ?? new List<ProfileIndexItem> { new(DefaultProfileId, DefaultProfileName) };

            if (index is null)
                await Provider.SetAsync(ItemKey(DefaultProfileId), JsonSerializer.Serialize(EmptyData())).ConfigureAwait(false);

            string id = "p_" + Guid.NewGuid().ToString("N")[..8];
            var data = NormalizeData(initialData ?? EmptyData());

            items.Add(new ProfileIndexItem(id, cleanName));
            var updatedIndex = new ProfileStoreIndex(id, items);

            await Provider.SetAsync(ItemKey(id), JsonSerializer.Serialize(data)).ConfigureAwait(false);
            try
            {
                await Provider.SetAsync(IndexKey, JsonSerializer.Serialize(updatedIndex)).ConfigureAwait(false);
            }
            catch
            {
                Provider.Remove(ItemKey(id));
                throw;
            }
            KnownProfileIds.Add(id);

            GosTek.Views.ProfileRules.LoadAccepted(data.AcceptedFields);
            created = new ProfileEntry(id, cleanName, data);
        }
        finally
        {
            StoreLock.Release();
        }

        ActiveProfileChanged?.Invoke();
        return created;
    }

    /// <summary>Переименовывает существующий профиль.</summary>
    public static async Task<bool> RenameProfileAsync(string id, string newName)
    {
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(newName))
            return false;

        var cleanName = newName.Trim();
        await StoreLock.WaitAsync().ConfigureAwait(false);
        try
        {
            var (index, status) = await ReadIndexAsync().ConfigureAwait(false);
            if (status == ProfileLoadStatus.Failed)
                return false;

            var items = index?.Profiles.ToList()
                ?? new List<ProfileIndexItem> { new(DefaultProfileId, DefaultProfileName) };
            string activeId = index?.ActiveProfileId ?? DefaultProfileId;

            int targetIdx = items.FindIndex(p => p.Id == id);
            if (targetIdx < 0)
                return false;

            if (index is null)
                await Provider.SetAsync(ItemKey(DefaultProfileId), JsonSerializer.Serialize(EmptyData())).ConfigureAwait(false);

            items[targetIdx] = items[targetIdx] with { Name = cleanName };
            await Provider.SetAsync(IndexKey, JsonSerializer.Serialize(new ProfileStoreIndex(activeId, items))).ConfigureAwait(false);
        }
        finally
        {
            StoreLock.Release();
        }

        ActiveProfileChanged?.Invoke();
        return true;
    }

    /// <summary>Удаляет профиль (если он не последний). При необходимости переключает активный профиль.</summary>
    public static async Task<bool> DeleteProfileAsync(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return false;

        await StoreLock.WaitAsync().ConfigureAwait(false);
        try
        {
            var (index, status) = await ReadIndexAsync().ConfigureAwait(false);
            if (status == ProfileLoadStatus.Failed || index is null || index.Profiles.Count <= 1)
                return false;

            var items = index.Profiles.ToList();
            int removed = items.RemoveAll(p => p.Id == id);
            if (removed == 0 || items.Count == 0)
                return false;


            string nextActive = items.Any(p => p.Id == index.ActiveProfileId)
                ? index.ActiveProfileId
                : items[0].Id;

            await Provider.SetAsync(IndexKey, JsonSerializer.Serialize(new ProfileStoreIndex(nextActive, items))).ConfigureAwait(false);

            try
            {
                if (!Provider.Remove(ItemKey(id)))
                    throw new IOException("Не удалось удалить данные профиля.");
            }
            catch
            {
                await Provider.SetAsync(IndexKey, JsonSerializer.Serialize(index)).ConfigureAwait(false);
                throw;
            }
            KnownProfileIds.Remove(id);

            var (nextData, _) = await ReadProfileItemAsync(nextActive).ConfigureAwait(false);
            GosTek.Views.ProfileRules.LoadAccepted(nextData.AcceptedFields);
        }
        finally
        {
            StoreLock.Release();
        }

        ActiveProfileChanged?.Invoke();
        return true;
    }

    /// <summary>Делает указанный профиль активным.</summary>
    public static async Task<bool> SetActiveProfileAsync(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return false;

        await StoreLock.WaitAsync().ConfigureAwait(false);
        try
        {
            var (index, status) = await ReadIndexAsync().ConfigureAwait(false);
            if (status == ProfileLoadStatus.Failed)
                return false;

            if (index is null)
                return id == DefaultProfileId;

            if (!index.Profiles.Any(p => p.Id == id))
                return false;

            var (data, itemStatus) = await ReadProfileItemAsync(id).ConfigureAwait(false);
            if (itemStatus != ProfileLoadStatus.Ok)
                return false;
            if (index.ActiveProfileId == id)
                return true;

            await Provider.SetAsync(IndexKey, JsonSerializer.Serialize(index with { ActiveProfileId = id })).ConfigureAwait(false);
            GosTek.Views.ProfileRules.LoadAccepted(data.AcceptedFields);
        }
        finally
        {
            StoreLock.Release();
        }

        ActiveProfileChanged?.Invoke();
        return true;
    }

    /// <summary>Удаляет все профили. Работает и для нечитаемого профиля: так его можно «починить».</summary>
    public static void Clear()
    {
        Provider.Remove(LegacyKey);
        Provider.Remove(IndexKey);
        foreach (var id in KnownProfileIds.ToArray())
            Provider.Remove(ItemKey(id));
        KnownProfileIds.Clear();
        KnownProfileIds.Add(DefaultProfileId);
        GosTek.Views.ProfileRules.ForgetAccepted();
    }

    /// <summary>Асинхронно удаляет все профили, включая ещё не загруженные в текущей сессии.</summary>
    public static async Task ClearAsync()
    {
        await StoreLock.WaitAsync().ConfigureAwait(false);
        try
        {
            try
            {
                var rawIndex = await Provider.GetAsync(IndexKey).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(rawIndex))
                {
                    var parsed = JsonSerializer.Deserialize<ProfileStoreIndex>(rawIndex);
                    if (parsed?.Profiles is not null)
                    {
                        foreach (var item in parsed.Profiles)
                            KnownProfileIds.Add(item.Id);
                    }
                }
            }
            catch
            {
                // Даже при битом индексе удаляем известные ключи и сам индекс.
            }

            Clear();
        }
        finally
        {
            StoreLock.Release();
        }

        ActiveProfileChanged?.Invoke();
    }

    /// <summary>Сохраняет реквизиты в текущий активный профиль.</summary>
    public static async Task SaveAsync(ProfileData profile)
    {
        var normalized = NormalizeData(profile);
        await StoreLock.WaitAsync().ConfigureAwait(false);
        try
        {
            var (index, status) = await ReadIndexAsync().ConfigureAwait(false);
            string activeId = DefaultProfileId;

            if (status == ProfileLoadStatus.Failed)
                throw new InvalidDataException("Не удалось прочитать список профилей. Сохранение отменено.");
            if (index is null)
            {
                var newIndex = new ProfileStoreIndex(
                    DefaultProfileId,
                    new List<ProfileIndexItem> { new(DefaultProfileId, DefaultProfileName) });
                await Provider.SetAsync(ItemKey(activeId), JsonSerializer.Serialize(normalized)).ConfigureAwait(false);
                try
                {
                    await Provider.SetAsync(IndexKey, JsonSerializer.Serialize(newIndex)).ConfigureAwait(false);
                }
                catch
                {
                    Provider.Remove(ItemKey(activeId));
                    throw;
                }
            }
            else
            {
                activeId = index.Profiles.Any(p => p.Id == index.ActiveProfileId)
                    ? index.ActiveProfileId
                    : index.Profiles[0].Id;
                await Provider.SetAsync(ItemKey(activeId), JsonSerializer.Serialize(normalized)).ConfigureAwait(false);
            }
            KnownProfileIds.Add(activeId);
        }
        finally
        {
            StoreLock.Release();
        }
    }
}

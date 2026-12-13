using System.Collections.Concurrent;
using System.Text.Json;
using GosTek.Views;
using Xunit;

namespace GosTek.Tests;

[Collection("ProfileStorageSequential")]
public class MultiProfileStorageTests : IDisposable
{
    public void Dispose()
    {
        ProfileRules.LoadAccepted(null);
        ProfileRules.PreferencesProvider = null;
    }

    public MultiProfileStorageTests() => ProfileRules.PreferencesProvider = new FakePreferences();

    private sealed class MemorySecureStorage : ISecureStorageProvider
    {
        public readonly ConcurrentDictionary<string, string> Store = new(StringComparer.Ordinal);
        public Task<string?> GetAsync(string key) => Task.FromResult(Store.TryGetValue(key, out var val) ? val : null);
        public bool FailIndexWrite { get; set; }
        public Task SetAsync(string key, string value)
        {
            if (FailIndexWrite && key == "user_profiles_index_v2") throw new IOException();
            Store[key] = value;
            return Task.CompletedTask;
        }
        public bool Remove(string key) => Store.TryRemove(key, out _);
    }

    [Fact]
    public async Task LegacySingleProfile_MigratesCleanlyToMultiProfileStore()
    {
        var memory = new MemorySecureStorage();
        var legacy = new ProfileData(FullName: "Петров Пётр Петрович", Unp: "191112233");
        memory.Store["user_profile_v1"] = JsonSerializer.Serialize(legacy);

        var previous = ProfileStorage.Provider;
        ProfileStorage.Provider = memory;
        try
        {
            var (profiles, activeId, status) = await ProfileStorage.LoadAllAsync();
            Assert.Equal(ProfileLoadStatus.Ok, status);
            var single = Assert.Single(profiles);
            Assert.Equal(activeId, single.Id);
            Assert.Equal("Основной", single.Name);
            Assert.Equal("Петров Пётр Петрович", single.Data.FullName);
            Assert.False(memory.Store.ContainsKey("user_profile_v1"));
            Assert.Equal(single.Data.FullName, (await ProfileStorage.LoadAsync()).FullName);
            Assert.Equal("191112233", single.Data.Unp);
        }
        finally
        {
            ProfileStorage.Provider = previous;
        }
    }

    [Fact]
    public async Task CreateSwitchRenameDelete_MultiProfileLifecycleWorks()
    {
        var memory = new MemorySecureStorage();
        var previous = ProfileStorage.Provider;
        ProfileStorage.Provider = memory;
        try
        {
            await ProfileStorage.SaveAsync(new ProfileData(FullName: "Гражданин А", AcceptedFields: ["Unp"]));
            var ipEntry = await ProfileStorage.CreateProfileAsync("ИП", new ProfileData(
                FullName: "Гражданин А",
                OrgName: "ИП Гражданин А",
                Unp: "123456789"));

            var (profiles, activeId, status) = await ProfileStorage.LoadAllAsync();
            Assert.Equal(ProfileLoadStatus.Ok, status);
            Assert.Equal(2, profiles.Count);
            Assert.Equal(ipEntry.Id, activeId);
            Assert.Equal("123456789", (await ProfileStorage.LoadAsync()).Unp);
            Assert.DoesNotContain(ProfileField.Unp, ProfileRules.GetAccepted());

            Assert.True(await ProfileStorage.RenameProfileAsync(ipEntry.Id, "ИП Альфа"));
            Assert.Equal("ИП Альфа", (await ProfileStorage.LoadActiveEntryAsync()).Entry.Name);

            // Переключение обратно на первый профиль восстанавливает его принятые ошибки валидации
            Assert.True(await ProfileStorage.SetActiveProfileAsync(profiles[0].Id));
            Assert.Equal("", (await ProfileStorage.LoadAsync()).Unp);
            Assert.Contains(ProfileField.Unp, ProfileRules.GetAccepted());

            // Удаление второго профиля
            Assert.True(await ProfileStorage.DeleteProfileAsync(ipEntry.Id));
            var afterDelete = await ProfileStorage.LoadAllAsync();
            Assert.Single(afterDelete.Profiles);

            // Последний оставшийся профиль удалить нельзя через DeleteProfileAsync
            Assert.False(await ProfileStorage.DeleteProfileAsync(afterDelete.Profiles[0].Id));

            // Очистка удаляет всё
            await ProfileStorage.ClearAsync();
            var cleared = await ProfileStorage.LoadWithStatusAsync();
            Assert.Equal(ProfileLoadStatus.Empty, cleared.Status);
        }
        finally
        {
            ProfileStorage.Provider = previous;
        }
    }

    [Fact]
    public async Task CorruptedIndex_ReturnsFailedWithoutWipingStoredData()
    {
        var memory = new MemorySecureStorage();
        memory.Store["user_profiles_index_v2"] = "{broken-json";

        var previous = ProfileStorage.Provider;
        ProfileStorage.Provider = memory;
        try
        {
            var (_, status) = await ProfileStorage.LoadWithStatusAsync();
            Assert.Equal(ProfileLoadStatus.Failed, status);
            await Assert.ThrowsAsync<InvalidDataException>(() => ProfileStorage.SaveAsync(new ProfileData()));
            await Assert.ThrowsAsync<InvalidDataException>(() => ProfileStorage.CreateProfileAsync("Новый"));
            Assert.Equal("{broken-json", memory.Store["user_profiles_index_v2"]);
        }
        finally
        {
            ProfileStorage.Provider = previous;
        }
    }

    [Fact]
    public async Task IndexWriteFailureDoesNotDeleteProfile()
    {
        var memory = new MemorySecureStorage();
        var previous = ProfileStorage.Provider;
        ProfileStorage.Provider = memory;
        try
        {
            await ProfileStorage.SaveAsync(new ProfileData(FullName: "Первый"));
            var second = await ProfileStorage.CreateProfileAsync("Второй", new ProfileData(FullName: "Второй"));
            memory.FailIndexWrite = true;
            await Assert.ThrowsAsync<IOException>(() => ProfileStorage.DeleteProfileAsync(second.Id));
            var state = await ProfileStorage.LoadAllAsync();
            Assert.Equal(2, state.Profiles.Count);
            Assert.Equal(second.Id, state.ActiveId);
            Assert.Equal("Второй", (await ProfileStorage.LoadAsync()).FullName);
        }
        finally { ProfileStorage.Provider = previous; }
    }

    [Fact]
    public async Task LegacyDataSurvivesFailedMigrationAndCanBeReadAgain()
    {
        var memory = new MemorySecureStorage { FailIndexWrite = true };
        var previous = ProfileStorage.Provider;
        ProfileStorage.Provider = memory;
        try
        {
            memory.Store["user_profile_v1"] = JsonSerializer.Serialize(new ProfileData(FullName: "До обновления"));
            Assert.Equal(ProfileLoadStatus.Failed, (await ProfileStorage.LoadAllAsync()).Status);
            Assert.True(memory.Store.ContainsKey("user_profile_v1"));
            memory.FailIndexWrite = false;
            Assert.Equal("До обновления", (await ProfileStorage.LoadAsync()).FullName);
        }
        finally { ProfileStorage.Provider = previous; }
    }
}

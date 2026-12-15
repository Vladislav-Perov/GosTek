using GosTek.Services;

namespace GosTek.Tests;

public class RecentDocumentsTests
{
    private sealed class Storage : ISecureStorageProvider
    {
        public string? Value;
        public bool FailRead;
        public Task<string?> GetAsync(string key) => FailRead
            ? throw new System.Text.Json.JsonException("Storage read failed")
            : Task.FromResult(Value);
        public Task SetAsync(string key, string value)
        {
            Value = value;
            return Task.CompletedTask;
        }
        public bool Remove(string key) { Value = null; return true; }
    }

    [Fact]
    public async Task RestartPreservesFiveLatestNamesWithoutPaths()
    {
        var storage = new Storage();
        var history = new RecentDocuments(storage);
        for (int i = 1; i <= 6; i++)
            await history.RecordAsync($"private/{i}.docx");
        await history.RecordAsync("private/3.docx");
        var restored = new RecentDocuments(storage);
        var items = await restored.LoadAsync();
        Assert.Equal(["3.docx", "6.docx", "5.docx", "4.docx", "2.docx"], items.Select(x => x.Name));
        Assert.DoesNotContain("private", storage.Value);
        Assert.All(items, item => Assert.NotEqual(default, item.SavedAt));
        await restored.ClearAsync();
        Assert.Empty(await history.LoadAsync());
    }

    [Fact]
    public async Task DamagedHistoryRecoversOnNextExport()
    {
        var storage = new Storage { Value = "{" };
        var history = new RecentDocuments(storage);
        Assert.Empty(await history.LoadAsync());
        Assert.Equal("{", storage.Value);
        await history.RecordAsync("test.pdf");
        Assert.Equal("test.pdf", Assert.Single(await new RecentDocuments(storage).LoadAsync()).Name);
    }

    [Fact]
    public async Task FailedStorageReadNeverOverwritesHistory()
    {
        var storage = new Storage();
        var history = new RecentDocuments(storage);
        await history.RecordAsync("first.pdf");
        storage.FailRead = true;
        await history.RecordAsync("second.pdf");
        storage.FailRead = false;
        Assert.Equal("first.pdf", Assert.Single(await history.LoadAsync()).Name);
    }

    [Fact]
    public async Task MovingOneFileKeepsSameNamedFileAvailableAfterRestart()
    {
        var root = Directory.CreateTempSubdirectory("GosTek-recent-");
        try
        {
            var storage = new Storage();
            var history = new RecentDocuments(storage);
            foreach (var folder in new[] { "first", "second" })
            {
                var path = Path.Combine(root.CreateSubdirectory(folder).FullName, "form.txt");
                await File.WriteAllTextAsync(path, folder);
                await history.RecordAsync(path, path);
            }

            var items = await new RecentDocuments(storage).LoadAsync();
            Assert.Equal(2, items.Length);
            Assert.Equal("second", await File.ReadAllTextAsync(items[0].OpenPath!));
            Assert.Equal("first", await File.ReadAllTextAsync(items[1].OpenPath!));
            File.Move(items[0].OpenPath!, Path.Combine(root.FullName, "moved.txt"));

            var reopened = await new RecentDocuments(storage).LoadAsync();
            Assert.Equal(items[0].OpenPath, reopened[0].OpenPath);
            var warning = await Views.MainPage.TryOpenRecentAsync(reopened[0],
                _ => throw new InvalidOperationException("Missing file must not launch"));
            Assert.Equal("Документ недоступен", warning?.Title);
            Assert.Contains("перемещён", warning?.Message);
            Assert.Null(await Views.MainPage.TryOpenRecentAsync(reopened[1],
                async path => await File.ReadAllTextAsync(path) == "first"));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task NewExportsKeepDistinctLocationsAndUpgradeNameOnlyEntries()
    {
        var storage = new Storage { Value = """[{"Name":"form.docx","SavedAt":"2026-12-14T10:00:00+00:00"}]""" };
        var history = new RecentDocuments(storage);
        Assert.False(Assert.Single(await history.LoadAsync()).CanOpen);

        await history.RecordAsync(@"C:\First\form.docx", @"C:\First\form.docx");
        await history.RecordAsync(@"D:\Second\form.docx", @"D:\Second\form.docx");
        await history.RecordAsync(@"C:\First\form.docx", @"c:\first\form.docx");
        await history.RecordAsync(@"C:\First\package.zip", @"C:\First\package.zip");

        var items = await new RecentDocuments(storage).LoadAsync();
        Assert.Equal([null, @"c:\first\form.docx", @"D:\Second\form.docx"], items.Select(x => x.OpenPath));
        Assert.Equal(["package.zip", "form.docx", "form.docx"], items.Select(x => x.Name));
    }

    [Theory]
    [InlineData("relative.docx")]
    [InlineData(@"C:\Exports\launch.exe")]
    [InlineData("https://example.invalid/document.pdf")]
    public void UnsupportedPathsCannotBeOpened(string path) =>
        Assert.False(new RecentDocument("document.pdf", DateTimeOffset.UtcNow, path).CanOpen);
}

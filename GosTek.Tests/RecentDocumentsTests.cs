using GosTek.Services;

namespace GosTek.Tests;

public class RecentDocumentsTests
{
    private sealed class Storage : ISecureStorageProvider
    {
        public string? Value;
        public Task<string?> GetAsync(string key) => Task.FromResult(Value);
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
    public async Task DamagedHistoryDoesNotBreakExportOrPreventClearing()
    {
        var storage = new Storage { Value = "{" };
        var history = new RecentDocuments(storage);
        await history.RecordAsync("test.pdf");
        Assert.Empty(await history.LoadAsync());
        await history.ClearAsync();
        await history.RecordAsync("test.pdf");
        Assert.Equal("test.pdf", Assert.Single(await history.LoadAsync()).Name);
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

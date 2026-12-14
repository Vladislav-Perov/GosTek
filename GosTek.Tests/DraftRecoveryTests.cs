using GosTek.Models;

namespace GosTek.Tests;

public class DraftRecoveryTests
{
    private string? _stored;

    [Fact]
    public async Task TwoDraftsOfSameTemplateSurviveRestartAndIndependentExport()
    {
        const string template = "учёба~заявление";
        var first = DraftRecovery.NewId(template);
        var second = DraftRecovery.NewId(template);
        Assert.NotEqual(first, second);
        var store = Open();
        await store.LoadAsync();
        store.Edit(first, new() { ["text"] = "Первый" });
        store.Edit(second, new() { ["text"] = "Второй" });
        Assert.True(await store.FlushAsync());
        var reopened = Open();
        await reopened.LoadAsync();
        Assert.Equal(new[] { second, first }, reopened.RecentIds);
        Assert.All(reopened.RecentIds, id => Assert.Equal(template, DraftRecovery.TemplateFor(id)));
        Assert.Equal("Первый", reopened.Restore(first)!["text"]);
        Assert.True(await reopened.ExportedAsync(first, reopened.Restore(first)!));
        var afterExport = Open();
        await afterExport.LoadAsync();
        Assert.Null(afterExport.Restore(first));
        Assert.Equal("Второй", afterExport.Restore(second)!["text"]);
    }

    private DraftRecovery Open() => new(() => Task.FromResult(_stored), json =>
    {
        _stored = json;
        return Task.CompletedTask;
    });

    [Fact]
    public async Task OlderDraftsKeepUnknownTimeUntilEdited()
    {
        _stored = """[{"Id":"old","Fields":{"text":"старый"}}]""";
        var drafts = Open();
        await drafts.LoadAsync();
        Assert.Null(drafts.EditedAt("old"));
        drafts.Edit("new", new() { ["text"] = "новый" });
        var edited = drafts.EditedAt("new");
        Assert.NotNull(edited);
        Assert.True(await drafts.FlushAsync());
        var restored = Open();
        await restored.LoadAsync();
        Assert.Equal(new[] { "new", "old" }, restored.RecentIds);
        Assert.Equal(edited, restored.EditedAt("new"));
        Assert.Null(restored.EditedAt("old"));
        Assert.Equal("старый", restored.Restore("old")!["text"]);
    }

    [Fact]
    public async Task RestartRestoresLatestAndKeepsFormsSeparate()
    {
        var first = Open();
        await first.LoadAsync();
        var fields = new Dictionary<string, string> { ["text"] = "Первая строка\nВторая" };
        first.Edit("a", fields);
        fields["text"] = "";
        first.Edit("b", fields);
        Assert.True(first.HasSessionChanges);
        Assert.True(await first.FlushAsync());

        var next = Open();
        await next.LoadAsync();
        await next.LoadAsync();
        Assert.Equal("b", next.LatestId);
        Assert.False(next.HasSessionChanges);
        Assert.Equal("Первая строка\nВторая", next.Restore("a")!["text"]);
        Assert.Equal("", next.Restore("b")!["text"]);
        Assert.Null(next.Restore("c"));
    }

    [Fact]
    public async Task ExportDoesNotRemoveNewerEditOrAnotherForm()
    {
        var drafts = Open();
        await drafts.LoadAsync();
        drafts.Edit("a", new() { ["x"] = "1" });
        drafts.Edit("b", new() { ["x"] = "2" });
        await drafts.ExportedAsync("b", new() { ["x"] = "1" });
        Assert.Equal("2", drafts.Restore("b")!["x"]);
        await drafts.ExportedAsync("b", new() { ["x"] = "2" });
        Assert.Equal("a", drafts.LatestId);
        Assert.True(drafts.HasSessionChanges);
        await drafts.ExportedAsync("a", new() { ["x"] = "1" });
        Assert.False(drafts.HasSessionChanges);
        Assert.Null(_stored);
    }

    [Theory]
    [InlineData("broken")]
    [InlineData("[null]")]
    [InlineData("[{\"Id\":\"a\",\"Fields\":null}]")]
    public async Task UnreadableCopyIsPreservedUntilExplicitClear(string original)
    {
        _stored = original;
        var drafts = Open();
        var warned = false;
        drafts.StorageFailed += () => warned = true;
        await drafts.LoadAsync();
        Assert.True(warned);
        drafts.Edit("a", new());
        Assert.False(await drafts.FlushAsync());
        Assert.Equal(original, _stored);
        Assert.True(await drafts.ClearAsync());
        Assert.Null(_stored);
    }

    [Fact]
    public async Task RetryAfterWriteFailureKeepsInput()
    {
        var fail = true;
        var drafts = new DraftRecovery(() => Task.FromResult<string?>(null), json =>
        {
            if (fail) throw new IOException();
            _stored = json;
            return Task.CompletedTask;
        });
        await drafts.LoadAsync();
        drafts.Edit("a", new() { ["x"] = "значение" });
        Assert.False(await drafts.FlushAsync());
        Assert.True(drafts.HasSessionChanges);
        fail = false;
        Assert.True(await drafts.FlushAsync());
        var restored = Open();
        await restored.LoadAsync();
        Assert.Equal("значение", restored.Restore("a")!["x"]);
    }

    [Fact]
    public async Task ClearDuringPendingWriteDoesNotResurrectData()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var drafts = new DraftRecovery(() => Task.FromResult<string?>(null), async json =>
        {
            await gate.Task;
            _stored = json;
        });
        await drafts.LoadAsync();
        drafts.Edit("a", new() { ["x"] = "тест" });
        var writing = drafts.FlushAsync();
        var clearing = drafts.ClearAsync();
        gate.SetResult();
        Assert.True(await writing);
        Assert.True(await clearing);
        Assert.Null(_stored);
        Assert.False(drafts.HasDrafts);
    }
}

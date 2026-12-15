/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Главный дашборд приложения со статусом профиля, быстрым доступом и шторкой настроек
 * СОДЕРЖИМОЕ: MainPage
 * ЗАВИСИМОСТИ: GosTek.Views, GosTek.SettingsService, GosTek.FileSaveService, GosTek.Helpers
 * ==============================================================================
 */
using GosTek.Models;
using GosTek.Services;
using GosTek.Views.Controls;

namespace GosTek.Views;

public partial class MainPage : ContentPage, IQueryAttributable
{
    private sealed record DraftEntry(string Id, TemplateItem Item);
    private DraftEntry? _recentDraft;
    private bool _hasRecentDocuments;

    public MainPage()
    {
        InitializeComponent();

    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("openSettings", out var value) && value?.ToString() == "true")
            Dispatcher.Dispatch(async () => await OpenSettingsAsync());
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        RecentSection.IsVisible = false;
        var documents = await RecentDocuments.Default.LoadAsync();
        BindableLayout.SetItemsSource(RecentRows, documents);
        RecentSection.IsVisible = _hasRecentDocuments = documents.Length > 0;
        await DraftStore.Recovery.LoadAsync();
        RefreshDraft();
        await Task.Run(TemplateCatalog.Refresh);
        RefreshDraft();
    }

    private static DraftEntry[] AvailableDrafts()
    {
        var items = TemplateCatalog.Items;
        return DraftStore.Recovery.RecentIds
            .Select(id => items.FirstOrDefault(item => item.Id == DraftRecovery.TemplateFor(id)) is { } item ? new DraftEntry(id, item) : null)
            .OfType<DraftEntry>().ToArray();
    }

    private static string WithEditTime(string title, string id, bool seconds = false) =>
        DraftStore.Recovery.EditedAt(id) is { } edited
            ? $"{title} · {edited.ToLocalTime().ToString(seconds ? "dd.MM.yyyy HH:mm:ss" : "dd.MM.yyyy HH:mm")}" : title;

    private async void OnDraftPickerClicked(object? sender, EventArgs e)
    {
        var drafts = AvailableDrafts();
        if (drafts.Length == 0) { RefreshDraft(); return; }
        int index = await Dialogs.OptionsAsync("Черновики",
            drafts.Select((item, i) => WithEditTime($"{i + 1}. {item.Item.Title}", item.Id, seconds: true)).ToArray());
        if (index >= 0 && index < drafts.Length && DraftStore.Recovery.Contains(drafts[index].Id))
            await TemplatesPage.OpenAsync(drafts[index].Item, drafts[index].Id);
    }

    private void RefreshDraft()
    {
        var drafts = AvailableDrafts();
        DraftPicker.IsVisible = drafts.Length > 1;
        DraftPicker.Text = $"Все черновики ({drafts.Length})";
        _recentDraft = drafts.FirstOrDefault();
        var template = _recentDraft is { } draft ? TemplateCatalog.Find(draft.Item.Id) : null;
        DashboardMascot.Pose = template is not null ? GostikPose.Bookmark
            : _hasRecentDocuments ? GostikPose.Main : GostikPose.Greet;
        if (template is null)
        {
            DashboardStatus.Text = "Новый документ";
            DashboardTitle.Text = "Подготовьте документ по шаблону";
            DashboardHint.Text = "Выберите шаблон и сохраните готовый файл в Word или PDF.";
            DashboardAction.Text = "Создать документ";
            DashboardHelper.IsVisible = false;
            return;
        }

        var values = DraftStore.For(_recentDraft!.Id);
        int remaining = template.Fields.Count(field => !field.IsOptional &&
            (!values.TryGetValue(field.Id, out var value) || string.IsNullOrWhiteSpace(value)));
        DashboardStatus.Text = WithEditTime("Черновик", _recentDraft!.Id);
        DashboardTitle.Text = _recentDraft?.Item.Title ?? template.Title.Replace('_', ' ');
        DashboardHint.Text = remaining == 0 ? "Обязательные поля заполнены" : $"Обязательных полей осталось: {remaining}";
        DashboardAction.Text = "Продолжить";
        DashboardHelper.IsVisible = SettingsService.ShowFieldHelp && remaining > 0;
        DashboardHelper.SetMissingFieldAvailable(remaining > 0);
    }

    private async void OnDashboardActionClicked(object? sender, EventArgs e)
    {
        if (_recentDraft is { } draft)
            await TemplatesPage.OpenAsync(draft.Item, draft.Id);
        else
            await OpenSectionAsync("//TemplatesPage");
    }

    internal static async Task<(string Title, string Message)?> TryOpenRecentAsync(
        RecentDocument document, Func<string, Task<bool>> open)
    {
        if (document.OpenPath is not { } path || !File.Exists(path))
            return ("Документ недоступен", "Файл мог быть удалён или перемещён.");

        if (!await open(path))
            return ("Не удалось открыть документ", "Проверьте, назначено ли приложение для этого типа файлов.");

        return null;
    }

    private async void OnOpenRecentClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { IsEnabled: true, CommandParameter: RecentDocument document } button)
            return;

        button.IsEnabled = false;
        try
        {
            if (await TryOpenRecentAsync(document, ExportService.OpenFileAsync) is { } warning)
                await Dialogs.AlertAsync(warning.Title, warning.Message, DialogKind.Warning);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceWarning("Recent document open: {0}", ex.GetType().Name);
            await Dialogs.AlertAsync("Не удалось открыть документ", "Проверьте доступ к файлу и попробуйте ещё раз.", DialogKind.Warning);
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    private async void OnDashboardHelpRequested(object? sender, EventArgs e)
    {
        if (_recentDraft is not { } draft)
            return;
        await TemplatesPage.OpenAsync(draft.Item, draft.Id);
        if (Shell.Current?.CurrentPage is FieldsPage fields)
            await fields.FocusFirstMissingAsync();
    }

    private async void OnSettingsClicked(object? sender, EventArgs e) => await OpenSettingsAsync();

    private static Task OpenSettingsAsync() =>
        OpenSectionAsync(DeviceInfo.Platform == DevicePlatform.WinUI ? "//SettingsPage" : "AppearanceSettings");

    private async void OnTemplatesClicked(object? sender, EventArgs e) => await OpenSectionAsync("//TemplatesPage");

    private async void OnScanClicked(object? sender, EventArgs e) => await OpenSectionAsync("//ScanPage");

    private async void OnCheckClicked(object? sender, EventArgs e) => await OpenSectionAsync("//CheckPage");

    private static Task OpenSectionAsync(string route)
    {
        HapticHelper.Click();
        return NavigationGuard.NavigateAsync(() => Shell.Current.GoToAsync(route));
    }
}

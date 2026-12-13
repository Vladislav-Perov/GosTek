/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Главный дашборд приложения со статусом профиля, быстрым доступом и шторкой настроек
 * СОДЕРЖИМОЕ: MainPage
 * ЗАВИСИМОСТИ: GosTek.Views, GosTek.SettingsService, GosTek.FileSaveService, GosTek.Helpers
 * ==============================================================================
 */
using GosTek.Models;
using GosTek.Services;

namespace GosTek.Views;

public partial class MainPage : ContentPage, IQueryAttributable
{
    private TemplateItem? _recentDraft;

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
        await DraftStore.Recovery.LoadAsync();
        RefreshDraft();
        await Task.Run(TemplateCatalog.Refresh);
        RefreshDraft();
    }

    private void RefreshDraft()
    {
        _recentDraft = TemplateCatalog.Items.FirstOrDefault(item => item.Id == DraftStore.LatestTemplateId);
        var template = _recentDraft is { } draft ? TemplateCatalog.Find(draft.Id) : null;
        if (template is null)
        {
            bool firstSelection = !TemplatesPage.HasRecentSelection;
            DashboardAvatar.Source = firstSelection ? "list_avatar_welcome.png" : "list_avatar_standard.png";
            DashboardStatus.Text = "Новый документ";
            DashboardTitle.Text = "Подготовьте документ по шаблону";
            DashboardHint.Text = "Выберите шаблон и сохраните готовый файл в Word или PDF.";
            DashboardAction.Text = firstSelection ? "Выбрать шаблон" : "Создать документ";
            DashboardAction.ImageSource = null;
            DashboardHelper.IsVisible = false;
            return;
        }

        var values = DraftStore.For(template.Id);
        DashboardAvatar.Source = "list_avatar_bookmark.png";
        int remaining = template.Fields.Count(field => !field.IsOptional &&
            (!values.TryGetValue(field.Id, out var value) || string.IsNullOrWhiteSpace(value)));
        DashboardStatus.Text = "Текущий черновик";
        DashboardTitle.Text = _recentDraft?.Title ?? template.Title.Replace('_', ' ');
        DashboardHint.Text = remaining == 0 ? "Обязательные поля заполнены" : $"Обязательных полей осталось: {remaining}";
        DashboardAction.Text = "Продолжить";
        DashboardAction.ImageSource = "silhouette_draft_light.png";
        DashboardHelper.IsVisible = SettingsService.ShowFieldHelp && remaining > 0;
        DashboardHelper.SetMissingFieldAvailable(remaining > 0);
    }

    private async void OnDashboardActionClicked(object? sender, EventArgs e)
    {
        if (_recentDraft is { } draft)
            await TemplatesPage.OpenAsync(draft);
        else
            await OpenSectionAsync("//TemplatesPage");
    }

    private async void OnDashboardHelpRequested(object? sender, EventArgs e)
    {
        if (_recentDraft is not { } draft)
            return;
        await TemplatesPage.OpenAsync(draft);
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

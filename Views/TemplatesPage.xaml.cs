/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Каталог шаблонов документов с автообновлением, категоризацией, избранным и поиском с подсветкой
 * СОДЕРЖИМОЕ: TemplatesPage
 * ЗАВИСИМОСТИ: GosTek.Models, GosTek.Services, GosTek.TemplateEngine, GosTek.Views.Controls, GosTek.Helpers
 * ==============================================================================
 */
using GosTek.Helpers;
using GosTek.Models;
using GosTek.Services;
using GosTek.Views.Controls;

namespace GosTek.Views;

public partial class TemplatesPage : ContentPage
{
    private const string RecentKey = "recent_templates";
    private const int RecentMax = 3;

    private const string FavoritesChipTitle = "Избранное";
    private const string RecentChipTitle = "Недавние";
    private bool _isFavoriteFilter;
    private bool _isRecentFilter;

    private string? _category;   // null = «Все» (или режим «Избранное»)
    private string _query = "";

    private IDispatcherTimer? _watchTimer;
    private string _signature = "";
    private bool _isFirstLoad = true;
    private bool _isUpdatingFavorite;
    private CancellationTokenSource? _searchDebounceCts;

    public TemplatesPage()
    {
        InitializeComponent();
        GosTek.Controls.ScrollEdges.Attach(TemplatesRootGrid, ResultsList);

        CategoryChips.SelectionChanged += OnCategoryChanged;

#if WINDOWS
        var drop = new DropGestureRecognizer();
        drop.Drop += OnDropFile;
        TemplatesRootGrid.GestureRecognizers.Add(drop);
#endif
    }

    internal enum ImportOutcome { Cancelled, TemplateAdded, PackageImported }

    internal static async Task<ImportOutcome> ImportWithOutcomeAsync(Button button)
    {
        if (!button.IsEnabled)
            return ImportOutcome.Cancelled;

        button.IsEnabled = false;
        try
        {
            var file = await DocumentPicker.PickFileAsync("Добавить шаблон (.docx) или пакет (.zip)", DocumentPicker.TemplateOrPackageFiles);
            if (file is null)
                return ImportOutcome.Cancelled;

            if (GostekPackageService.IsPackageExtension(file.FileName))
            {
                await using var pkgStream = await file.OpenReadAsync();
                return await PackageExportPage.ImportStreamAsync(pkgStream)
                    ? ImportOutcome.PackageImported
                    : ImportOutcome.Cancelled;
            }

            if (!string.Equals(Path.GetExtension(file.FileName), ".docx", StringComparison.OrdinalIgnoreCase))
            {
                await Dialogs.AlertAsync("Неподдерживаемый формат",
                    "Выберите шаблон Word (.docx) или пакет шаблонов (.zip).",
                    DialogKind.Warning);
                return ImportOutcome.Cancelled;
            }

            await using var source = await file.OpenReadAsync();
            await TemplateImport.SaveAsync(SettingsService.TemplatesFolder, file.FileName, source);
            return ImportOutcome.TemplateAdded;
        }
        catch (InvalidDataException ex)
        {
            await Dialogs.AlertAsync("Проверьте содержимое файла", ex.Message, DialogKind.Warning);
            return ImportOutcome.Cancelled;
        }
        catch (UnauthorizedAccessException)
        {
            await Dialogs.AlertAsync("Нет доступа", "Проверьте права на чтение файла и запись в папку шаблонов.", DialogKind.Warning);
            return ImportOutcome.Cancelled;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            await Dialogs.AlertAsync("Не удалось добавить шаблон",
                "Выберите доступный файл Word (.docx) или пакет (.zip). Проверьте, что в папку шаблонов можно сохранять файлы.",
                DialogKind.Danger);
            return ImportOutcome.Cancelled;
        }
        finally
        {
            button.IsEnabled = true;
        }
    }

    internal static async Task<bool> ImportAsync(Button button)
        => await ImportWithOutcomeAsync(button) != ImportOutcome.Cancelled;

    private async void OnImportClicked(object? sender, EventArgs e)
    {
        if (sender is not Button button)
            return;

        var outcome = await ImportWithOutcomeAsync(button);
        if (outcome == ImportOutcome.Cancelled)
            return;

        _isFavoriteFilter = false;
        _isRecentFilter = false;
        _category = outcome == ImportOutcome.TemplateAdded ? TemplateImport.Category : null;
        SearchEntry.Text = "";
        _query = "";
        await ReloadTemplatesAsync();
    }

    private async void OnPackagesClicked(object? sender, EventArgs e)
    {
        HapticHelper.Click();
        await PackageExportPage.ShowMenuAsync(async () =>
        {
            _isFavoriteFilter = false;
            _isRecentFilter = false;
            _category = null;
            SearchEntry.Text = "";
            _query = "";
            await ReloadTemplatesAsync();
        });
    }

    private async void OnDropFile(object? sender, DropEventArgs e)
    {
        try
        {
            var text = (await e.Data.GetTextAsync())?.Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(text) || !File.Exists(text))
                return;

            if (GostekPackageService.IsPackageExtension(text))
            {
                await using var stream = new FileStream(text, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (await PackageExportPage.ImportStreamAsync(stream))
                {
                    _isFavoriteFilter = false;
                    _isRecentFilter = false;
                    _category = null;
                    await ReloadTemplatesAsync();
                }
            }
            else if (text.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
            {
                await using var stream = new FileStream(text, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                await TemplateImport.SaveAsync(SettingsService.TemplatesFolder, Path.GetFileName(text), stream);
                _isFavoriteFilter = false;
                _isRecentFilter = false;
                _category = TemplateImport.Category;
                await ReloadTemplatesAsync();
                Toast.Show("Шаблон импортирован", "check_ok");
            }
        }
        catch (Exception ex)
        {
            await Dialogs.AlertAsync("Не удалось импортировать файл", ex.Message, DialogKind.Danger);
        }
    }

    private void OnFavoritesChanged()
    {
        ApplyFilter();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _query = SearchEntry.Text?.Trim() ?? string.Empty;
        FavoritesService.Instance.Changed -= OnFavoritesChanged;
        FavoritesService.Instance.Changed += OnFavoritesChanged;
        StartWatching();

        if (_isFirstLoad)
        {
            _isFirstLoad = false;
            CatalogSkeleton.IsVisible = true;
            CatalogSkeleton.StartShimmer();

            // Фоновое сканирование каталога без блокировки UI-потока
            await Task.Run(TemplateCatalog.Refresh);
            _signature = TemplateCatalog.FolderSignature();
            RebuildChips();
            ApplyFilter();

            CatalogSkeleton.StopShimmer();
            CatalogSkeleton.IsVisible = false;
        }
        else
        {
            await ReloadTemplatesAsync();
        }
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _searchDebounceCts?.Cancel();
        FavoritesService.Instance.Changed -= OnFavoritesChanged;
        SettingsOverlay.Dismiss();
        CatalogSkeleton.StopShimmer();
        StopWatching();
    }

    private void ReloadTemplates() => _ = ReloadTemplatesAsync();

    private async Task ReloadTemplatesAsync()
    {
        await Task.Run(TemplateCatalog.Refresh);   // подхватить новые/удалённые файлы в папке шаблонов
        _signature = TemplateCatalog.FolderSignature();
        RebuildChips();
        ApplyFilter();
    }

    // ===== Автообновление: пока страница открыта, следим за папкой шаблонов =====
    private void StartWatching()
    {
        _watchTimer ??= Dispatcher.CreateTimer();
        _watchTimer.Interval = TimeSpan.FromSeconds(3.0);
        _watchTimer.Tick -= OnWatchTick;
        _watchTimer.Tick += OnWatchTick;
        _watchTimer.Start();
    }

    private void StopWatching() => _watchTimer?.Stop();

    private async void OnWatchTick(object? sender, EventArgs e)
    {
        _watchTimer?.Stop();   // не накладывать проверки друг на друга
        try
        {
            var sig = await Task.Run(TemplateCatalog.FolderSignature);
            if (sig != _signature)
            {
                await Task.Delay(500);   // дать файлу докопироваться
                await ReloadTemplatesAsync();
            }
        }
        catch (Exception ex)
        {
            // папка временно недоступна — попробуем в следующий раз
            System.Diagnostics.Debug.WriteLine("Ошибка: " + ex.Message);
        }
        finally
        {
            _watchTimer?.Start();
        }
    }

    // ===== Поиск с Debounce 180 мс =====
    private void OnSearchChanged(object? sender, TextChangedEventArgs e)
    {
        var text = (e.NewTextValue ?? "").Trim();
        _searchDebounceCts?.Cancel();
        _searchDebounceCts = new CancellationTokenSource();
        var token = _searchDebounceCts.Token;

        Task.Run(async () =>
        {
            try
            {
                await Task.Delay(180, token);
                if (token.IsCancellationRequested) return;

                MainThread.BeginInvokeOnMainThread(() =>
                {
                    if (token.IsCancellationRequested) return;
                    _query = text;
                    ApplyFilter();
                });
            }
            catch (OperationCanceledException)
            {
                // Пользователь продолжает вводить запрос
            }
        });
    }

    private static readonly string[] LeadingCategories =
        ["Все", "Учёба", OfficialForms.Category, TemplateImport.Category, FavoritesChipTitle, RecentChipTitle];
    private string[] _filterTitles = [];

    private void RebuildChips()
    {
        _filterTitles = LeadingCategories
            .Concat(TemplateCatalog.Categories.Except(LeadingCategories)
                .OrderBy(value => value, StringComparer.CurrentCultureIgnoreCase))
            .ToArray();

        if (_category is not null && !_filterTitles.Contains(_category))
            _category = null;

        string current = _isFavoriteFilter ? FavoritesChipTitle : _isRecentFilter ? RecentChipTitle : _category ?? "Все";
        CategoryChips.SetItems(_filterTitles, Array.IndexOf(_filterTitles, current));
    }

    private void OnCategoryChanged(object? sender, int index)
    {
        string filter = _filterTitles[index];
        _isFavoriteFilter = filter == FavoritesChipTitle;
        _isRecentFilter = filter == RecentChipTitle;
        _category = _isFavoriteFilter || _isRecentFilter || index == 0 ? null : filter;
        ApplyFilter();
    }

    private static int FeaturedTemplateOrder(TemplateItem item)
    {
        if (item.Id == OfficialForms.ExtractId)
            return 3;

        var fileName = Path.GetFileName(TemplateCatalog.Find(item.Id)?.FilePath);
        return fileName switch
        {
            TemplateSeeder.StudyCertificateTargetName => 0,
            TemplateSeeder.DormitoryTargetName => 1,
            TemplateSeeder.FinancialAidTargetName => 2,
            _ => 4
        };
    }

    // ===== Фильтрация =====
    private void ApplyFilter()
    {
        var favIds = FavoritesService.Instance.GetAll();

        var queryable = _isRecentFilter ? LoadRecent() : TemplateCatalog.Items.AsEnumerable();

        if (!_isRecentFilter && !_isFavoriteFilter && _category is null && _query.Length == 0)
            queryable = queryable.OrderBy(FeaturedTemplateOrder);

        if (_isFavoriteFilter)
            queryable = queryable.Where(t => favIds.Contains(t.Id));
        else if (_category is not null)
            queryable = queryable.Where(t => t.Category == _category);

        if (_query.Length > 0)
        {
            queryable = queryable.Where(t =>
                t.Title.Contains(_query, StringComparison.CurrentCultureIgnoreCase)
                || t.Description.Contains(_query, StringComparison.CurrentCultureIgnoreCase));
        }

        var results = queryable
            .Select(t => t with { IsFavorite = favIds.Contains(t.Id), HighlightQuery = _query })
            .ToList();

        ResultsList.ItemsSource = results;
        EmptyCard.IsVisible = results.Count == 0;
        if (EmptyCard.IsVisible)
        {
            if (TemplateCatalog.Items.Length == 0)
            {
                EmptyLabel.Text = "В папке шаблонов нет файлов .docx";
                EmptyHint.Text = DeviceInfo.Platform == DevicePlatform.WinUI
                    ? $"{SettingsService.TemplatesFolder}\nИзменить папку можно в настройках."
                    : "Нажмите «Добавить DOCX», чтобы импортировать свой шаблон.";
            }
            else if (_isRecentFilter && LoadRecent().Count == 0)
            {
                EmptyLabel.Text = "Недавних шаблонов пока нет";
                EmptyHint.Text = "Здесь появятся шаблоны, которые вы открывали.";
            }
            else if (_isFavoriteFilter && !TemplateCatalog.Items.Any(t => favIds.Contains(t.Id)))
            {
                EmptyLabel.Text = "У вас пока нет избранных шаблонов";
                EmptyHint.Text = "Нажмите на звёздочку в карточке шаблона, чтобы добавить его сюда.";
            }
            else
            {
                EmptyLabel.Text = "Ничего не найдено";
                EmptyHint.Text = "Попробуйте изменить поисковый запрос или выбрать другую категорию.";
            }
        }

    }

    private async void OnFavoriteTapped(object? sender, EventArgs e)
    {
        if (_isUpdatingFavorite)
            return;

        if (sender is ListRow row && row.BindingContext is TemplateItem item)
        {
            _isUpdatingFavorite = true;
            try
            {
                await row.AnimateFavoriteToggleAsync();

                bool isFav = FavoritesService.Instance.Toggle(item.Id);
                Toast.Show(isFav ? "Добавлено в избранное" : "Удалено из избранного", isFav ? "starfilled" : "star");
            }
            finally
            {
                _isUpdatingFavorite = false;
            }
        }
    }

    // ===== Нажатие на шаблон =====
    private async void OnTemplateTapped(object? sender, EventArgs e)
    {
        HapticHelper.Click();
        if (sender is ListRow { BindingContext: TemplateItem item })
            await OpenAsync(item);
    }

    /// <summary>Открыть форму заполнения или оригинал с сайта госоргана.</summary>
    public static async Task OpenAsync(TemplateItem item, string? draftId = null)
    {
        if (item.Id == OfficialForms.ExtractId)
        {
            int choice = await Dialogs.ChoiceAsync(item.Title,
                "Форма МНС для процедуры 18.17-1. Заполните бумажное заявление в GosTek или скачайте исходный бланк.",
                DialogKind.Info, new DialogButton("Заполнить в GosTek", DialogButtonStyle.Primary),
                new DialogButton("Скачать оригинал МНС"), new DialogButton("Отмена"));
            if (choice == 0)
            {
                try
                {
                    await TemplateCatalog.PrepareOfficialExtractAsync(item);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Ошибка подготовки бланка: {ex.Message}");
                    await Dialogs.AlertAsync("Не удалось открыть форму", "Скачайте оригинал с сайта МНС.",
                        DialogKind.Warning);
                    return;
                }

                await NavigateToFormAsync(item, draftId);
                return;
            }

            if (choice != 1)
                return;
        }

        if (item.OriginalDocument is Uri original)
        {
            try
            {
                if (await Browser.Default.OpenAsync(original, BrowserLaunchMode.External))
                {
                    AddRecent(item.Id);
                    return;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Ошибка открытия бланка: {ex.Message}");
            }

            await Dialogs.AlertAsync("Не удалось открыть оригинал",
                "Откройте раздел «Формы документов» или «Административные процедуры» на сайте nalog.gov.by.",
                DialogKind.Warning);
            return;
        }

        if (TemplateCatalog.Find(item.Id) is null)
        {
            await Stubs.ShowTemplateAsync(item.Title);   // файл удалили или переименовали
            return;
        }

        await NavigateToFormAsync(item, draftId);
    }

    private static async Task NavigateToFormAsync(TemplateItem item, string? draftId)
    {
        await DraftStore.Recovery.LoadAsync();
        if (draftId is null)
        {
            var existing = DraftStore.Recovery.RecentIds
                .Where(id => DraftRecovery.TemplateFor(id) == item.Id).ToArray();
            if (existing.Length > 0)
            {
                var choices = existing.Select((id, i) =>
                    DraftStore.Recovery.EditedAt(id) is { } time
                        ? $"Черновик {i + 1} · {time.ToLocalTime():dd.MM.yyyy HH:mm:ss}"
                        : $"Черновик {i + 1}").Append("Создать новый черновик").ToArray();
                int index = await Dialogs.OptionsAsync(item.Title, choices);
                if (index < 0 || index > existing.Length) return;
                draftId = index == existing.Length ? DraftRecovery.NewId(item.Id) : existing[index];
            }
            else draftId = DraftRecovery.NewId(item.Id);
        }
        if (DraftRecovery.TemplateFor(draftId) != item.Id) return;
        AddRecent(item.Id);
        await Shell.Current.GoToAsync($"FieldsPage?id={Uri.EscapeDataString(draftId)}");
    }

    // ===== Недавние (хранятся в Preferences) =====
    private static List<string> LoadRecentIds()
        => Preferences.Get(RecentKey, "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .ToList();

    private static List<TemplateItem> LoadRecent()
        => LoadRecentIds()
            .Select(id => TemplateCatalog.Items.FirstOrDefault(t => t.Id == id))
            .OfType<TemplateItem>()
            .ToList();

    /// <summary>Очистить список «Недавние» (настройки: «Удалить все данные»).</summary>
    public static void ClearRecent() => Preferences.Remove(RecentKey);

    private static void AddRecent(string id)
    {
        var ids = LoadRecentIds();
        ids.Remove(id);
        ids.Insert(0, id);
        if (ids.Count > RecentMax)
            ids = ids.Take(RecentMax).ToList();
        Preferences.Set(RecentKey, string.Join(",", ids));
    }
}

/*
 * ==============================================================================
 * НАЗНАНИЕ: Экран сборки пакета шаблонов и правил ГОСТ (.zip) и общий поток импорта пакетов
 * СОДЕРЖИМОЕ: PackageExportPage
 * ЗАВИСИМОСТИ: GosTek.Services.GostekPackageService, GosTek.Services.ExportService, GosTek.Models.TemplateCatalog
 * ==============================================================================
 */
using GosTek.Models;
using GosTek.Services;
using GosTek.Views.Controls;
using Microsoft.Maui.Controls.Shapes;
using Path = System.IO.Path;

namespace GosTek.Views;

public sealed class PackageExportPage : ContentPage
{
    private sealed class SelectableTemplate
    {
        public TemplateDef Def { get; }
        public CheckBox Box { get; }
        public View Row { get; }
        public bool IsChecked
        {
            get => Box.IsChecked;
            set => Box.IsChecked = value;
        }

        public SelectableTemplate(TemplateDef def, CheckBox box, View row)
        {
            Def = def;
            Box = box;
            Row = row;
        }
    }

    private sealed class SelectableRule
    {
        public RuleSet Rule { get; }
        public CheckBox Box { get; }
        public bool IsChecked
        {
            get => Box.IsChecked;
            set => Box.IsChecked = value;
        }

        public SelectableRule(RuleSet rule, CheckBox box)
        {
            Rule = rule;
            Box = box;
        }
    }

    private readonly Entry _packageNameEntry;
    private readonly Entry _searchEntry;
    private readonly VerticalStackLayout _templatesHost;
    private readonly VerticalStackLayout _rulesHost;
    private readonly Label _summaryLabel;
    private readonly Button _saveButton;
    private readonly Button _shareButton;

    private readonly List<SelectableTemplate> _templateItems = new();
    private readonly List<SelectableRule> _ruleItems = new();
    private bool _busy;

    public PackageExportPage()
    {
        Title = "Сборка пакета (.zip)";
        Shell.SetNavBarIsVisible(this, false);
        Shell.SetTabBarIsVisible(this, false);
        SetDynamicResource(BackgroundProperty, "WorkspaceBrush");

        bool desktop = DeviceInfo.Platform == DevicePlatform.WinUI;
        if (!desktop)
            SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.Container);

        var root = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };

        // Шапка
        var header = new VerticalStackLayout { Spacing = 4 };
        header.SetDynamicResource(BackgroundProperty, "PanelBrush");
        if (!desktop)
            header.Add(new AppHeader { Section = "Пакет .zip" });

        var navBar = new Grid
        {
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) },
            ColumnSpacing = 12,
            Padding = desktop ? new Thickness(24, 12) : new Thickness(12, 8)
        };
        var backBtn = new Button
        {
            Text = "‹  Назад",
            BackgroundColor = Colors.Transparent
        };
        backBtn.SetDynamicResource(Button.TextColorProperty, "TextPrimary");
        backBtn.Clicked += async (_, _) => await Shell.Current.GoToAsync("..");

        var pageTitle = new Label
        {
            Text = "Собрать пакет (.zip)",
            FontSize = desktop ? 22 : 18,
            FontAttributes = FontAttributes.Bold,
            VerticalOptions = LayoutOptions.Center
        };
        pageTitle.SetDynamicResource(Label.TextColorProperty, "TextPrimary");

        navBar.Add(backBtn, 0);
        navBar.Add(pageTitle, 1);
        header.Add(navBar);
        root.Add(header, 0, 0);

        // Контент
        var body = new VerticalStackLayout
        {
            MaximumWidthRequest = 860,
            HorizontalOptions = LayoutOptions.Fill,
            Padding = desktop ? new Thickness(32, 20) : new Thickness(16, 14),
            Spacing = 16
        };

        // Карточка названия пакета
        _packageNameEntry = new Entry
        {
            Text = "Пакет_GosTek",
            Placeholder = "Название пакета",
            MaxLength = 80
        };
        _packageNameEntry.StyleClass = new[] { "FieldEntry" };
        var nameBox = new Border { StyleClass = new[] { "FieldBox" }, Content = _packageNameEntry };

        var nameCard = CreateCard(new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                MakeLabel("Название пакета", 15, "TextPrimary", bold: true),
                nameBox,
                MakeLabel("В ZIP войдут выбранные шаблоны и правила. Профили, черновики и настройки в него не входят.", 13, "TextSecondary")
            }
        });
        body.Add(nameCard);

        // Правила ГОСТ
        _rulesHost = new VerticalStackLayout { Spacing = 6 };
        var rulesCard = CreateCard(new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                MakeLabel("Правила оформления ГОСТ", 16, "TextPrimary", bold: true),
                _rulesHost
            }
        });
        body.Add(rulesCard);

        // Шаблоны
        _searchEntry = new Entry
        {
            Placeholder = "Фильтр шаблонов по названию или категории",
            ClearButtonVisibility = ClearButtonVisibility.WhileEditing
        };
        _searchEntry.StyleClass = new[] { "FieldEntry" };
        _searchEntry.TextChanged += (_, _) => FilterTemplates();
        var searchBox = new Border { StyleClass = new[] { "FieldBox" }, Content = _searchEntry };

        var selectAllBtn = new Button { Text = "Выбрать все", FontSize = 13, Padding = new Thickness(10, 4) };
        selectAllBtn.Clicked += (_, _) => SetAllTemplatesChecked(true);
        var clearAllBtn = new Button { Text = "Снять выбор", FontSize = 13, Padding = new Thickness(10, 4) };
        clearAllBtn.Clicked += (_, _) => SetAllTemplatesChecked(false);

        var actionsRow = new HorizontalStackLayout { Spacing = 8, Children = { selectAllBtn, clearAllBtn } };
        _templatesHost = new VerticalStackLayout { Spacing = 6 };

        var templatesCard = CreateCard(new VerticalStackLayout
        {
            Spacing = 10,
            Children =
            {
                MakeLabel("Шаблоны документов (.docx)", 16, "TextPrimary", bold: true),
                searchBox,
                actionsRow,
                _templatesHost
            }
        });
        body.Add(templatesCard);

        root.Add(new ScrollView { Content = body }, 0, 1);

        // Нижняя панель
        _summaryLabel = MakeLabel("Выбрано: 0 шаблонов, 0 правил", 13.5, "TextSecondary");
        _saveButton = new Button { Text = "Сохранить пакет", FontSize = 14 };
        _saveButton.SetDynamicResource(Button.BackgroundColorProperty, "ActionBg");
        _saveButton.SetDynamicResource(Button.TextColorProperty, "ActionText");
        _saveButton.Clicked += async (_, _) => await ExportAsync(share: false);

        _shareButton = new Button { Text = "Поделиться", FontSize = 14 };
        _shareButton.Clicked += async (_, _) => await ExportAsync(share: true);

        var footerGrid = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) },
            ColumnSpacing = 10,
            Padding = desktop ? new Thickness(32, 12) : new Thickness(16, 10)
        };
        footerGrid.SetDynamicResource(BackgroundProperty, "CardBg");
        footerGrid.Add(_summaryLabel, 0, 0);
        _summaryLabel.VerticalOptions = LayoutOptions.Center;
        footerGrid.Add(_shareButton, 1, 0);
        footerGrid.Add(_saveButton, 2, 0);

        var footerStack = new VerticalStackLayout();
        var divider = new BoxView { HeightRequest = 1 };
        divider.SetDynamicResource(BoxView.ColorProperty, "Divider");
        footerStack.Add(divider);
        footerStack.Add(footerGrid);
        root.Add(footerStack, 0, 2);

        Content = root;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadItemsAsync();
    }

    private async Task LoadItemsAsync()
    {
        await CustomRulesService.Instance.LoadRulesAsync();
        await Task.Run(TemplateCatalog.Refresh);

        _rulesHost.Children.Clear();
        _ruleItems.Clear();
        foreach (var rule in CustomRulesService.Instance.GetAllRules())
        {
            var box = new CheckBox { IsChecked = rule.IsCustom };
            box.SetDynamicResource(CheckBox.ColorProperty, "BrandGreen");
            box.CheckedChanged += (_, _) => UpdateSummary();

            var subtitle = rule.IsCustom ? "Пользовательское правило" : "Стандарт (экспорт копии)";
            var row = CreateCheckRow(box, rule.Title, subtitle);
            _ruleItems.Add(new SelectableRule(rule, box));
            _rulesHost.Children.Add(row);
        }

        _templatesHost.Children.Clear();
        _templateItems.Clear();
        foreach (var item in TemplateCatalog.Items)
        {
            var def = TemplateCatalog.Find(item.Id);
            if (def is null || string.IsNullOrWhiteSpace(def.FilePath) || !File.Exists(def.FilePath))
                continue;

            var box = new CheckBox { IsChecked = false };
            box.SetDynamicResource(CheckBox.ColorProperty, "BrandGreen");
            box.CheckedChanged += (_, _) => UpdateSummary();

            var row = CreateCheckRow(box, item.Title, item.Category);
            _templateItems.Add(new SelectableTemplate(def, box, row));
            _templatesHost.Children.Add(row);
        }

        FilterTemplates();
        UpdateSummary();
    }

    private void FilterTemplates()
    {
        var query = (_searchEntry.Text ?? "").Trim();
        foreach (var item in _templateItems)
        {
            item.Row.IsVisible = query.Length == 0 ||
                item.Def.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                item.Def.Category.Contains(query, StringComparison.CurrentCultureIgnoreCase);
        }
    }

    private void SetAllTemplatesChecked(bool state)
    {
        foreach (var item in _templateItems)
        {
            if (item.Row.IsVisible || !state)
                item.IsChecked = state;
        }
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        int tCount = _templateItems.Count(t => t.IsChecked);
        int rCount = _ruleItems.Count(r => r.IsChecked);
        _summaryLabel.Text = $"Выбрано: {RuFormat.Count(tCount, "шаблон", "шаблона", "шаблонов")}, {RuFormat.Count(rCount, "правило", "правила", "правил")}";
        bool canExport = (tCount > 0 || rCount > 0) && !_busy;
        _saveButton.IsEnabled = canExport;
        _shareButton.IsEnabled = canExport;
    }

    private async Task ExportAsync(bool share)
    {
        if (_busy)
            return;

        var selectedTemplates = _templateItems.Where(t => t.IsChecked).Select(t => t.Def).ToList();
        var selectedRules = _ruleItems.Where(r => r.IsChecked).Select(r => r.Rule).ToList();
        if (selectedTemplates.Count == 0 && selectedRules.Count == 0)
        {
            await Dialogs.AlertAsync("Ничего не выбрано", "Отметьте хотя бы один шаблон или правило ГОСТ.", DialogKind.Warning);
            return;
        }

        _busy = true;
        UpdateSummary();
        var tempPath = Path.Combine(FileSaveService.CacheDirectory, $"export_{Guid.NewGuid():N}.zip");
        try
        {
            Directory.CreateDirectory(FileSaveService.CacheDirectory);
            var pkgTitle = string.IsNullOrWhiteSpace(_packageNameEntry.Text) ? "Пакет GosTek" : _packageNameEntry.Text.Trim();
            await GostekPackageService.ExportPackageAsync(tempPath, pkgTitle, selectedTemplates, selectedRules);

            var safeName = ExportService.SafeFileName(pkgTitle, "Пакет_GosTek");
            var saved = await ExportService.SaveCopyAsync(tempPath, safeName, GostekPackageService.Extension);
            if (saved is null)
                return;

            HapticHelper.Success();
            if (share)
            {
                Toast.Show("Пакет готов к отправке", "share");
                await ExportService.ShareFileAsync(saved.FilePath);
            }
            else
            {
                Toast.Show("Пакет сохранён", "save");
                await ExportService.AfterSavePackageAsync(saved);
            }
        }
        catch (Exception ex)
        {
            await Dialogs.AlertAsync("Не удалось собрать пакет", ex.Message, DialogKind.Danger);
        }
        finally
        {
            try { File.Delete(tempPath); } catch { }
            _busy = false;
            UpdateSummary();
        }
    }

    /// <summary>Открывает меню выбора экспорта или импорта пакета .zip.</summary>
    public static async Task ShowMenuAsync(Func<Task>? afterImport = null)
    {
        var choice = await Dialogs.OptionsAsync(
            "Пакеты шаблонов и правил (.zip)",
            new[] { "Собрать пакет (.zip)", "Импортировать пакет (.zip)" });

        if (choice == 0)
        {
            await Shell.Current.GoToAsync("PackageExportPage");
        }
        else if (choice == 1)
        {
            if (await PickAndImportAsync())
                if (afterImport is not null)
                    await afterImport();
        }
    }

    /// <summary>Выбрать файл .zip через системный диалог и импортировать его содержимое.</summary>
    public static async Task<bool> PickAndImportAsync()
    {
        FileResult? file;
        try
        {
            file = await DocumentPicker.PickFileAsync("Выберите пакет (.zip)", DocumentPicker.PackageFiles);
        }
        catch (Exception ex)
        {
            await Dialogs.AlertAsync("Не удалось открыть файл", ex.Message, DialogKind.Danger);
            return false;
        }

        if (file is null)
            return false;

        if (!GostekPackageService.IsPackageExtension(file.FileName))
        {
            await Dialogs.AlertAsync("Неверный формат", "Выберите ZIP-архив (.zip) с шаблонами или правилами.", DialogKind.Warning);
            return false;
        }

        await using var stream = await file.OpenReadAsync();
        return await ImportStreamAsync(stream);
    }

    public static async Task<bool> ImportStreamAsync(Stream stream)
    {
        try
        {
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer);
            if (buffer.Length > GostekPackageService.MaxCompressedBytes)
            {
                await Dialogs.AlertAsync("Пакет слишком большой", "Максимальный размер пакета — 50 МБ.", DialogKind.Warning);
                return false;
            }

            await CustomRulesService.Instance.LoadRulesAsync();
            buffer.Position = 0;
            var summary = GostekPackageService.InspectPackage(
                buffer,
                SettingsService.TemplatesFolder,
                CustomRulesService.Instance);

            var details = $"Пакет «{summary.PackageName}»\n" +
                          $"Шаблонов: {summary.TemplateCount} • Правил ГОСТ: {summary.RuleCount}";
            var titles = summary.TemplateTitles.Concat(summary.RuleTitles).ToArray();
            details += "\n" + string.Join("\n", titles.Take(8));
            if (titles.Length > 8)
                details += $"\nЕщё файлов: {titles.Length - 8}.";
            if (summary.TotalConflicts > 0)
                details += $"\nСовпадений с уже существующими: {summary.TotalConflicts}.";

            PackageConflictMode conflictMode = PackageConflictMode.Skip;
            if (summary.TotalConflicts > 0)
            {
                int answer = await Dialogs.ChoiceAsync(
                    "Импорт пакета",
                    details + "\n\nКак поступить с совпадающими шаблонами и правилами?",
                    DialogKind.Question,
                    new DialogButton("Сохранить копии", DialogButtonStyle.Primary),
                    new DialogButton("Заменить"),
                    new DialogButton("Пропустить существующие"),
                    new DialogButton("Отмена"));

                if (answer < 0 || answer == 3)
                    return false;

                conflictMode = answer switch
                {
                    0 => PackageConflictMode.KeepBoth,
                    1 => PackageConflictMode.Overwrite,
                    _ => PackageConflictMode.Skip
                };
            }
            else if (!await Dialogs.ConfirmAsync("Импортировать пакет?", details, "Импортировать"))
            {
                return false;
            }

            buffer.Position = 0;
            var result = await GostekPackageService.ImportPackageAsync(
                buffer,
                SettingsService.TemplatesFolder,
                CustomRulesService.Instance,
                conflictMode);

            await Task.Run(TemplateCatalog.Refresh);
            HapticHelper.Success();
            Toast.Show("Пакет импортирован", "check_ok");

            await Dialogs.AlertAsync(
                "Импорт завершён",
                $"Пакет «{result.PackageName}»:\n" +
                $"Добавлено шаблонов: {result.ImportedTemplates}" +
                (result.SkippedTemplates > 0 ? $" (пропущено: {result.SkippedTemplates})" : "") + "\n" +
                $"Добавлено правил ГОСТ: {result.ImportedRules}" +
                (result.SkippedRules > 0 ? $" (пропущено: {result.SkippedRules})" : ""),
                DialogKind.Success);

            return true;
        }
        catch (Exception ex)
        {
            await Dialogs.AlertAsync("Не удалось импортировать пакет", ex.Message, DialogKind.Danger);
            return false;
        }
    }

    private static View CreateCheckRow(CheckBox box, string title, string subtitle)
    {
        var titleLbl = MakeLabel(title, 14.5, "TextPrimary", bold: true);
        var subLbl = MakeLabel(subtitle, 12.5, "TextSecondary");

        var textCol = new VerticalStackLayout { Spacing = 2, VerticalOptions = LayoutOptions.Center, Children = { titleLbl, subLbl } };
        var grid = new Grid
        {
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) },
            ColumnSpacing = 10,
            Padding = new Thickness(4, 6)
        };
        grid.Add(box, 0);
        grid.Add(textCol, 1);

        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => box.IsChecked = !box.IsChecked;
        grid.GestureRecognizers.Add(tap);

        return grid;
    }

    private static Border CreateCard(View content)
    {
        var border = new Border
        {
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            Padding = new Thickness(16, 14),
            Content = content
        };
        border.SetDynamicResource(Border.BackgroundColorProperty, "CardBg");
        border.SetDynamicResource(Border.StrokeProperty, "CardStroke");
        return border;
    }

    private static Label MakeLabel(string text, double size, string colorKey, bool bold = false)
    {
        var label = new Label
        {
            Text = text,
            FontSize = size,
            FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
            LineBreakMode = LineBreakMode.WordWrap
        };
        label.SetDynamicResource(Label.TextColorProperty, colorKey);
        return label;
    }
}

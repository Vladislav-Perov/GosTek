/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Интерактивная форма заполнения полей выбранного шаблона с живым предпросмотром А4 по ГОСТ
 * СОДЕРЖИМОЕ: FieldsPage
 * ЗАВИСИМОСТИ: GosTek.Models, GosTek.Services, GosTek.TemplateEngine, GosTek.Helpers
 * ==============================================================================
 */
using GosTek.Controls;
using GosTek.Helpers;
using GosTek.Models;
using GosTek.Resources.Styles;
using GosTek.Services;
using GosTek.Views.Controls;
using Microsoft.Maui.Controls.Shapes;

namespace GosTek.Views;

[QueryProperty(nameof(TemplateId), "id")]
public partial class FieldsPage : ContentPage
{
    // Ширина окна от этого значения: ввод слева, предпросмотр справа.
    // Узкое окно использует отдельные вкладки для формы и документа.
    private const double WideBreakpoint = 780;

    // Лист всегда «бумажный», независимо от темы приложения
    private static readonly Color Ink = Color.FromArgb("#1B1B1F");
    private static readonly Color GapText = Color.FromArgb("#7A8499");
    private static readonly Color GapBg = Color.FromArgb("#EAEEF5");

    // Шрифт с засечками, как в Word: системный на каждой платформе
    private static readonly string SerifFont =
        DeviceInfo.Platform == DevicePlatform.Android ? "serif" : "Times New Roman";

    // Поле на экране: само поле ввода, рамка, красная подпись, контейнер, бейдж профиля и признак источника
    private sealed class FieldUi
    {
        public TemplateField Field { get; }
        public InputView Input { get; }
        public Border Box { get; }
        public Label Error { get; }
        public View Container { get; }
        public View? ProfileTag { get; set; }
        public bool IsFromProfile { get; set; }

        public FieldUi(
            TemplateField field,
            InputView input,
            Border box,
            Label error,
            View container,
            View? profileTag = null,
            bool isFromProfile = false)
        {
            Field = field;
            Input = input;
            Box = box;
            Error = error;
            Container = container;
            ProfileTag = profileTag;
            IsFromProfile = isFromProfile;
        }
    }

    private TemplateDef? _template;
    private RuleSet? _activeRule;
    private List<PreviewPara> _previewParas = new();
    private readonly List<FieldUi> _fields = new();
    private Dictionary<string, string> _values = new();

    private FieldUi? _generationField;
    private bool _consentDialogOpen;
    private bool _isChatMaximized;
    private double _originalChatHeight = 540;
    private bool _isProgrammaticFilling;
    private bool _insertingScannedText;

    private int _statusVersion;
    private int _layoutVersion;
    private CancellationTokenSource? _previewRequest;
    private readonly SemaphoreSlim _previewGate = new(1, 1);
    private byte[]? _previewPdf;
    private PdfPagePreview.Page? _previewPage;
    private bool? _fitPreviewOverride;
    private int _previewIndex;
    private bool _pageActive;
    private enum DocumentStage { Edit, Review, Export }

    private DocumentStage _stage;
    private bool _showDocumentTab;
    private bool _isWide;
    private double _renderedWidth;
    private double _font = 13;

    private string _templateId = "";
    private string _draftId = "";
    private DocumentFormatting? _formatting;
    private DocumentFormatting? _templateFormatting;
    private string? _templateAlignmentLabel;
    private bool _loadingFormatting;
    private bool _loadingProfileSelector;
    private List<ProfileEntry> _availableProfiles = new();

    private sealed record ProfileOption(string Id, string Name)
    {
        public override string ToString() => $"Профиль: {Name}";
    }

    // Эффективный шрифт документа с учётом ГОСТ-правила и платформы
    private string EffectiveFont
    {
        get
        {
            var font = _formatting?.FontFamily ?? _activeRule?.FontName;
            if (DeviceInfo.Platform == DevicePlatform.Android)
            {
                if (string.IsNullOrWhiteSpace(font) || font.Contains("Times", StringComparison.OrdinalIgnoreCase))
                    return "serif";
                if (font.Contains("Arial", StringComparison.OrdinalIgnoreCase))
                    return "sans-serif";
                return font;
            }
            return !string.IsNullOrWhiteSpace(font) ? font : SerifFont;
        }
    }

    // Shell передаёт сюда id из адреса FieldsPage?id=...
    public string TemplateId
    {
        get => _templateId;
        set
        {
            _draftId = value;
            _templateId = DraftRecovery.TemplateFor(value);
            BuildForm();
        }
    }

    public FieldsPage()
    {
        InitializeComponent();
        GosTek.Controls.ScrollEdges.Attach((Grid)FormScroll.Parent, FormScroll, "CardBg");
        GosTek.Controls.ScrollEdges.Attach((Grid)ReviewScroll.Parent, ReviewScroll, "CardBg");
        ApplyLayout();
    }

    private async void OnPageSizeChanged(object? sender, EventArgs e)
    {
        if (ChatOverlay.IsVisible && Height > 0)
        {
            _originalChatHeight = CompactChatHeight(Height, DeviceInfo.Platform == DevicePlatform.Android);
            if (!_isChatMaximized)
                ChatSheet.HeightRequest = _originalChatHeight;
        }
        int version = ++_layoutVersion;
        await Task.Delay(150);
        if (version != _layoutVersion || Width <= 0)
            return;

        bool wide = DeviceInfo.Platform == DevicePlatform.WinUI && Width >= WideBreakpoint;
        if (wide != _isWide)
        {
            _isWide = wide;
            ApplyLayout();
        }
    }

    private void ApplyLayout()
    {
        bool editing = _stage == DocumentStage.Edit;
        bool desktopTabs = !_isWide && DeviceInfo.Platform == DevicePlatform.WinUI;
        bool splitVertically = !_isWide && !editing && !desktopTabs;
        Body.ColumnDefinitions[0].Width = _isWide ? new GridLength(0.41, GridUnitType.Star) : GridLength.Star;
        Body.ColumnDefinitions[1].Width = _isWide ? new GridLength(0.59, GridUnitType.Star) : 0;
        Body.RowDefinitions[0].Height = GridLength.Star;
        bool phone = DeviceInfo.Platform == DevicePlatform.Android;
        bool showDocumentHint = phone && editing && _showDocumentTab;
        Body.RowDefinitions[1].Height = splitVertically || showDocumentHint ? GridLength.Auto : 0;
        DocumentTabHint.IsVisible = showDocumentHint;
        PreviewInfoBelow.IsVisible = showDocumentHint;
        PreviewInfo.IsVisible = !showDocumentHint;
        Body.Padding = _isWide ? new Thickness(22, 12, 24, 24)
            : phone && splitVertically ? new Thickness(0) : new Thickness(15, 12, 15, 16);
        SidePanel.Margin = phone && splitVertically ? new Thickness(15, 0, 15, 0) : new Thickness(0);
        ExportSurface.MaximumHeightRequest = phone ? 320 : double.PositiveInfinity;
        Grid.SetColumn(SidePanel, _isWide ? 1 : 0);
        Grid.SetRow(ReviewSurface, splitVertically ? 1 : 0);
        Grid.SetRow(ExportSurface, splitVertically ? 1 : 0);

        Grid.SetRow(DocumentTitleBlock, _isWide ? 0 : 1);
        DocumentTitleDivider.IsVisible = _isWide;
        Grid.SetColumn(DocumentTitleBlock, _isWide ? 2 : 0);
        Grid.SetColumnSpan(DocumentTitleBlock, _isWide ? 1 : 3);
        DocumentTabs.IsVisible = desktopTabs || (!_isWide && editing);
        FormTab.Text = _stage switch
        {
            DocumentStage.Review => "Проверка полей",
            DocumentStage.Export => "Сохранение",
            _ => "Поля"
        };
        CompactFormFooter.IsVisible = !_isWide && editing && _template is not null;
        DesktopFormFooter.IsVisible = _isWide;
        FormSurface.IsVisible = editing && (_isWide || !_showDocumentTab);
        FormHelper.IsVisible = SettingsService.ShowFieldHelp;
        bool showActions = !desktopTabs || !_showDocumentTab;
        ReviewSurface.IsVisible = showActions && _stage == DocumentStage.Review;
        ExportSurface.IsVisible = showActions && _stage == DocumentStage.Export;
        SidePanel.IsVisible = _isWide || splitVertically || _showDocumentTab;
        SetTabAppearance(FormTab, !_showDocumentTab);
        SetTabAppearance(PreviewTab, _showDocumentTab);
        QueueRender();
    }

    private static void SetTabAppearance(Button tab, bool active)
    {
        tab.SetDynamicResource(VisualElement.BackgroundColorProperty, active ? "TabActiveBg" : "CardBg");
        tab.SetDynamicResource(Button.TextColorProperty, active ? "BrandGreen" : "TextSecondary");
    }

    private async void OnFormTabClicked(object? sender, EventArgs e)
    {
        if (_stage == DocumentStage.Review && _fields.FirstOrDefault(IsMissingRequiredValue) is { } missing)
        {
            await FocusFieldAsync(missing);
            return;
        }
        _stage = DocumentStage.Edit;
        OnStageTabClicked(sender, e);
    }

    private void OnStageTabClicked(object? sender, EventArgs e)
    {
        _showDocumentTab = false;
        ApplyLayout();
    }

    private void OnPreviewTabClicked(object? sender, EventArgs e)
    {
        _showDocumentTab = true;
        ApplyLayout();
    }

    // =====================================================================    //  ФОРМА
    // =====================================================================

    private void BuildForm()
    {
        _chatRequestCts?.Cancel();
        _generationField = null;
        _chats.Clear();
        _panel = new();
        ChatHost.Content = null;
        ChatInput.Text = string.Empty;
        _template = TemplateCatalog.Find(_templateId);
        _fitPreviewOverride = null;
        _stage = DocumentStage.Edit;
        _showDocumentTab = false;
        FieldsHost.Children.Clear();
        _fields.Clear();


        if (_template is null)
            return;

        FormattingPanel.IsVisible = false;
        bool officialExtract = _template.Id == OfficialForms.ExtractId;
        OfficialFormHint.IsVisible = officialExtract;
        FormattingButton.IsVisible = !officialExtract;
        PdfExportRow.IsVisible = !officialExtract;
        Grid.SetColumnSpan(DocxExportRow, officialExtract && DeviceInfo.Platform == DevicePlatform.Android ? 2 : 1);
        UpdateExportAppearance();
        TitleLabel.Text = TemplateCatalog.Items.FirstOrDefault(item => item.Id == _template.Id)?.Title
            ?? _template.Title.Replace('_', ' ');
        TemplateSource.Text = TemplateSourceLabel(_template);

        // Подбираем правило ГОСТ для шаблона
        _activeRule = !string.IsNullOrWhiteSpace(_template.FilePath)
            ? CustomRulesService.Instance.MatchRuleSetForTemplate(System.IO.Path.GetFileName(_template.FilePath))
            : null;

        _templateFormatting = null;
        _templateAlignmentLabel = null;
        try
        {
            (_templateFormatting, _templateAlignmentLabel) = TemplateEngine.ReadFormatting(_template.FilePath);
            _templateFormatting = _templateFormatting with
            {
                LeftMm = _templateFormatting.LeftMm ?? (_activeRule?.Left.Cm ?? 3) * 10,
                RightMm = _templateFormatting.RightMm ?? (_activeRule?.Right.Cm ?? 1.5) * 10,
                TopMm = _templateFormatting.TopMm ?? (_activeRule?.Top.Cm ?? 2) * 10,
                BottomMm = _templateFormatting.BottomMm ?? (_activeRule?.Bottom.Cm ?? 2) * 10,
                FontFamily = _templateFormatting.FontFamily ?? _activeRule?.FontName ?? SerifFont,
                FontSize = _templateFormatting.FontSize ?? 14,
            };
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }
        ResetFormatting();

        var draft = DraftStore.For(_draftId);
        _values = draft;

        _previewParas = TemplateEngine.ReadPreview(_template.FilePath);

        foreach (var field in _template.Fields)
        {
            // Поля-даты по умолчанию = сегодня
            if (!draft.ContainsKey(field.Id) && TemplateCatalog.DefaultFor(field) is { } def)
                draft[field.Id] = def;

            var ui = CreateField(field, draft);
            _fields.Add(ui);

        }

        AddFormFields();
        UpdateFieldProgress();
        _previewIndex = 0;
        InvalidatePreview();
        ApplyLayout();
        DraftStore.MarkActive(_draftId);

        if (!officialExtract && !DraftStore.Recovery.Contains(_draftId))
            _ = AutoFillAsync();
        else
            _ = RefreshProfileSelectorAsync();
    }

    private void AddFormFields()
    {
        for (int i = 0; i < _fields.Count; i++)
        {
            var current = _fields[i];
            if (i + 1 < _fields.Count && IsCompactPair(current.Field, _fields[i + 1].Field))
            {
                var row = new Grid
                {
                    ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) },
                    ColumnSpacing = 10
                };
                row.Add(current.Container, 0);
                row.Add(_fields[++i].Container, 1);
                FieldsHost.Children.Add(row);
            }
            else
                FieldsHost.Children.Add(current.Container);
        }
    }

    private static bool IsCompactPair(TemplateField first, TemplateField second)
    {
        if (first.Multiline || second.Multiline)
            return false;

        var labels = (GetDisplayLabel(first.Label).ToLowerInvariant(), GetDisplayLabel(second.Label).ToLowerInvariant());
        return labels is ("курс", "группа" or "учебная группа")
            or ("форма обучения", "дата создания" or "дата документа")
            || DeviceInfo.Platform == DevicePlatform.WinUI
            && labels is ("куда" or "куда предоставить", "фамилия и.о." or "инициалы и фамилия");
    }

    private void UpdateFieldProgress()
    {
        int filled = _fields.Count(field => !IsEmpty(field));
        FieldProgress.Text = CompactFieldProgress.Text = $"Заполнено: {filled} из {_fields.Count}";
        FormHelper.SetMissingFieldAvailable(_fields.Any(IsMissingRequiredValue));
    }

    private async void OnMissingFieldRequested(object? sender, EventArgs e)
        => await FocusFirstMissingAsync();

    internal async Task FocusFirstMissingAsync()
    {
        if (_fields.FirstOrDefault(IsMissingRequiredValue) is { } field)
            await FocusFieldAsync(field);
    }

    private async Task FocusFieldAsync(FieldUi field)
    {
        _stage = DocumentStage.Edit;
        OnStageTabClicked(null, EventArgs.Empty);
#if WINDOWS
        // Фокус не должен зависеть от завершения прокрутки уже видимого поля.
        await Dispatcher.DispatchAsync(() =>
        {
            if (_pageActive && FormSurface.IsVisible && field.Input.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.Control input)
            {
                input.Focus(Microsoft.UI.Xaml.FocusState.Keyboard);
                (field.Container.Handler?.PlatformView as Microsoft.UI.Xaml.FrameworkElement ?? input).StartBringIntoView(new Microsoft.UI.Xaml.BringIntoViewOptions { VerticalAlignmentRatio = 0.5 });
            }
        });
#else
        await FormScroll.ScrollToAsync(field.Container, ScrollToPosition.Center, true);
        if (FormSurface.IsVisible && _pageActive)
            field.Input.Focus();
#endif
    }
    private FieldUi CreateField(TemplateField field, Dictionary<string, string> draft)
    {
        draft.TryGetValue(field.Id, out var saved);

        // Подпись (+ метка «из профиля»)
        var labelText = GetDisplayLabel(field.Label);
        var label = new Label
        {
            Text = field.IsOptional ? $"{labelText} (необязательно)" : $"{labelText} *",
            VerticalOptions = LayoutOptions.Center,
        };
        label.StyleClass = new[] { "FieldLabel" };

        var labelRow = new HorizontalStackLayout { Spacing = 8 };
        labelRow.Children.Add(label);

        // Маркер поля, требующего развернутого описания ([Поле|расписать])
        if (field.RequiresExpansion)
        {
            var elaborateBadge = CreateElaborateBadge();
            labelRow.Children.Add(elaborateBadge);
        }

        var profileTag = CreateProfileTag();
        profileTag.IsVisible = false;
        labelRow.Children.Add(profileTag);

        // Рамка + поле ввода
        var box = new Border();
        box.StyleClass = new[] { "FieldBox" };

        InputView input;
        if (field.Multiline)
        {
            var editor = new Editor
            {
                Text = saved ?? "",
                AutoSize = EditorAutoSizeOption.TextChanges,
            };
            editor.StyleClass = new[] { "FieldEditor" };
            box.Padding = new Thickness(16, 8);
            input = editor;
            box.Content = input;
        }
        else if (SmartInputHelper.IsDateField(field.Label, field.Placeholder, field.Id))
        {
            var entry = new Entry
            {
                Placeholder = "ДД.ММ.ГГГГ",
                Text = saved ?? "",
                Keyboard = Keyboard.Numeric,
                MaxLength = 10,
                HorizontalOptions = LayoutOptions.Fill,
                VerticalOptions = LayoutOptions.Center,
            };
            entry.StyleClass = new[] { "FieldEntry" };
            input = entry;

            // Навешиваем маску даты ДД.ММ.ГГГГ на ввод
            string prevDate = entry.Text ?? "";
            bool isFormattingDate = false;
            entry.TextChanged += (s, e) =>
            {
                if (isFormattingDate) return;
                isFormattingDate = true;
                try
                {
                    string formatted = SmartInputHelper.ApplyDateMask(e.NewTextValue, prevDate);
                    if (formatted != e.NewTextValue)
                    {
                        int cursor = entry.CursorPosition;
                        entry.Text = formatted;
                        entry.CursorPosition = Math.Min(cursor + (formatted.Length - (e.NewTextValue?.Length ?? 0)), formatted.Length);
                    }
                    prevDate = formatted;
                }
                finally
                {
                    isFormattingDate = false;
                }
            };

            var calIcon = new Views.Controls.IconView
            {
                Icon = "calendar",
                Size = 19,
                IconColor = "BrandGreen",
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
            };

            var calButton = new Button
            {
                BackgroundColor = Colors.Transparent,
                Padding = 0,
                WidthRequest = 40,
                BorderWidth = 0,
                BorderColor = Colors.Transparent,
                MinimumHeightRequest = 40
            };
            SemanticProperties.SetDescription(calButton, "Выбрать дату");
            calButton.Clicked += async (_, _) =>
            {
                HapticHelper.Click();
                if (await DateInputField.PickDateAsync(entry.Text) is { } date)
                    entry.Text = date;
            };

            var calHost = new Grid { Children = { calButton, calIcon } };
            calIcon.InputTransparent = true;

            var hybridGrid = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition(GridLength.Star),
                    new ColumnDefinition(GridLength.Auto),
                },
                ColumnSpacing = 8,
                HorizontalOptions = LayoutOptions.Fill,
                VerticalOptions = LayoutOptions.Center,
                Children = { entry, calHost },
            };
            Grid.SetColumn(entry, 0);
            Grid.SetColumn(calHost, 1);

            box.Padding = new Thickness(4, 0, 2, 0);
            box.Content = hybridGrid;
        }
        else
        {
            var entry = new Entry
            {
                Text = saved ?? "",
            };
            entry.StyleClass = new[] { "FieldEntry" };
            input = entry;
            box.Content = input;
        }

        var keyboard = SmartInputHelper.ResolveKeyboard(field.Label, field.Placeholder, field.Id);
        if (input is Entry ent)
            ent.Keyboard = keyboard;
        else if (input is Editor edt)
            edt.Keyboard = keyboard;

        if (SmartInputHelper.IsDateField(field.Label, field.Placeholder, field.Id))
        {
            var todayChip = CreateTodayChip(() =>
            {
                HapticHelper.Click();
                string today = SmartInputHelper.FormatToday();
                if (input is Editor ed) ed.Text = today;
                else if (input is Entry en) en.Text = today;
            });
            labelRow.Children.Add(todayChip);
        }

        bool isFio = SmartInputHelper.IsFioField(field.Label, field.Placeholder, field.Id);

        // Красная подпись под полем
        var error = new Label
        {
            Text = "Заполните поле",
            FontSize = 12,
            IsVisible = false,
        };
        error.SetDynamicResource(Label.TextColorProperty, "BadColor");

        var stack = new VerticalStackLayout { Spacing = 6 };
        stack.Children.Add(labelRow);
        stack.Children.Add(box);
        if (!string.IsNullOrWhiteSpace(field.Placeholder))
        {
            var hint = new Label { Text = $"Пример: {field.Placeholder}", FontSize = 12 };
            hint.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
            stack.Children.Add(hint);
        }
        stack.Children.Add(error);

        var ui = new FieldUi(field, input, box, error, stack, profileTag);
        if (field.TextGeneration is not null)
        {
            var sparkIcon = new IconView
            {
                Icon = "chat",
                IconColor = "BrandGreen",
                Size = 14,
                VerticalOptions = LayoutOptions.Center
            };
            var sparkLabel = new Label
            {
                Text = "Сгенерировать текст",
                FontSize = 12.5,
                FontAttributes = FontAttributes.Bold,
                TextColor = (Color)Application.Current!.Resources["BrandGreen"],
                VerticalOptions = LayoutOptions.Center
            };
            sparkLabel.SetDynamicResource(Label.TextColorProperty, "BrandGreen");

            var generateButton = new Border
            {
                StyleClass = new[] { "HoverCard" },
                BackgroundColor = (Color)Application.Current!.Resources["IconBoxBg"],
                Stroke = (Color)Application.Current!.Resources["CardStroke"],
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(10) },
                Padding = new Thickness(12, 7),
                HorizontalOptions = LayoutOptions.Start,
                Content = new HorizontalStackLayout
                {
                    Spacing = 6,
                    Children = { sparkIcon, sparkLabel }
                }
            };
            generateButton.SetDynamicResource(VisualElement.BackgroundColorProperty, "IconBoxBg");
            generateButton.SetDynamicResource(Border.StrokeProperty, "CardStroke");

            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => OpenChat(ui);
            generateButton.GestureRecognizers.Add(tap);

            stack.Children.Insert(1, generateButton);
        }

        // Текст изменился: сохранить в черновик, убрать подсветку, обновить лист
        void Changed(string? text)
        {
            if (!_isProgrammaticFilling && ui.IsFromProfile)
            {
                ui.IsFromProfile = false;
                if (ui.ProfileTag is not null)
                    ui.ProfileTag.IsVisible = false;
                SetInputFromProfileStyle(ui.Input, false);
            }

            if (isFio && !string.IsNullOrEmpty(text))
            {
                var titleCased = SmartInputHelper.ToTitleCase(text);
                if (text != titleCased)
                {
                    if (input is Entry en)
                    {
                        int cur = en.CursorPosition;
                        en.Text = titleCased;
                        en.CursorPosition = Math.Min(cur, titleCased.Length);
                        return;
                    }
                }
            }

            draft[field.Id] = SmartInputHelper.IsDateField(field.Label, field.Placeholder, field.Id)
                ? SmartInputHelper.FormatDateForStorage(text)
                : (text ?? "");
            if (!_isProgrammaticFilling && _template is { } template)
                DraftStore.MarkEdited(_draftId, draft);
            if (!IsEmpty(ui))
            {
                FieldValidationHelper.Mark(ui.Box, ui.Error, false);
                if (input.IsFocused)
                    box.SetDynamicResource(Border.StrokeProperty, "BrandGreen");
            }
            UpdateFieldProgress();
            InvalidatePreview();
            QueueRender();
        }

        if (input is Editor ed)
            ed.TextChanged += (_, e) => Changed(e.NewTextValue);
        else if (input is Entry en)
            en.TextChanged += (_, e) => Changed(e.NewTextValue);

        SemanticProperties.SetDescription(input, labelText);
        input.Focused += (_, _) =>
        {
            box.SetDynamicResource(VisualElement.BackgroundColorProperty, "FieldFocusBg");
            input.SetDynamicResource(InputView.TextColorProperty, "FieldFocusText");
            input.SetDynamicResource(InputView.PlaceholderColorProperty, "FieldFocusText");
            if (!ui.Error.IsVisible)
                box.SetDynamicResource(Border.StrokeProperty, "BrandGreen");
        };
        input.Unfocused += (_, _) =>
        {
            box.SetDynamicResource(VisualElement.BackgroundColorProperty, "FieldBg");
            SetInputFromProfileStyle(input, ui.IsFromProfile);
            input.SetDynamicResource(InputView.PlaceholderColorProperty, "TextSecondary");
            if (field.TextGeneration is null || !ChatOverlay.IsVisible)
                FieldValidationHelper.Mark(ui.Box, ui.Error, IsMissingRequiredValue(ui));
        };

        return ui;
    }

    private static View CreateProfileTag()
    {
        var icon = Icons.CreatePath(Icons.User, size: 10, strokeColorResource: "TextSecondary");
        var text = new Label
        {
            Text = "из профиля",
            FontSize = 10,
            FontAttributes = FontAttributes.Bold,
            VerticalOptions = LayoutOptions.Center,
        };
        text.SetDynamicResource(Label.TextColorProperty, "TextSecondary");

        var stack = new HorizontalStackLayout
        {
            Spacing = 4,
            VerticalOptions = LayoutOptions.Center,
            Children = { icon, text },
        };

        var tag = new Border
        {
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            Padding = new Thickness(6, 2),
            VerticalOptions = LayoutOptions.Center,
            Content = stack,
            Opacity = 0.85
        };
        tag.SetDynamicResource(Border.StrokeProperty, "CardStroke");
        tag.SetDynamicResource(VisualElement.BackgroundColorProperty, "CardBg");
        return tag;
    }

    private static void SetInputFromProfileStyle(InputView input, bool fromProfile)
    {
        var colorKey = input.IsFocused ? "FieldFocusText" : fromProfile ? "TextSecondary" : "TextPrimary";
        if (input is Entry en)
            en.SetDynamicResource(Entry.TextColorProperty, colorKey);
        else if (input is Editor ed)
            ed.SetDynamicResource(Editor.TextColorProperty, colorKey);
    }

    private static View CreateTodayChip(Action onTap)
    {
        var icon = Icons.CreatePath(Icons.Calendar, size: 11, strokeColorResource: "BrandGreen");
        var text = new Label
        {
            Text = "Сегодня",
            FontSize = 10.5,
            FontAttributes = FontAttributes.Bold,
            VerticalOptions = LayoutOptions.Center,
        };
        text.SetDynamicResource(Label.TextColorProperty, "BrandGreen");

        var stack = new HorizontalStackLayout
        {
            Spacing = 4,
            VerticalOptions = LayoutOptions.Center,
            Children = { icon, text },
        };

        var chip = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            Padding = new Thickness(8, 2),
            VerticalOptions = LayoutOptions.Center,
            Content = stack,
        };
        chip.SetDynamicResource(VisualElement.BackgroundColorProperty, "IconBoxBg");

        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => onTap();
        chip.GestureRecognizers.Add(tap);

        return chip;
    }

    // ===== Пустое поле: подсветка =====
    private static bool IsEmpty(FieldUi f) => string.IsNullOrWhiteSpace(f.Input.Text);
    private static bool IsMissingRequiredValue(FieldUi f) => !f.Field.IsOptional && IsEmpty(f);

    private static string? GetProfileValue(TemplateField field, ProfileData profile)
    {
        var value = field.Source == ProfileSource.None ? null : TemplateCatalog.FromProfile(field.Source, profile);
        return string.IsNullOrWhiteSpace(value) ? TemplateEngine.ResolveFromProfile(field.Label, profile) : value;
    }

    // ===== Подстановка из профиля =====
    // onlyEmpty = true: заполняем только пустые поля (при открытии окна)
    // onlyEmpty = false: перезаписываем все поля из профиля (кнопка)
    private int FillFromProfile(ProfileData profile, bool onlyEmpty)
    {
        int filled = 0;
        _isProgrammaticFilling = true;
        try
        {
            foreach (var f in _fields)
            {
                if (onlyEmpty && !IsEmpty(f))
                    continue;

                var value = GetProfileValue(f.Field, profile);
                if (string.IsNullOrWhiteSpace(value))
                    continue;

                f.Input.Text = value;   // TextChanged сохранит значение, уберёт подсветку, обновит лист
                f.IsFromProfile = true;
                if (f.ProfileTag is not null)
                    f.ProfileTag.IsVisible = true;
                SetInputFromProfileStyle(f.Input, true);
                filled++;
            }
        }
        finally
        {
            _isProgrammaticFilling = false;
        }

        return filled;
    }

    /// <summary>
    /// Возвращает понятную русскоязычную подпись для стандартных токенов документа.
    /// </summary>
    public static string GetDisplayLabel(string label)
    {
        if (string.IsNullOrWhiteSpace(label))
            return "";

        var trimmed = label.Trim();
        return trimmed.ToLowerInvariant() switch
        {
            "fullname" => "ФИО",
            "name" => "Имя",
            "surname" => "Фамилия",
            "group" => "Учебная группа",
            "specialty" => "Специальность",
            "faculty" => "Факультет",
            "course" => "Курс",
            "studyform" => "Форма обучения",
            "issuereason" => "Куда предоставить",
            "date" => "Дата документа",
            "reason" => "Причина / основание",
            "deanname" => "Должность адресата",
            "rectorname" => "Ректору университета",
            "phone" => "Контактный телефон",
            "homeaddress" => "Адрес проживания",
            "privilegecategory" => "Льготная категория",
            "academicyear" => "Учебный год",
            "startdate" => "Дата начала",
            "enddate" => "Дата окончания",
            "attacheddocs" => "Прилагаемые документы",
            "misseddates" => "Период пропусков",
            "missedclasses" => "Пропущенные занятия",
            "scheduledetails" => "График сдачи дисциплин",
            "deadlinedate" => "Срок ликвидации задолженности",
            "commissionhead" => "Председатель комиссии",
            "university" => "Учебное заведение",
            "semester" => "Учебный семестр",
            _ => trimmed
        };
    }

    private async Task RefreshProfileSelectorAsync()
    {
        var (profiles, activeId, _) = await ProfileStorage.LoadAllAsync();
        _availableProfiles = profiles.ToList();

        _loadingProfileSelector = true;
        try
        {
            var options = _availableProfiles.Select(p => new ProfileOption(p.Id, p.Name)).ToArray();
            ProfileSelector.ItemsSource = options;
            int idx = Array.FindIndex(options, o => o.Id == activeId);
            ProfileSelector.SelectedIndex = idx >= 0 ? idx : (options.Length > 0 ? 0 : -1);
        }
        finally
        {
            _loadingProfileSelector = false;
        }
    }

    private async void OnProfileSelectorChanged(object? sender, EventArgs e)
    {
        if (_loadingProfileSelector || ProfileSelector.SelectedItem is not ProfileOption option)
            return;

        var template = _template;
        await ProfileStorage.SetActiveProfileAsync(option.Id);
        var entry = await ProfileStorage.LoadActiveEntryAsync();
        if (!ReferenceEquals(template, _template))
            return;

        int updated = 0;
        _isProgrammaticFilling = true;
        try
        {
            foreach (var f in _fields)
            {
                if (!IsEmpty(f) && !f.IsFromProfile)
                    continue;

                var value = GetProfileValue(f.Field, entry.Entry.Data);
                if (string.IsNullOrWhiteSpace(value))
                {
                    if (f.IsFromProfile)
                    {
                        f.Input.Text = "";
                        f.IsFromProfile = false;
                        if (f.ProfileTag is not null)
                            f.ProfileTag.IsVisible = false;
                        SetInputFromProfileStyle(f.Input, false);
                    }
                    continue;
                }

                f.Input.Text = value;
                f.IsFromProfile = true;
                if (f.ProfileTag is not null)
                    f.ProfileTag.IsVisible = true;
                SetInputFromProfileStyle(f.Input, true);
                updated++;
            }
        }
        finally
        {
            _isProgrammaticFilling = false;
        }

        if (updated > 0 && template is not null)
            DraftStore.MarkEdited(_draftId, _values);

        ShowStatus($"Активный профиль: «{entry.Entry.Name}»" + (updated > 0 ? $" (обновлено полей: {updated})" : ""));
    }

    private async Task AutoFillAsync()
    {
        var template = _template;
        await RefreshProfileSelectorAsync();
        var profile = await ProfileStorage.LoadAsync();
        if (!ReferenceEquals(template, _template))
            return;
        int filled = FillFromProfile(profile, onlyEmpty: true);

        if (filled > 0)
            ShowStatus($"Подставлено из профиля: {filled}");
    }

    private async void OnFillTapped(object? sender, EventArgs e)
    {
        if (_template is not { } template)
            return;

        var profile = await ProfileStorage.LoadAsync();
        if (!ReferenceEquals(template, _template))
            return;

        var matchingFields = _fields.Where(field => !string.IsNullOrWhiteSpace(GetProfileValue(field.Field, profile))).ToArray();
        if (matchingFields.Length == 0)
        {
            ShowStatus("В профиле пока нет данных для этого шаблона.");
            return;
        }

        var choice = 0;
        if (matchingFields.Any(field => !IsEmpty(field) && field.Input.Text != GetProfileValue(field.Field, profile)))
        {
            choice = await Dialogs.ChoiceAsync("Заполнить из профиля",
                "Сохранить текущие значения или заменить их данными профиля?",
                DialogKind.Question,
                new DialogButton("Только пустые поля", DialogButtonStyle.Primary),
                new DialogButton("Заменить значения", DialogButtonStyle.DangerOutline),
                new DialogButton("Отмена"));
        }

        if (choice is not (0 or 1) || !ReferenceEquals(template, _template))
            return;

        int filled = FillFromProfile(profile, onlyEmpty: choice == 0);
        if (filled > 0)
            DraftStore.MarkEdited(_draftId, _values);

        ShowStatus(filled > 0
            ? $"Подставлено из профиля: {filled}"
            : "Подходящие поля уже заполнены.");
    }

    // Строка-сообщение под кнопкой, исчезает через несколько секунд
    private async void ShowStatus(string text)
    {
        int version = ++_statusVersion;

        FillStatusLabel.Text = text;
        FillStatusLabel.IsVisible = true;

        await Task.Delay(3500);

        if (version == _statusVersion)
            FillStatusLabel.IsVisible = false;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        Shell.SetTabBarIsVisible(this, false);
        _pageActive = true;
        _ = RefreshProfileSelectorAsync();
        QueueRender();
        if (!_insertingScannedText && DraftStore.PendingOcrText is { Length: > 0 } ocrText)
            _ = InsertScannedTextAsync(ocrText);
    }

    private async Task InsertScannedTextAsync(string text)
    {
        _insertingScannedText = true;
        try
        {
            var fields = _fields.Where(field => field.Input is Editor).ToArray();
            if (fields.Length == 0)
            {
                await Dialogs.AlertAsync("В шаблоне нет многострочного поля",
                    "Распознанный текст готов к вставке в другой шаблон.");
                return;
            }

            var choices = fields.Select((field, index) => $"{index + 1}. {GetDisplayLabel(field.Field.Label)}").ToArray();
            var index = await Dialogs.OptionsAsync("Куда вставить текст скана?", choices);
            if (index < 0 || !IsCurrentTransfer())
                return;

            var target = fields[index];
            if (!_fields.Contains(target))
                return;

            if (!string.IsNullOrWhiteSpace(target.Input.Text) &&
                !await Dialogs.ConfirmAsync("Заменить введённый текст?",
                    "Распознанный текст заменит текущее значение поля.", "Заменить"))
                return;

            if (!IsCurrentTransfer() || !_fields.Contains(target))
                return;

            target.Input.Text = text;
            DraftStore.PendingOcrText = null;
        }
        finally
        {
            _insertingScannedText = false;
        }

        bool IsCurrentTransfer() => ReferenceEquals(Shell.Current?.CurrentPage, this)
            && ReferenceEquals(DraftStore.PendingOcrText, text);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _pageActive = false;
        _previewRequest?.Cancel();
        InvalidatePreview();
        SideSheet.Content = null;
        _chatRequestCts?.Cancel();
        SettingsOverlay.Dismiss();
#if WINDOWS
        if (Shell.Current is { } shell)
        {
            shell.FlyoutBehavior = FlyoutBehavior.Locked;
            shell.FlyoutWidth = global::GosTek.Views.AppTabBar.WindowsRailWidthFor(shell.Window?.Width ?? shell.Width);
        }
#endif
    }

    // ===== Назад =====
    private async void OnBackTapped(object? sender, EventArgs e)
    {
        if (!TryDismissOverlays())
            await Shell.Current.GoToAsync("..");
    }

    private async void OnBuildTapped(object? sender, EventArgs e)
    {
        HapticHelper.Click();
        if (_template is null)
            return;

        var missing = _fields.Where(IsMissingRequiredValue).ToArray();
        foreach (var field in missing)
            FieldValidationHelper.Mark(field.Box, field.Error, true);

        if (missing.Length == 0)
        {
            if (_template.Id == OfficialForms.ExtractId && OfficialForms.ValidateExtract(_values) is { } validationError)
            {
                await Dialogs.AlertAsync("Проверьте поля заявления", validationError, DialogKind.Warning);
                return;
            }

            if (FormattingError.IsVisible)
            {
                OnFormTabClicked(null, EventArgs.Empty);
                await ShowFormattingAsync();
                return;
            }
        }

        ShowFieldReview(missing);
    }

    internal static string TemplateSourceLabel(TemplateDef template)
    {
        if (string.Equals(template.Category, TemplateImport.Category, StringComparison.OrdinalIgnoreCase))
            return "Мой шаблон · DOCX";
        return string.IsNullOrWhiteSpace(template.Category) ? "Шаблон DOCX" : $"{template.Category} · DOCX";
    }

    private void ShowFieldReview(IReadOnlyCollection<FieldUi> missing)
    {
        bool canSave = missing.Count == 0;
        bool phone = DeviceInfo.Platform == DevicePlatform.Android;
        ReviewSuccess.IsVisible = canSave;
        ReviewMissingSummary.IsVisible = !canSave;
        ReviewContinue.Text = canSave ? "К сохранению" : "Заполнить первое";
        ReviewFields.Children.Clear();

        foreach (var field in canSave ? _fields.AsEnumerable() : missing)
        {
            var row = new Grid
            {
                ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) },
                ColumnSpacing = 12,
                Padding = phone ? new Thickness(0) : new Thickness(0, 10)
            };
            var name = new Label
            {
                Text = GetDisplayLabel(field.Field.Label),
                FontSize = 13,
                VerticalOptions = LayoutOptions.Center
            };
            name.SetDynamicResource(Label.TextColorProperty, phone ? "SheetText" : "TextPrimary");
            row.Add(name, 0);

            if (!canSave)
            {
                var action = new Button { Text = "Заполнить", FontSize = 13 };
                action.SetDynamicResource(VisualElement.BackgroundColorProperty, phone ? "SheetBg" : "SecondaryAction");
                action.SetDynamicResource(Button.TextColorProperty, phone ? "SheetText" : "TextPrimary");
                action.SetDynamicResource(Button.BorderColorProperty, phone ? "SheetStroke" : "CardStroke");
                action.BorderWidth = 1;
                SemanticProperties.SetDescription(action, $"Заполнить поле «{name.Text}»");
                action.Clicked += async (_, _) => await FocusFieldAsync(field);
                row.Add(action, 1);
            }
            else if (phone && !IsEmpty(field))
            {
                var checkedIcon = new IconView { Icon = "clipboard-check", IconColor = "SheetSuccessText", Size = 16 };
                SemanticProperties.SetDescription(checkedIcon, "Заполнено");
                row.Add(checkedIcon, 1);
            }
            else
            {
                bool empty = IsEmpty(field);
                var status = new Label { Text = empty ? "Пропущено" : "Заполнено", FontSize = 12 };
                status.SetDynamicResource(Label.TextColorProperty, empty ? phone ? "SheetSecondary" : "TextSecondary" : "SuccessText");
                row.Add(status, 1);
            }

            ReviewFields.Children.Add(row);
            if (!phone)
            {
                var divider = new BoxView { HeightRequest = 1 };
                divider.SetDynamicResource(BoxView.ColorProperty, "Divider");
                ReviewFields.Children.Add(divider);
            }
        }

        _stage = DocumentStage.Review;
        _showDocumentTab = false;
        ApplyLayout();
#if WINDOWS
        Dispatcher.Dispatch(() =>
        {
            if (ReviewSurface.IsVisible && ReviewContinue.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.Button button)
                button.Focus(Microsoft.UI.Xaml.FocusState.Keyboard);
        });
#endif
    }

    private async void OnReviewContinueClicked(object? sender, EventArgs e)
    {
        if (_template is null)
            return;
        if (_fields.Any(IsMissingRequiredValue))
        {
            await FocusFirstMissingAsync();
            return;
        }
        FileNameEntry.Text = ExportService.DefaultFileName(_template);
        ExportDetails.IsVisible = false;
        UpdateExportAppearance();
        _stage = DocumentStage.Export;
        _showDocumentTab = false;
        ApplyLayout();
    }

    // =====================================================================
    //  ЭКСПОРТ
    // =====================================================================

    private void OnExportDetailsClicked(object? sender, EventArgs e) => ExportDetails.IsVisible = !ExportDetails.IsVisible;

    private void UpdateExportAppearance()
    {
        bool preferPdf = PdfExportRow.IsVisible && SettingsService.PreferPdf;
        StyleExportAction(DocxExportRow, !preferPdf);
        StyleExportAction(PdfExportRow, preferPdf);
    }

    private static void StyleExportAction(Button button, bool primary)
    {
        bool phone = DeviceInfo.Platform == DevicePlatform.Android;
        button.SetDynamicResource(VisualElement.BackgroundColorProperty, primary ? "ActionBg" : phone ? "SheetBg" : "SecondaryAction");
        button.SetDynamicResource(Button.TextColorProperty, primary ? "ActionText" : phone ? "SheetText" : "TextPrimary");
        button.SetDynamicResource(Button.BorderColorProperty, phone ? "SheetStroke" : "CardStroke");
        button.BorderWidth = primary ? 0 : 1;
    }

    private async void OnFormattingClicked(object? sender, EventArgs e)
    {
        if (FormattingPanel.IsVisible)
            FormattingPanel.IsVisible = false;
        else
            await ShowFormattingAsync();
    }

    private async Task ShowFormattingAsync()
    {
        FormattingPanel.IsVisible = true;
        // Дождаться пересчёта размеров прокручиваемой формы после раскрытия панели.
        await Task.Delay(100);
        if (FormattingPanel.IsVisible)
            await FormScroll.ScrollToAsync(FormattingPanel, ScrollToPosition.Start, true);
    }

    private void OnFormattingResetClicked(object? sender, EventArgs e) => ResetFormatting();

    private void ResetFormatting()
    {
        var original = _templateFormatting;
        _loadingFormatting = true;
        try
        {
            FormatFont.ItemsSource = new[] { original?.FontFamily is { } font ? $"{font} (шаблон)" : "Шрифт шаблона", "Times New Roman", "Arial" };
            FormatSpacing.ItemsSource = new[] { original?.LineSpacing is { } spacing ? $"{FormatNumber(spacing)} (шаблон)" : "Интервал шаблона", "Одинарный", "1,15", "Полуторный", "Двойной" };
            string alignment = _templateAlignmentLabel ?? (original?.Alignment switch
            {
                TextAlignment.Center => "По центру",
                TextAlignment.End => "Вправо",
                TextAlignment.Start => "Влево",
                _ => "Выравнивание шаблона",
            });
            FormatAlignment.ItemsSource = new[] { $"{alignment} (исходное)", "Влево", "По центру", "Вправо" };
            FormatLeft.Text = FormatNumber(original?.LeftMm);
            FormatRight.Text = FormatNumber(original?.RightMm);
            FormatTop.Text = FormatNumber(original?.TopMm);
            FormatBottom.Text = FormatNumber(original?.BottomMm);
            FormatIndent.Text = FormatNumber(original?.FirstLineMm);
            FormatSize.Text = FormatNumber(original?.FontSize);
            FormatFont.SelectedIndex = FormatSpacing.SelectedIndex = FormatAlignment.SelectedIndex = 0;
        }
        finally
        {
            _loadingFormatting = false;
        }
        UpdateFormatting();
    }

    private static string FormatNumber(double? value) => value?.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture) ?? "";

    private void OnFormattingChanged(object? sender, EventArgs e)
    {
        if (!_loadingFormatting && FormattingError is not null)
            UpdateFormatting();
    }

    private void UpdateFormatting()
    {
        bool invalid = false;
        double? Read(Entry input, double? original, double min, double max)
        {
            if (string.IsNullOrWhiteSpace(input.Text))
                return null;
            if (double.TryParse(input.Text.Trim().Replace(',', '.'),
                    System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint,
                    System.Globalization.CultureInfo.InvariantCulture, out double value))
            {
                if (original is { } baseline && Math.Abs(value - Math.Round(baseline, 2)) < 0.00001)
                    return null;
                if (value >= min && value <= max)
                    return value;
            }

            invalid = true;
            return null;
        }

        var initial = _templateFormatting;
        var formatting = new DocumentFormatting(
            Read(FormatLeft, initial?.LeftMm, 0, 60), Read(FormatRight, initial?.RightMm, 0, 60),
            Read(FormatTop, initial?.TopMm, 0, 60), Read(FormatBottom, initial?.BottomMm, 0, 60),
            FormatFont.SelectedIndex > 0 ? FormatFont.SelectedItem as string : null,
            Read(FormatSize, initial?.FontSize, 8, 32),
            FormatSpacing.SelectedIndex switch { 1 => 1, 2 => 1.15, 3 => 1.5, 4 => 2, _ => null },
            Read(FormatIndent, initial?.FirstLineMm, 0, 30),
            FormatAlignment.SelectedIndex switch { 1 => TextAlignment.Start, 2 => TextAlignment.Center, 3 => TextAlignment.End, _ => null });

        FormattingError.IsVisible = invalid;
        if (invalid)
            return;

        _formatting = formatting == new DocumentFormatting(null, null, null, null, null, null, null, null, null)
            ? null : formatting;
        InvalidatePreview();
        QueueRender();
    }

    private void CloseExport()
    {
        _stage = DocumentStage.Review;
        _showDocumentTab = false;
        ApplyLayout();
    }

    // Нажатие на саму шторку не должно её закрывать (жест перехватывает нажатие у подложки)
    // Имя файла из поля в шторке (с заменой запрещённых символов)
    private string ExportName()
        => ExportService.SafeFileName(FileNameEntry.Text, ExportService.DefaultFileName(_template!));

    private async void OnExportDocxTapped(object? sender, EventArgs e)
    {
        if (_template is null)
            return;

        try
        {
            var draftId = _draftId;
            var exported = new Dictionary<string, string>(_values);
            var result = await ExportService.SaveDocxAsync(_template, exported, ExportName(), _formatting);
            if (result is null)
                return;

            await DraftStore.Recovery.ExportedAsync(draftId, exported);
            CloseExport();
            HapticHelper.Success();
            Toast.Show("Документ Word сохранён", "file");
            await ExportService.AfterSaveAsync(result);
        }
        catch (Exception ex)
        {
            await Dialogs.AlertAsync("Не удалось сохранить", ex.Message, DialogKind.Danger);
        }
    }

    // «Поделиться»: файл тоже сохраняется (по тем же правилам), затем открывается системное окно отправки
    private async void OnExportShareTapped(object? sender, EventArgs e)
    {
        if (_template is null)
            return;

        try
        {
            var draftId = _draftId;
            var exported = new Dictionary<string, string>(_values);
            var result = await ExportService.SaveDocxAsync(_template, exported, ExportName(), _formatting);
            if (result is null)
                return;

            await DraftStore.Recovery.ExportedAsync(draftId, exported);
            CloseExport();
            HapticHelper.Click();
            Toast.Show("Файл готов к отправке", "share");
            await ExportService.ShareFileAsync(result.FilePath);
        }
        catch (Exception ex)
        {
            await Dialogs.AlertAsync("Не удалось поделиться", ex.Message, DialogKind.Danger);
        }
    }

    // PDF: локальный экспорт через движок текущей платформы.
    private async void OnExportPdfTapped(object? sender, EventArgs e)
    {
        if (_template is null)
            return;

        try
        {
            var draftId = _draftId;
            var exported = new Dictionary<string, string>(_values);
            var result = await ExportService.SavePdfAsync(_template, exported, ExportName(), _formatting);
            if (result is null)
                return;

            await DraftStore.Recovery.ExportedAsync(draftId, exported);
            CloseExport();
            HapticHelper.Success();
            Toast.Show("Документ PDF сохранён", "file");
            await ExportService.AfterSaveAsync(result);
        }
        catch (Exception ex)
        {
            await Dialogs.AlertAsync("Не удалось сохранить PDF", ex.Message, DialogKind.Danger);
        }
    }

    // =====================================================================

    private void InvalidatePreview()
    {
        _previewPdf = null;
        _previewPage = null;
        _renderedWidth = 0;
    }

    private void OnPreviousPreviewClicked(object? sender, EventArgs e)
    {
        if (_previewIndex <= 0)
            return;
        _previewIndex--;
        QueueRender();
    }

    private void OnNextPreviewClicked(object? sender, EventArgs e)
    {
        if (_previewPage is not { } page || _previewIndex + 1 >= page.Count)
            return;
        _previewIndex++;
        QueueRender();
    }

    private async void QueueRender()
    {
        _previewRequest?.Cancel();
        if (!_pageActive || (!SidePanel.IsVisible && _stage != DocumentStage.Export) || _template is not { } template)
            return;

        var request = new CancellationTokenSource();
        _previewRequest = request;
        var token = request.Token;
        try
        {
            await Task.Delay(180, token);
            double width = PreviewWidth;
            if (width <= 0)
                return;

            if (_previewPage is { } cached && cached.Index == _previewIndex)
            {
                ShowPdfPage(cached, width);
                return;
            }

            if (template.Id == OfficialForms.ExtractId)
            {
                ShowTextPreview(width);
                return;
            }

            await _previewGate.WaitAsync(token);
            try
            {
                PreviewInfo.Text = "Обновление…";
                int index = _previewIndex;
                var formatting = _formatting;
                var values = new Dictionary<string, string>(_values);
                var pdf = _previewPdf ?? await Task.Run(() =>
                {
                    using var stream = new MemoryStream();
                    PdfExportService.GeneratePdf(template, values, stream, formatting);
                    return stream.ToArray();
                }, token);
                token.ThrowIfCancellationRequested();

                var page = await PdfPagePreview.RenderAsync(pdf, index, token);
                token.ThrowIfCancellationRequested();
                _previewPdf = pdf;
                _previewPage = page;
                _previewIndex = page.Index;
                ShowPdfPage(page, PreviewWidth);
            }
            finally
            {
                _previewGate.Release();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"PDF preview: {ex.GetType().Name}");
            if (!token.IsCancellationRequested && PreviewWidth > 0)
                ShowTextPreview(PreviewWidth);
        }
        finally
        {
            if (ReferenceEquals(_previewRequest, request))
                _previewRequest = null;
            request.Dispose();
        }
    }

    private bool FitPreview => _fitPreviewOverride ?? SettingsService.FitPreviewPage;

    private async void OnPreviewZoomClicked(object? sender, EventArgs e)
    {
        _fitPreviewOverride = !FitPreview;
        QueueRender();
        await PreviewViewport.ScrollToAsync(0, 0, false);
    }

    private double PreviewWidth
    {
        get
        {
            double ratio = _previewPage is { } page ? page.Width / page.Height : 210.0 / 297;
            // На вкладке сохранения размер и число страниц нужны до открытия предпросмотра.
            if (!SidePanel.IsVisible && _stage == DocumentStage.Export)
                return Math.Max(1, Body.Width - 58);
            double width = SidePanel.Width - 28;
            if (FitPreview)
            {
                double height = PreviewViewport.Height > 0 ? PreviewViewport.Height - 20 : SidePanel.Height - 64;
                double fit = Math.Max(0, height * ratio);
                width = Math.Min(width, _isWide ? Math.Min(fit, 510) : fit);
            }
            return width;
        }
    }

    private void OnPanelSizeChanged(object? sender, EventArgs e)
    {
        PreviewHeading.IsVisible = DeviceInfo.Platform == DevicePlatform.WinUI && SidePanel.Width >= 490;
        double width = PreviewWidth;
        if (width > 0 && Math.Abs(width - _renderedWidth) >= 1)
            QueueRender();
    }

    private void ShowPdfPage(PdfPagePreview.Page page, double width)
    {
        PreviewZoom.IsVisible = DeviceInfo.Platform == DevicePlatform.WinUI;
        PreviewZoom.Text = FitPreview ? "По ширине" : "Весь лист";
        _renderedWidth = width;
        SideSheet.Padding = 0;
        SideSheet.WidthRequest = width;
        SideSheet.MinimumHeightRequest = 0;
        double height = width * page.Height / page.Width;
        if (SideSheet.Content is Image image && ReferenceEquals(image.BindingContext, page))
            image.HeightRequest = height;
        else
            SideSheet.Content = new Image
            {
                Source = ImageSource.FromStream(() => new MemoryStream(page.Image, writable: false)),
                BindingContext = page,
                Aspect = Aspect.AspectFit,
                HeightRequest = height,
                InputTransparent = true
            };

        PreviousPreviewPage.IsVisible = NextPreviewPage.IsVisible = page.Count > 1;
        PreviousPreviewPage.IsEnabled = page.Index > 0;
        NextPreviewPage.IsEnabled = page.Index + 1 < page.Count;
        double ratio = page.Width / page.Height;
        string size = Math.Abs(ratio - 8.5 / 11) < 0.015 ? "Letter"
            : Math.Abs(ratio - 210.0 / 297) < 0.015 ? "A4" : "PDF";
        PreviewInfo.Text = page.Count == 1 ? $"{size} · 1 страница" : $"{size} · {page.Index + 1} / {page.Count}";
        ExportPageSize.Text = size;
        ExportPageCount.Text = page.Count.ToString();
        MobileExportInfo.Text = PreviewInfoBelow.Text = PreviewInfo.Text;
    }

    private void ShowTextPreview(double width)
    {
        PreviewZoom.IsVisible = false;
        _renderedWidth = width;
        _font = Math.Clamp(width / 30, 10, 17);
        PreviewInfo.Text = "Текст шаблона";
        MobileExportInfo.Text = PreviewInfoBelow.Text = PreviewInfo.Text;
        ExportPageSize.Text = "—";
        ExportPageCount.Text = "—";
        PreviousPreviewPage.IsVisible = NextPreviewPage.IsVisible = false;

        SideSheet.WidthRequest = width;
        SideSheet.MinimumHeightRequest = width * 297 / 210;
        double cmScale = width / 21.0;
        SideSheet.Padding = new Thickness(
            (_formatting?.LeftMm / 10 ?? _activeRule?.Left.Cm ?? 3.0) * cmScale,
            (_formatting?.TopMm / 10 ?? _activeRule?.Top.Cm ?? 2.0) * cmScale,
            (_formatting?.RightMm / 10 ?? _activeRule?.Right.Cm ?? 1.5) * cmScale,
            (_formatting?.BottomMm / 10 ?? _activeRule?.Bottom.Cm ?? 2.0) * cmScale);
        SideSheet.Content = BuildSheet(width);
    }
    // Лист строится из абзацев самого шаблона: поля заменяются значениями или серыми подсказками
    private View BuildSheet(double w)
    {
        var stack = new VerticalStackLayout { Spacing = _font * 0.25 };

        if (_previewParas.Count == 0)
        {
            stack.Children.Add(new Label { Text = _template!.Title, TextColor = Ink, FontFamily = EffectiveFont });
            return stack;
        }

        foreach (var para in _previewParas)
        {
            if (para.Blank)
            {
                stack.Children.Add(new BoxView { HeightRequest = _font * 0.7, Color = Colors.Transparent });
                continue;
            }

            var spans = para.Parts
                .Select(part => part.FieldId is null ? T(part.Text) : Val(part.FieldId, part.Case))
                .ToArray();

            double fontSize = Math.Clamp(_font * (_formatting?.FontSize ?? para.Pt) / 14, 6, 42);
            if (_formatting?.FirstLineMm is > 0 and var indent)
            {
                int spaces = (int)Math.Round(indent * w / 210 / (fontSize / 4));
                if (spaces > 0)
                    spans = [T(new string('\u00a0', spaces)), ..spans];
            }

            var label = Para(_formatting?.Alignment ?? para.Align, spans);
            label.FontSize = fontSize;
            if (_formatting?.LineSpacing is { } lineSpacing)
                label.LineHeight = lineSpacing;
            if (para.Bold)
                label.FontAttributes |= FontAttributes.Bold;
            if (para.Italic)
                label.FontAttributes |= FontAttributes.Italic;

            stack.Children.Add(label);
        }

        return stack;
    }

    // ===== Помощники для листа =====

    private TemplateField? FieldOf(string id) => _template!.Fields.FirstOrDefault(f => f.Id == id);

    // В предпросмотре показываем состояние поля без подстановки примера.
    private Span Val(string id, FioCase fioCase = FioCase.Nominative)
    {
        _values.TryGetValue(id, out var v);

        if (!string.IsNullOrWhiteSpace(v))
        {
            var text = v.Trim();
            if (fioCase != FioCase.Nominative)
                text = RuFormat.DeclineFio(text, fioCase);
            return new Span { Text = text };
        }

        var field = FieldOf(id);
        if (field?.IsOptional == true)
            return new Span();

        return new Span
        {
            Text = $"[Не заполнено: {field?.Label ?? id}]",
            TextColor = GapText,
            BackgroundColor = GapBg,
        };
    }

    // Обычный текст
    private static Span T(string text) => new() { Text = text };

    // Абзац из кусочков (обычный текст и значения полей)
    private Label Para(TextAlignment align, params Span[] spans)
    {
        var formatted = new FormattedString();
        foreach (var s in spans)
            formatted.Spans.Add(s);

        return new Label
        {
            FormattedText = formatted,
            TextColor = Ink,
            FontFamily = EffectiveFont,
            FontSize = _font,
            HorizontalTextAlignment = align,
            LineBreakMode = LineBreakMode.WordWrap,
        };
    }

    private Label Heading(string text) => new()
    {
        Text = text,
        FontAttributes = FontAttributes.Bold,
        FontSize = _font + 2,
        CharacterSpacing = 1,
        HorizontalTextAlignment = TextAlignment.Center,
        TextColor = Ink,
        FontFamily = EffectiveFont,
        Margin = new Thickness(0, _font * 0.5, 0, 0),
    };

    // =====================================================================
    //  ИИ-ПОМОЩНИК: ЧАТ, ЗАПОЛНЕНИЕ ПОЛЕЙ И МАСКИРОВАНИЕ
    // =====================================================================

    private static Border CreateElaborateBadge()
    {
        var badge = new Border
        {
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 6 },
            Padding = new Thickness(6, 2),
            VerticalOptions = LayoutOptions.Center
        };
        badge.SetDynamicResource(VisualElement.BackgroundColorProperty, "IconBoxBg");
        badge.SetDynamicResource(Border.StrokeProperty, "BrandGreen");

        var lbl = new Label
        {
            Text = "✍️ Расписать",
            FontSize = 10.5,
            FontAttributes = FontAttributes.Bold,
            VerticalOptions = LayoutOptions.Center
        };
        lbl.SetDynamicResource(Label.TextColorProperty, "BrandGreen");
        badge.Content = lbl;
        return badge;
    }

    private void OpenChat(FieldUi field)
    {
        HapticHelper.Click();
        FieldValidationHelper.Mark(field.Box, field.Error, false);
        if (!ReferenceEquals(_generationField, field))
        {
            _chatRequestCts?.Cancel();
            _generationField = field;
            SelectChat(field);
        }

        ChatFieldLabel.Text = GetDisplayLabel(field.Field.Label);
        ChatMascot.Source = "gostik_help.png";
        _originalChatHeight = CompactChatHeight(Height, DeviceInfo.Platform == DevicePlatform.Android);
        ApplyChatCompactLayout();
        ChatOverlay.IsVisible = true;
        ChatSheet.TranslationY = 700;
        _ = ChatSheet.TranslateToAsync(0, 0, 250, Easing.CubicOut);
        ChatInput.Focus();
    }

    internal static double CompactChatHeight(double height, bool android)
    {
        double available = height > 0 ? height : 700;
        return android ? Math.Min(available, Math.Clamp(available * 0.75, 360, 520))
            : Math.Clamp(available - 24, 0, 560);
    }

    private void ApplyChatCompactLayout()
    {
        _isChatMaximized = false;
        ChatMaximizeIcon.Icon = "maximize";
        if (DeviceInfo.Platform == DevicePlatform.Android)
        {
            ChatSheet.HorizontalOptions = LayoutOptions.Fill;
            ChatSheet.VerticalOptions = LayoutOptions.End;
            ChatSheet.WidthRequest = -1;
            ChatSheet.MaximumWidthRequest = 700;
            ChatSheet.HeightRequest = _originalChatHeight;
            ChatSheet.Margin = new Thickness(0);
            ChatSheet.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle
            {
                CornerRadius = new CornerRadius(24, 24, 0, 0)
            };
        }
        else
        {
            ChatSheet.HorizontalOptions = LayoutOptions.End;
            ChatSheet.VerticalOptions = LayoutOptions.End;
            ChatSheet.WidthRequest = 490;
            ChatSheet.MaximumWidthRequest = 500;
            ChatSheet.HeightRequest = _originalChatHeight;
            ChatSheet.Margin = new Thickness(0, 0, 24, 24);
            ChatSheet.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle
            {
                CornerRadius = new CornerRadius(20)
            };
        }
    }

    private void ApplyChatMaximizedLayout()
    {
        _isChatMaximized = true;
        ChatMaximizeIcon.Icon = "minimize";
        ChatSheet.HorizontalOptions = LayoutOptions.Fill;
        ChatSheet.VerticalOptions = LayoutOptions.Fill;
        ChatSheet.WidthRequest = -1;
        ChatSheet.MaximumWidthRequest = double.PositiveInfinity;
        ChatSheet.HeightRequest = -1;
        if (DeviceInfo.Platform == DevicePlatform.Android)
        {
            ChatSheet.Margin = new Thickness(0);
            ChatSheet.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle
            {
                CornerRadius = new CornerRadius(0)
            };
        }
        else
        {
            ChatSheet.Margin = new Thickness(16, 12, 16, 16);
            ChatSheet.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle
            {
                CornerRadius = new CornerRadius(16)
            };
        }
    }

    private async void OnToggleChatMaximizeTapped(object? sender, TappedEventArgs e)
    {
        HapticHelper.Click();
        if (sender is VisualElement ve)
            await ve.AnimateBounceAsync();

        if (!_isChatMaximized)
        {
            _isChatMaximized = true;
            ChatMaximizeIcon.Icon = "minimize";
            ChatSheet.MaximumWidthRequest = double.PositiveInfinity;

            if (DeviceInfo.Platform == DevicePlatform.Android)
            {
                double startH = ChatSheet.Height > 0 ? ChatSheet.Height : _originalChatHeight;
                double endH = ChatOverlay.Height > 100 ? ChatOverlay.Height : (this.Height > 100 ? this.Height : 700);

                var anim = new Animation(v => ChatSheet.HeightRequest = v, startH, endH, Easing.CubicOut);
                anim.Commit(ChatSheet, "ChatMaximize", length: 250, finished: (_, __) =>
                {
                    ApplyChatMaximizedLayout();
                });
            }
            else
            {
                double startW = ChatSheet.Width > 0 ? ChatSheet.Width : 490;
                double startH = ChatSheet.Height > 0 ? ChatSheet.Height : _originalChatHeight;
                double endW = (ChatOverlay.Width > 100 ? ChatOverlay.Width : this.Width) - 32;
                double endH = (ChatOverlay.Height > 100 ? ChatOverlay.Height : this.Height) - 28;

                if (endW < 500) endW = 500;
                endH = Math.Max(1, endH);

                ChatSheet.HorizontalOptions = LayoutOptions.End;
                ChatSheet.VerticalOptions = LayoutOptions.End;

                var anim = new Animation();
                anim.Add(0, 1, new Animation(w => ChatSheet.WidthRequest = w, startW, endW, Easing.CubicOut));
                anim.Add(0, 1, new Animation(h => ChatSheet.HeightRequest = h, startH, endH, Easing.CubicOut));
                anim.Commit(ChatSheet, "ChatMaximize", length: 250, finished: (_, __) =>
                {
                    ApplyChatMaximizedLayout();
                });
            }
        }
        else
        {
            _isChatMaximized = false;
            ChatMaximizeIcon.Icon = "maximize";

            if (DeviceInfo.Platform == DevicePlatform.Android)
            {
                double startH = ChatSheet.Height > 0 ? ChatSheet.Height : 700;
                double endH = _originalChatHeight;

                var anim = new Animation(v => ChatSheet.HeightRequest = v, startH, endH, Easing.CubicOut);
                anim.Commit(ChatSheet, "ChatMinimize", length: 250, finished: (_, __) =>
                {
                    ApplyChatCompactLayout();
                });
            }
            else
            {
                double startW = ChatSheet.Width > 0 ? ChatSheet.Width : 800;
                double startH = ChatSheet.Height > 0 ? ChatSheet.Height : 700;
                double endW = 490;
                double endH = _originalChatHeight;

                ChatSheet.HorizontalOptions = LayoutOptions.End;
                ChatSheet.VerticalOptions = LayoutOptions.End;
                ChatSheet.Margin = new Thickness(0, 0, 24, 24);

                var anim = new Animation();
                anim.Add(0, 1, new Animation(w => ChatSheet.WidthRequest = w, startW, endW, Easing.CubicOut));
                anim.Add(0, 1, new Animation(h => ChatSheet.HeightRequest = h, startH, endH, Easing.CubicOut));
                anim.Commit(ChatSheet, "ChatMinimize", length: 250, finished: (_, __) =>
                {
                    ApplyChatCompactLayout();
                });
            }
        }
    }

    private CancellationTokenSource? _chatRequestCts;

    private void OnCancelChatRequestTapped(object? sender, EventArgs e)
    {
        HapticHelper.Click();
        _chatRequestCts?.Cancel();
    }

    private async void OnCloseChatTapped(object? sender, TappedEventArgs e)
    {
        HapticHelper.Click();
        _chatRequestCts?.Cancel();

        await ChatSheet.TranslateToAsync(0, 700, 200, Easing.CubicIn);
        ChatOverlay.IsVisible = false;
        ApplyChatCompactLayout();
    }

    private async void OnChatOverlayBackgroundTapped(object? sender, TappedEventArgs e)
    {
        _chatRequestCts?.Cancel();

        await ChatSheet.TranslateToAsync(0, 700, 200, Easing.CubicIn);
        ChatOverlay.IsVisible = false;
        ApplyChatCompactLayout();
    }

    private void OnChatSheetTapped(object? sender, TappedEventArgs e)
    {
        // Предотвращаем закрытие шторки при клике на саму панель
    }

    private async void OnSendMessageTapped(object? sender, EventArgs e)
    {
        await SendChatMessageAsync();
    }

    private async Task SendChatMessageAsync(ChatVariant? regenerate = null, ChatRequest? retry = null,
        Button? retryButton = null)
    {
        var panel = _panel;
        var chat = panel.Chat;
        var message = retry?.Message ?? regenerate?.Request.Message ?? chat.Draft.Trim();
        var field = _generationField;
        if (string.IsNullOrWhiteSpace(message) || field?.Field.TextGeneration is not { } kind ||
            _chatRequestCts is not null || _consentDialogOpen)
            return;

        if (regenerate is not null && (chat.Pending is not null || !string.IsNullOrWhiteSpace(chat.Draft)))
        {
            Toast.Show("Завершите текущий запрос перед повторной генерацией.", "alert");
            return;
        }
        var prompt = retry ?? regenerate?.Request ?? chat.Compose(IsRevisionRequest(message));
        var description = prompt.Message;
        if (description.Length > TextGenerationService.MaxMessageLength)
        {
            AddErrorMessageBubble("Опишите ситуацию короче, чтобы отправить запрос.");
            return;
        }

        var previousText = prompt.PreviousText;

        var service = TextGenerationService.Instance;
        TextGenerationService.PreparedRequest[] batch;
        _consentDialogOpen = true;
        try
        {
            batch = Enumerable.Range(0, regenerate is null && retry is null ? prompt.Options.Count : 1)
                .Select(i => service.PrepareRequest(description, kind, previousText, prompt.Options, prompt.Index + i)).ToArray();
            var prepared = batch[0];
            if (GenerationQuality.Clarify(prepared.Payload) is { } clarification)
            {
                chat.Ask(prompt);
                ChatInput.Text = string.Empty;
                RefreshChatControls();
                AddUserMessageBubble(message);
                AddBotMessageBubble(clarification);
                RevealReply(panel);
                return;
            }
            var firstUse = !SettingsService.TextGenerationConsentAccepted;
            var preview = "Проверьте текст перед отправкой. Маскирование может пропустить отдельные сведения.\n\n" +
                $"Сообщение\n{prepared.Payload.Message}";
            if (prepared.Payload.PreviousText is { } revision)
                preview += $"\n\nПредыдущий вариант\n{revision}";
            if (batch.Length > 1)
            {
                preview = $"Запросов: {batch.Length}. Один и тот же текст будет отправлен для каждой формулировки. Ответы могут совпасть.\n\n" + preview;
                foreach (var extra in batch.Skip(1))
                    preview += $"\n\nСледующая задача{extra.Payload.Message[extra.Payload.OriginalMessage!.Length..]}";
            }

            if (!await Dialogs.ConfirmAsync("Запрос к облачному помощнику", preview,
                firstUse ? "Разрешить и отправить" : "Отправить", DialogKind.Info))
                return;
            if (!ChatOverlay.IsVisible || !ReferenceEquals(_generationField, field))
                return;
            if (firstUse)
                SettingsService.TextGenerationConsentAccepted = true;
        }
        catch (AiAssistantException ex)
        {
            AddErrorMessageBubble(ex.Message);
            RevealReply(panel);
            return;
        }
        finally
        {
            _consentDialogOpen = false;
        }

        using var request = new CancellationTokenSource();
        _chatRequestCts = request;
        if (retryButton is not null)
            panel.Messages.Children.Remove(retryButton);
        ChatInput.IsReadOnly = true;
        AddUserMessageBubble(message);
        RevealReply(panel);
        TypingIndicator.IsVisible = true;
        ChatMascot.Source = "gostik_create.png";
        SendButton.IsEnabled = false;
        View? replyAnchor = null;
        var failedIndex = prompt.Index;
        try
        {
            var received = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < batch.Length; i++)
            {
                failedIndex = prompt.Index + i;
                var result = await service.SendPreparedAsync(batch[i], request.Token);
                request.Token.ThrowIfCancellationRequested();
                if (!ReferenceEquals(_generationField, field) || !_fields.Contains(field))
                    return;

                if (result.Question is { } question)
                {
                    chat.Ask(prompt);
                    ChatInput.Text = string.Empty;
                    AddBotMessageBubble(question);
                    replyAnchor = null;
                    return;
                }

                var text = result.Text!;
                if (!received.Add(text)) continue;
                var variant = chat.Add(prompt with { Index = prompt.Index + i }, text, regenerate);
                ChatInput.Text = string.Empty;
                var title = prompt.Options.IsComment ? "Комментарий" : "Вариант";
                var anchor = ChatCaption($"Гостік · {title} {chat.Variants.Count}");
                replyAnchor ??= anchor;
                panel.Anchors.Add(anchor);
                ChatMessagesStack.Add(anchor);
                AddBotMessageBubble(text);
                if (!prompt.Options.IsComment)
                    AddTextInsertionAction(field, text);
                AddVariantTools(variant);
                RevealReply(panel, anchor);
            }
            if (received.Count < batch.Length)
                AddBotMessageBubble("Совпадающие ответы показаны один раз.");
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            replyAnchor = null;
            if (ReferenceEquals(panel, _panel))
                AddBotMessageBubble("Генерация остановлена.");
        }
        catch (AiAssistantException ex)
        {
            replyAnchor = null;
            if (request.IsCancellationRequested || !ReferenceEquals(_generationField, field))
                return;
            AddErrorMessageBubble(ex.Message);
            if (ex.CanRetry)
            {
                var failed = prompt with { Index = failedIndex };
                var snapshot = chat.RetryState;
                var button = new Button { Text = "Повторить запрос", HorizontalOptions = LayoutOptions.Start };
                button.Clicked += async (_, _) =>
                {
                    if (!ReferenceEquals(panel, _panel) || _chatRequestCts is not null || _consentDialogOpen)
                        return;
                    if (chat.RetryState != snapshot)
                    {
                        Toast.Show("Чат изменился. Отправьте текущий текст.", "alert");
                        return;
                    }
                    await SendChatMessageAsync(regenerate, failed, button);
                };
                ChatMessagesStack.Add(button);
            }
        }
        finally
        {
            _chatRequestCts = null;
            TypingIndicator.IsVisible = false;
            if (ReferenceEquals(panel, _panel))
                ChatMascot.Source = replyAnchor is null ? "gostik_help.png" : "gostik_idea.png";
            ChatInput.IsReadOnly = false;
            RefreshChatControls();
            RevealReply(panel, replyAnchor);
        }
    }

    private static bool IsRevisionRequest(string message) => System.Text.RegularExpressions.Regex.IsMatch(
        message,
        @"^(?:сделай\s+(?:его\s+|текст\s+)?(?:короче|длиннее|официальнее|проще)|сократи|перефразируй|перепиши|убери|измени|shorten|rewrite|rephrase)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private void AddTextInsertionAction(FieldUi field, string text)
    {
        // Даже корректный ответ сервера может содержать неподтверждённые факты.
        string? previousText = null;
        bool inserted = false;
        string InsertLabel() => string.IsNullOrWhiteSpace(field.Input.Text) ? "Вставить текст" : "Заменить текст";

        var action = new Button
        {
            Text = InsertLabel(),
            HorizontalOptions = LayoutOptions.Start,
        };
        action.Clicked += async (_, _) =>
        {
            if (!ReferenceEquals(_generationField, field) || !_fields.Contains(field))
                return;

            var currentText = field.Input.Text;
            if (inserted && string.Equals(currentText, text, StringComparison.Ordinal))
            {
                field.Input.Text = previousText;
                inserted = false;
                action.Text = InsertLabel();
                return;
            }

            if (inserted)
            {
                inserted = false;
                action.Text = InsertLabel();
                return;
            }

            action.IsEnabled = false;
            try
            {
                if (!string.IsNullOrWhiteSpace(currentText) && !await Dialogs.ConfirmAsync(
                    "Заменить введённый текст?", "В поле будет вставлен вариант из чата.", "Заменить"))
                    return;
                if (!ReferenceEquals(_generationField, field) || !_fields.Contains(field) ||
                    !string.Equals(field.Input.Text, currentText, StringComparison.Ordinal))
                    return;

                previousText = currentText;
                field.Input.Text = text;
                inserted = true;
                action.Text = "Отменить вставку";
            }
            finally
            {
                action.IsEnabled = true;
            }
        };
        var edit = new Button { Text = "Править этот вариант", HorizontalOptions = LayoutOptions.Start };
        edit.Clicked += (_, _) =>
        {
            if (!ReferenceEquals(_generationField, field) || _chatRequestCts is not null)
                return;

            _panel.Chat.Select(text);
            RefreshChatControls();
            ChatInput.Focus();
        };
        ChatMessagesStack.Children.Add(new FlexLayout
        {
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            Children = { action, edit }
        });
    }

    private void AddUserMessageBubble(string text)
    {
        var caption = ChatCaption("Вы");
        caption.HorizontalOptions = LayoutOptions.End;
        ChatMessagesStack.Add(caption);
        var label = new Label
        {
            Text = text,
            FontSize = 13.5,
            LineBreakMode = LineBreakMode.WordWrap
        };
        label.SetDynamicResource(Label.TextColorProperty, "ActionText");

        var border = new Border
        {
            HorizontalOptions = LayoutOptions.End,
            MaximumWidthRequest = 480,
            Padding = new Thickness(14, 10),
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(16, 16, 2, 16) }
        };
        border.SetDynamicResource(VisualElement.BackgroundColorProperty, "ActionBg");
        border.Content = label;

        ChatMessagesStack.Children.Add(border);
    }

    private void AddBotMessageBubble(string text)
    {
        var label = new Label
        {
            Text = text,
            FontSize = 13.5,
            LineBreakMode = LineBreakMode.WordWrap
        };
        label.SetDynamicResource(Label.TextColorProperty, "TextPrimary");

        var border = new Border
        {
            HorizontalOptions = LayoutOptions.Start,
            MaximumWidthRequest = 480,
            Padding = new Thickness(14, 10),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(16, 16, 16, 2) }
        };
        border.SetDynamicResource(VisualElement.BackgroundColorProperty, "CardBg");
        border.SetDynamicResource(Border.StrokeProperty, "CardStroke");
        border.Content = label;

        ChatMessagesStack.Children.Add(border);
    }

    private void AddErrorMessageBubble(string text)
    {
        var label = new Label
        {
            Text = text,
            FontSize = 12.5,
            LineBreakMode = LineBreakMode.WordWrap
        };

        var border = new Border
        {
            HorizontalOptions = LayoutOptions.Start,
            MaximumWidthRequest = 480,
            Padding = new Thickness(12, 9),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(14) },
            Content = label
        };
        label.SetDynamicResource(Label.TextColorProperty, "BadColor");
        border.SetDynamicResource(Border.StrokeProperty, "ErrorOutline");
        border.SetDynamicResource(VisualElement.BackgroundColorProperty, "BadSoftBg");

        ChatMessagesStack.Children.Add(border);
    }

    /// <summary>Закрыть открытый чат или окно экспорта.</summary>
    public bool TryDismissOverlays()
    {
        if (ChatOverlay.IsVisible)
        {
            _chatRequestCts?.Cancel();
            ChatOverlay.IsVisible = false;
            ApplyChatCompactLayout();
            return true;
        }

        if (!_isWide && _showDocumentTab && DeviceInfo.Platform == DevicePlatform.WinUI)
        {
            OnStageTabClicked(null, EventArgs.Empty);
            return true;
        }

        if (_stage == DocumentStage.Export)
        {
            CloseExport();
            return true;
        }

        if (_stage == DocumentStage.Review || (!_isWide && _showDocumentTab))
        {
            OnFormTabClicked(null, EventArgs.Empty);
            return true;
        }

        return false;
    }

    protected override bool OnBackButtonPressed()
        => TryDismissOverlays() || base.OnBackButtonPressed();
}

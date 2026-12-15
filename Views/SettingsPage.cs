/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Экран основных настроек, персонализации цветов, фонов и скругления интерфейса
 * СОДЕРЖИМОЕ: SettingsPage
 * ЗАВИСИМОСТИ: GosTek.ThemeService, GosTek.SettingsService, GosTek.Views.Controls, GosTek.Views.SettingsOverlay
 * ==============================================================================
 */
using GosTek.Services;
using GosTek.Views.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Layouts;

namespace GosTek.Views;

public sealed class SettingsPage : ContentPage
{
    private readonly ChoiceField _theme;
    private readonly ChoiceField _preview;
    private readonly ChoiceField _format;
    private readonly ChoiceField _help;
    private readonly ChoiceField _mascotAnim;

    private readonly List<(ThemeAccentPreset Preset, Border Box, Border Dot, Label Text)> _accentChips = new();
    private readonly List<(ThemeSurfacePreset Preset, Border Box, Label Text)> _surfaceChips = new();
    private readonly List<(ThemeCornerPreset Preset, Border Box, Label Text)> _cornerChips = new();

    private readonly Border _customColorPanel;
    private readonly Border _customPreviewBox;
    private readonly Entry _hexEntry;
    private readonly Slider _hueSlider;
    private readonly Slider _satSlider;
    private readonly Slider _litSlider;
    private readonly Label _hslReadout;
    private readonly Button _resetAppearanceBtn;

    private bool _syncing;
    private bool _draggingSlider;
    private long _lastLiveApplyMs;

    public SettingsPage()
    {
        Title = "Настройки";
        Shell.SetNavBarIsVisible(this, false);
        Shell.SetTabBarIsVisible(this, false);
        SetDynamicResource(BackgroundProperty, "WorkspaceBrush");

        bool desktop = DeviceInfo.Platform == DevicePlatform.WinUI;
        var body = new VerticalStackLayout
        {
            Padding = desktop ? new Thickness(38, 42, 38, 28) : new Thickness(16, 22, 16, 24),
            Spacing = 20
        };

        var heading = new VerticalStackLayout { Spacing = 8 };
        var title = new Label { Text = "Настройки" };
        title.SetDynamicResource(StyleProperty, "SectionHeading");
        heading.Add(title);
        heading.Add(Text("Оформление, цвета интерфейса, помощник и параметры документов.", 15, "TextSecondary"));
        body.Add(heading);

        // ===== КАРТОЧКА 1: ОСНОВНЫЕ ПАРАМЕТРЫ =====
        var rows = new VerticalStackLayout();
        _theme = AddRow(rows, "silhouette_settings", "Тема", "Светлый или тёмный режим интерфейса.",
            ["Белая тема", "Тёмная тема"], index =>
                ThemeService.SetMode(index == 0 ? ThemeMode.Light : ThemeMode.Dark));
        _preview = AddRow(rows, "silhouette_preview", "Предпросмотр", "Размер страницы при открытии документа.",
            ["Страница целиком", "По ширине"], index => SettingsService.FitPreviewPage = index == 0);
        _format = AddRow(rows, "silhouette_save", "Формат сохранения", "Формат файла, предложенный по умолчанию.",
            ["PDF", "DOCX"], index => SettingsService.PreferPdf = index == 0);
        _help = AddRow(rows, "silhouette_help", "Помощник «Гостік»", "Подсказки о незаполненных полях.",
            ["Включён", "Выключен"], index => SettingsService.ShowFieldHelp = index == 0);
        _mascotAnim = AddRow(rows, "sliders", "Анимация Гостіка", "Плавное движение персонажа на экранах.",
            ["Включена", "Отключена"], index => SettingsService.MascotAnimationEnabled = index == 0,
            withDivider: false);

        body.Add(WrapInCard(rows, desktop ? new Thickness(20, 6, 20, 8) : new Thickness(14, 4, 14, 6)));

        // ===== КАРТОЧКА 2: ЦВЕТА И ОФОРМЛЕНИЕ =====
        var appearanceStack = new VerticalStackLayout { Spacing = 14 };
        appearanceStack.Add(Text("Цвета и оформление", 18, "TextPrimary", bold: true));
        appearanceStack.Add(Text("Настройте акцентный цвет, оттенок фона и скругление кнопок под себя.", 13.5, "TextSecondary"));

        // 1. Акцентный цвет
        appearanceStack.Add(Text("Акцентный цвет (кнопки и выделения)", 14, "TextPrimary", bold: true));
        var accentFlow = CreateWrapFlow();
        foreach (var preset in ThemeService.AccentPresets)
        {
            var dot = new Border
            {
                WidthRequest = 14,
                HeightRequest = 14,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 4 },
                InputTransparent = true,
                VerticalOptions = LayoutOptions.Center
            };
            dot.SetDynamicResource(Border.StrokeProperty, "CardStroke");

            var lbl = Text(preset.Title, 13, "TextPrimary");
            lbl.InputTransparent = true;
            lbl.VerticalOptions = LayoutOptions.Center;

            var content = new HorizontalStackLayout
            {
                Spacing = 7,
                VerticalOptions = LayoutOptions.Center,
                InputTransparent = true,
                Children = { dot, lbl }
            };

            var box = CreateOptionChip(content, () => ThemeService.SetAccentPreset(preset.Preset));
            accentFlow.Children.Add(box);
            _accentChips.Add((preset.Preset, box, dot, lbl));
        }

        // Чип «Свой цвет»
        var customDot = new Border
        {
            WidthRequest = 14,
            HeightRequest = 14,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 7 },
            InputTransparent = true,
            VerticalOptions = LayoutOptions.Center
        };
        customDot.SetDynamicResource(Border.StrokeProperty, "CardStroke");
        var customLbl = Text("Свой цвет…", 13, "TextPrimary");
        customLbl.InputTransparent = true;
        customLbl.VerticalOptions = LayoutOptions.Center;
        var customBox = CreateOptionChip(
            new HorizontalStackLayout
            {
                Spacing = 7,
                VerticalOptions = LayoutOptions.Center,
                InputTransparent = true,
                Children = { customDot, customLbl }
            },
            () => ThemeService.SetCustomAccentHex(ThemeService.CustomAccentHex, persist: true));
        accentFlow.Children.Add(customBox);
        _accentChips.Add((ThemeAccentPreset.Custom, customBox, customDot, customLbl));
        appearanceStack.Add(accentFlow);

        // 2. Панель подбора своего HEX/HSL цвета
        _customPreviewBox = new Border
        {
            WidthRequest = 42,
            HeightRequest = 38,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 8 }
        };
        _customPreviewBox.SetDynamicResource(Border.StrokeProperty, "CardStroke");

        _hexEntry = new Entry
        {
            Placeholder = "#0D6B57",
            MaxLength = 7,
            FontSize = 14,
            WidthRequest = 112,
            MinimumHeightRequest = 38
        };
        _hexEntry.StyleClass = new[] { "FieldEntry" };
        var hexBox = new Border { StyleClass = new[] { "FieldBox" }, Padding = new Thickness(10, 0), Content = _hexEntry };

        var applyHexBtn = new Button { Text = "Применить HEX", FontSize = 13, Padding = new Thickness(12, 6) };
        applyHexBtn.Clicked += (_, _) => ApplyTypedHex();
        _hexEntry.Completed += (_, _) => ApplyTypedHex();

        var hexRow = new HorizontalStackLayout
        {
            Spacing = 8,
            Children = { _customPreviewBox, hexBox, applyHexBtn }
        };

        _hslReadout = Text("", 12.5, "TextSecondary");
        _hueSlider = CreateColorSlider(0, 360, 167);
        _satSlider = CreateColorSlider(10, 100, 78);
        _litSlider = CreateColorSlider(18, 82, 24);

        WireSlider(_hueSlider);
        WireSlider(_satSlider);
        WireSlider(_litSlider);

        _customColorPanel = new Border
        {
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Padding = new Thickness(14, 12),
            IsVisible = false,
            Content = new VerticalStackLayout
            {
                Spacing = 10,
                Children =
                {
                    new HorizontalStackLayout
                    {
                        Spacing = 10,
                        Children = { Text("Подбор оттенка", 13.5, "TextPrimary", bold: true), _hslReadout }
                    },
                    hexRow,
                    CreateSliderRow("Оттенок", _hueSlider),
                    CreateSliderRow("Насыщенность", _satSlider),
                    CreateSliderRow("Яркость", _litSlider),
                }
            }
        };
        _customColorPanel.SetDynamicResource(BackgroundColorProperty, "PageBg");
        _customColorPanel.SetDynamicResource(Border.StrokeProperty, "CardStroke");
        appearanceStack.Add(_customColorPanel);

        // 3. Фон и панели
        appearanceStack.Add(Text("Оттенок фона и панелей", 14, "TextPrimary", bold: true));
        var surfaceFlow = CreateWrapFlow();
        foreach (var sp in ThemeService.SurfacePresets)
        {
            var lbl = Text(sp.Title, 13, "TextPrimary");
            lbl.InputTransparent = true;
            var box = CreateOptionChip(lbl, () => ThemeService.SetSurfacePreset(sp.Preset));
            surfaceFlow.Children.Add(box);
            _surfaceChips.Add((sp.Preset, box, lbl));
        }
        appearanceStack.Add(surfaceFlow);

        // 4. Скругление кнопок
        appearanceStack.Add(Text("Скругление кнопок", 14, "TextPrimary", bold: true));
        var cornerFlow = CreateWrapFlow();
        foreach (var cp in ThemeService.CornerPresets)
        {
            var lbl = Text(cp.Title, 13, "TextPrimary");
            lbl.InputTransparent = true;
            var box = CreateOptionChip(lbl, () => ThemeService.SetCornerPreset(cp.Preset));
            cornerFlow.Children.Add(box);
            _cornerChips.Add((cp.Preset, box, lbl));
        }
        appearanceStack.Add(cornerFlow);

        // 5. Сброс к исходному виду
        _resetAppearanceBtn = new Button
        {
            Text = "Сбросить оформление по умолчанию",
            FontSize = 13,
            HorizontalOptions = LayoutOptions.Start
        };
        _resetAppearanceBtn.Clicked += (_, _) =>
        {
            ThemeService.ResetAppearance();
            Toast.Show("Оформление сброшено к стандартному", "check_ok");
        };
        appearanceStack.Add(_resetAppearanceBtn);

        body.Add(WrapInCard(appearanceStack, desktop ? new Thickness(20, 18) : new Thickness(14, 16)));

        // ===== ДОПОЛНИТЕЛЬНЫЕ НАСТРОЙКИ =====
        var advanced = new Button { Text = "Дополнительные настройки", HorizontalOptions = LayoutOptions.Start };
        advanced.Clicked += async (_, _) => await SettingsOverlay.ShowAsync(this);
        body.Add(advanced);

        var layout = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) } };
        if (!desktop)
        {
            SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.Container);
            var header = new Grid();
            header.Add(new AppHeader { Section = "Настройки" });
            var back = new Button { Text = "‹", HorizontalOptions = LayoutOptions.End, Margin = new Thickness(0, 0, 10, 0) };
            SemanticProperties.SetDescription(back, "Назад");
            back.Clicked += async (_, _) => await Shell.Current.GoToAsync("..");
            header.Add(back);
            layout.Add(header);
        }
        var scroll = new ScrollView { Content = body };
        layout.Add(scroll, 0, 1);
        GosTek.Controls.ScrollEdges.Attach(layout, scroll);
        Content = layout;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        ThemeService.Changed -= SyncAppearanceUi;
        ThemeService.Changed += SyncAppearanceUi;
        SyncAllControls();
    }

    protected override void OnDisappearing()
    {
        ThemeService.Changed -= SyncAppearanceUi;
        base.OnDisappearing();
    }

    private void SyncAllControls()
    {
        _syncing = true;
        try
        {
            _theme.SelectedIndex = ThemeService.IsDark ? 1 : 0;
            _preview.SelectedIndex = SettingsService.FitPreviewPage ? 0 : 1;
            _format.SelectedIndex = SettingsService.PreferPdf ? 0 : 1;
            _help.SelectedIndex = SettingsService.ShowFieldHelp ? 0 : 1;
            _mascotAnim.SelectedIndex = SettingsService.MascotAnimationEnabled ? 0 : 1;
        }
        finally
        {
            _syncing = false;
        }
        SyncAppearanceUi();
    }

    private void SyncAppearanceUi()
    {
        _syncing = true;
        try
        {
            if (_theme.SelectedIndex != (ThemeService.IsDark ? 1 : 0))
                _theme.SelectedIndex = ThemeService.IsDark ? 1 : 0;

            bool dark = ThemeService.IsDark;
            foreach (var (preset, box, dot, lbl) in _accentChips)
            {
                bool active = ThemeService.AccentPreset == preset;
                string hex = preset == ThemeAccentPreset.Custom
                    ? ThemeService.CustomAccentHex
                    : ThemeService.ResolveAccentHex(preset, null, dark);
                dot.BackgroundColor = Color.FromArgb(hex);
                StyleChip(box, lbl, active);
            }

            _customColorPanel.IsVisible = ThemeService.AccentPreset == ThemeAccentPreset.Custom;
            if (_customColorPanel.IsVisible)
            {
                var customColor = Color.FromArgb(ThemeService.CustomAccentHex);
                _customPreviewBox.BackgroundColor = customColor;
                if (!_hexEntry.IsFocused)
                    _hexEntry.Text = ThemeService.CustomAccentHex;

                var (h, s, l) = ThemeService.RgbToHsl(customColor);
                if (!_draggingSlider)
                {
                    _hueSlider.Value = Math.Clamp(h, 0, 360);
                    _satSlider.Value = Math.Clamp(s * 100.0, 10, 100);
                    _litSlider.Value = Math.Clamp(l * 100.0, 18, 82);
                }
                _hslReadout.Text = $"{ThemeService.CustomAccentHex} · {Math.Round(h)}°";
            }

            foreach (var (preset, box, lbl) in _surfaceChips)
                StyleChip(box, lbl, ThemeService.SurfacePreset == preset);

            foreach (var (preset, box, lbl) in _cornerChips)
                StyleChip(box, lbl, ThemeService.CornerPreset == preset);

            _resetAppearanceBtn.IsEnabled = ThemeService.HasCustomAppearance;
        }
        finally
        {
            _syncing = false;
        }
    }

    private void WireSlider(Slider slider)
    {
        slider.DragStarted += (_, _) => _draggingSlider = true;

        slider.ValueChanged += (_, _) =>
        {
            if (_syncing)
                return;

            var color = ThemeService.HslToColor(_hueSlider.Value, _satSlider.Value / 100.0, _litSlider.Value / 100.0);
            var hex = ThemeService.ColorToHex(color);
            _customPreviewBox.BackgroundColor = color;
            _hexEntry.Text = hex;
            _hslReadout.Text = $"{hex} · {Math.Round(_hueSlider.Value)}°";

            long now = Environment.TickCount64;
            if (now - _lastLiveApplyMs >= 70)
            {
                _lastLiveApplyMs = now;
                ThemeService.SetCustomAccentHex(hex, persist: false);
            }
        };

        slider.DragCompleted += (_, _) =>
        {
            _draggingSlider = false;
            if (_syncing)
                return;

            var color = ThemeService.HslToColor(_hueSlider.Value, _satSlider.Value / 100.0, _litSlider.Value / 100.0);
            ThemeService.SetCustomAccentHex(ThemeService.ColorToHex(color), persist: true);
        };
    }

    private void ApplyTypedHex()
    {
        if (!ThemeService.TryNormalizeHex(_hexEntry.Text, out var normalized))
        {
            Toast.Show("Введите цвет в формате #RRGGBB", "alert");
            return;
        }
        ThemeService.SetCustomAccentHex(normalized, persist: true);
    }

    private static void StyleChip(Border box, Label label, bool active)
    {
        box.SetDynamicResource(BackgroundColorProperty, active ? "TabActiveBg" : "PageBg");
        box.SetDynamicResource(Border.StrokeProperty, active ? "AccentGreen" : "CardStroke");
        label.FontAttributes = active ? FontAttributes.Bold : FontAttributes.None;
        label.SetDynamicResource(Label.TextColorProperty, active ? "BrandGreen" : "TextPrimary");
    }

    private static FlexLayout CreateWrapFlow() => new()
    {
        Wrap = FlexWrap.Wrap,
        Direction = FlexDirection.Row,
        AlignItems = FlexAlignItems.Center,
        JustifyContent = FlexJustify.Start,
        HorizontalOptions = LayoutOptions.Fill
    };

    private static Border CreateOptionChip(View content, Action onTapped)
    {
        var box = new Border
        {
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 9 },
            Padding = new Thickness(11, 8),
            Margin = new Thickness(0, 0, 8, 8),
            Content = content
        };
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) =>
        {
            HapticHelper.Click();
            onTapped();
        };
        box.GestureRecognizers.Add(tap);
        return box;
    }

    private static Slider CreateColorSlider(double min, double max, double value)
    {
        var slider = new Slider
        {
            Minimum = min,
            Maximum = max,
            Value = value,
            HorizontalOptions = LayoutOptions.Fill
        };
        slider.SetDynamicResource(Slider.MinimumTrackColorProperty, "AccentGreen");
        slider.SetDynamicResource(Slider.MaximumTrackColorProperty, "CardStroke");
        slider.SetDynamicResource(Slider.ThumbColorProperty, "BrandGreen");
        return slider;
    }

    private static Grid CreateSliderRow(string title, Slider slider)
    {
        var lbl = Text(title, 12.5, "TextSecondary");
        lbl.WidthRequest = 104;
        lbl.VerticalOptions = LayoutOptions.Center;
        var grid = new Grid
        {
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) },
            ColumnSpacing = 10
        };
        grid.Add(lbl, 0);
        grid.Add(slider, 1);
        return grid;
    }

    private static Border WrapInCard(View content, Thickness padding)
    {
        var card = new Border
        {
            Padding = padding,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            StrokeThickness = 1,
            Content = content
        };
        card.SetDynamicResource(BackgroundColorProperty, "CardBg");
        card.SetDynamicResource(Border.StrokeProperty, "CardStroke");
        return card;
    }

    private ChoiceField AddRow(VerticalStackLayout rows, string icon, string title,
        string description, string[] options, Action<int> set, bool withDivider = true)
    {
        var labels = new VerticalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center };
        labels.Add(Text(title, 16, "TextPrimary", bold: true));
        labels.Add(Text(description, 13, "TextSecondary"));

        bool desktop = DeviceInfo.Platform == DevicePlatform.WinUI;
        var picker = new ChoiceField
        {
            Title = title,
            ItemsSource = options,
            FontSize = 13,
            VerticalOptions = LayoutOptions.Center,
            WidthRequest = desktop ? 172 : -1
        };
        picker.SetDynamicResource(Button.TextColorProperty, "TextPrimary");
        picker.SetDynamicResource(BackgroundColorProperty, "SecondaryAction");
        picker.SelectedIndexChanged += (_, _) =>
        {
            if (!_syncing && picker.SelectedIndex >= 0)
                set(picker.SelectedIndex);
        };

        var row = new Grid
        {
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto) },
            ColumnSpacing = 13,
            RowSpacing = 6,
            Padding = desktop ? new Thickness(0, 16) : new Thickness(0, 12),
            MinimumHeightRequest = desktop ? 84 : 0
        };
        row.Add(new IconView { Icon = icon, IconColor = "BrandGreen", Size = 20 });
        row.Add(labels, 1);
        row.Add(picker, desktop ? 2 : 1, desktop ? 0 : 1);
        rows.Add(row);

        if (withDivider)
        {
            var divider = new BoxView { HeightRequest = 1 };
            divider.SetDynamicResource(BoxView.ColorProperty, "Divider");
            rows.Add(divider);
        }
        return picker;
    }

    private static Label Text(string text, double size, string color, bool bold = false)
    {
        var label = new Label { Text = text, FontSize = size, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None };
        label.SetDynamicResource(Label.TextColorProperty, color);
        return label;
    }
}

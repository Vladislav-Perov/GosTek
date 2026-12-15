/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Кастомный горизонтальный скролл-бар чипов выбора категорий и пресетов
 * СОДЕРЖИМОЕ: ChipBar, ChipItem
 * ЗАВИСИМОСТИ: Microsoft.Maui.Controls
 * ==============================================================================
 */
using GosTek.Services;
using Microsoft.Maui.Controls.Shapes;

namespace GosTek.Controls;

/// <summary>
/// Ряд чипов с выбором одного значения (по макету: активный чип залит, остальные с рамкой).
/// Используется на экранах «Шаблоны» (категории), «Скан» (тип документа) и «Проверка» (набор правил).
///
/// Подписи задаёт SetItems, выбор читается из SelectedIndex и события SelectionChanged.
/// ShowArrows = true: по краям появляются стрелки прокрутки, когда чипы не помещаются
/// (на ПК колесо мыши тоже листает ряд).
/// </summary>
public sealed class ChipBar : ContentView
{
    private const double EdgeInset = 8;

    private readonly ScrollView _scroll;
    private readonly HorizontalStackLayout _host;
    private readonly Border _leftArrow;
    private readonly Border _rightArrow;
    private readonly List<Button> _chips = new();

    private bool _showArrows;
    private int _selected;
    private ScrollBarVisibility? _scrollBarVisibility;

    public bool KeepSelectionVisible { get; set; }

    public ScrollBarVisibility HorizontalScrollBarVisibility
    {
        get => _scroll.HorizontalScrollBarVisibility;
        set
        {
            _scrollBarVisibility = value;
            _scroll.HorizontalScrollBarVisibility = value;
        }
    }

    /// <summary>Выбран другой чип (аргумент — его номер). Не вызывается при SetItems.</summary>
    public event EventHandler<int>? SelectionChanged;

    /// <summary>Отступы внутри ряда: ChipsPadding="20,0" оставляет поля по краям экрана при прокрутке.</summary>
    public Thickness ChipsPadding
    {
        get => _host.Padding;
        set => _host.Padding = value;
    }

    /// <summary>Показывать стрелки прокрутки по краям.</summary>
    public bool ShowArrows
    {
        get => _showArrows;
        set {
            _showArrows = value;
            _scroll.HorizontalScrollBarVisibility = _scrollBarVisibility
                ?? (value ? ScrollBarVisibility.Default : ScrollBarVisibility.Never);
            UpdateArrows();
        }
    }

    public int SelectedIndex
    {
        get => _selected;
        set {
            if (!MainThread.IsMainThread)
            {
                MainThread.BeginInvokeOnMainThread(() => SelectedIndex = value);
                return;
            }

            if (value < -1 || value >= _chips.Count || value == _selected)
                return;

            _selected = value;
            UpdateChips();
            RevealSelection();
        }
    }

    public int Count => _chips.Count;

    public ChipBar()
    {
        _host = new HorizontalStackLayout { Spacing = 10, Padding = new Thickness(8, 6, 8, 8) };
        _scroll = new ScrollView {
            Orientation = ScrollOrientation.Horizontal,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Never,
            Content = _host,
        };

        _leftArrow = CreateArrow("M8,1 L2,8 L8,15", new Thickness(0, 0, 6, 0), "Чипы влево", () => ScrollBy(-1));
        _rightArrow = CreateArrow("M2,1 L8,8 L2,15", new Thickness(6, 0, 0, 0), "Чипы вправо", () => ScrollBy(1));

        var grid = new Grid {
            ColumnDefinitions = {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
            },
        };
        Grid.SetColumn(_leftArrow, 0);
        // Clip the scrolling content and both fades together, leaving the arrows outside.
        var strip = new Grid { Children = { _scroll } };
        ScrollEdges.Attach(strip, _scroll, horizontal: true);
        var viewport = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = ScrollEdges.Radius },
            Padding = 0,
            BackgroundColor = Colors.Transparent,
            Content = strip
        };
        Grid.SetColumn(viewport, 1);
        Grid.SetColumn(_rightArrow, 2);
        grid.Children.Add(_leftArrow);
        grid.Children.Add(viewport);
        grid.Children.Add(_rightArrow);
        SizeChanged += (_, _) => UpdateArrows();
        Content = grid;

        // Синхронизация темы оформления
        Loaded += (_, _) =>
        {
            ThemeService.Changed -= OnThemeChanged;
            ThemeService.Changed += OnThemeChanged;
            OnThemeChanged();
        };
        Unloaded += (_, _) => ThemeService.Changed -= OnThemeChanged;

        // Стрелки показываем, только когда есть куда листать
        _scroll.Scrolled += (_, _) => UpdateArrows();
        _scroll.SizeChanged += (_, _) => UpdateArrows();
        _host.SizeChanged += (_, _) => UpdateArrows();
#if WINDOWS
        // На ПК колесо мыши по умолчанию не листает горизонтальный список: включаем
        _scroll.HandlerChanged += (_, _) => HookWheel();
#endif
    }

    private void OnThemeChanged()
    {
        if (!MainThread.IsMainThread)
        {
            MainThread.BeginInvokeOnMainThread(() => {
                UpdateChips();
                UpdateArrows();
            });
            return;
        }

        UpdateChips();
        UpdateArrows();
    }

    /// <summary>Заменить чипы. selected — какой выбрать (если номер неверный, первый).</summary>
    public void SetItems(IReadOnlyList<string> titles, int selected = 0)
    {
        if (!MainThread.IsMainThread)
        {
            MainThread.BeginInvokeOnMainThread(() => SetItems(titles, selected));
            return;
        }

        // Проверка: если новый список строк полностью совпадает с текущим отображаемым,
        // пропускаем вызов Children.Clear() и пересоздание кнопок, предотвращая WinUI access violation (0xc0000005)
        if (_chips.Count == titles.Count && titles.SequenceEqual(_chips.Select(chip => chip.Text)))
        {
            int newSelected = selected >= -1 && selected < titles.Count ? selected : 0;
            SelectedIndex = newSelected;
            return;
        }

        try
        {
            _host.Children.Clear();
            _chips.Clear();

            for (int i = 0; i < titles.Count; i++)
                AddChip(titles[i], i);

            _selected = selected >= -1 && selected < titles.Count ? selected : 0;
            UpdateChips();
            UpdateArrows();
            RevealSelection();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[ChipBar] SetItems error safely handled: {ex}");
        }
    }

    private void AddChip(string title, int index)
    {
        var chip = new Button
        {
            Text = title,
            FontSize = 14,
            CornerRadius = 8,
            Padding = new Thickness(17, 0),
            MinimumHeightRequest = 36,
            VerticalOptions = LayoutOptions.Center,
            BorderWidth = 1
        };
        chip.Clicked += (_, _) =>
        {
            if (index == _selected)
                return;

            HapticHelper.Click();
            SelectedIndex = index;
            SelectionChanged?.Invoke(this, index);
        };

        _host.Children.Add(chip);
        _chips.Add(chip);
    }

    private void RevealSelection()
    {
        if (!KeepSelectionVisible || _selected < 0 || _selected >= _chips.Count)
            return;

        var chip = _chips[_selected];
        if (chip.Width <= 0)
        {
            chip.SizeChanged -= OnSelectedChipMeasured;
            chip.SizeChanged += OnSelectedChipMeasured;
            return;
        }

        RevealChip(chip);
    }

    private void OnSelectedChipMeasured(object? sender, EventArgs e)
    {
        if (sender is not Button { Width: > 0 } chip)
            return;

        chip.SizeChanged -= OnSelectedChipMeasured;
        if (_selected >= 0 && _selected < _chips.Count && ReferenceEquals(chip, _chips[_selected]))
            RevealChip(chip);
    }

    private void RevealChip(Button chip)
    {
        Dispatcher.Dispatch(async () =>
        {
            if (_scroll.Handler is not null && _selected >= 0 && _selected < _chips.Count
                && ReferenceEquals(chip, _chips[_selected]))
                await _scroll.ScrollToAsync(chip, ScrollToPosition.MakeVisible, animated: true);
        });
    }

    // Выбранный фильтр выделен подложкой и рамкой.
    private void UpdateChips()
    {
        if (!MainThread.IsMainThread)
        {
            MainThread.BeginInvokeOnMainThread(UpdateChips);
            return;
        }

        for (int i = 0; i < _chips.Count; i++) {
            var chip = _chips[i];
            bool active = i == _selected;

            chip.SetDynamicResource(VisualElement.BackgroundColorProperty, active ? "ActionBg" : "SecondaryAction");
            chip.SetDynamicResource(Button.BorderColorProperty, active ? "ActionBg" : "CardStroke");
            chip.SetDynamicResource(Button.TextColorProperty, active ? "ActionText" : "TextPrimary");
            chip.FontAttributes = active ? FontAttributes.Bold : FontAttributes.None;
            SemanticProperties.SetDescription(chip, active ? $"{chip.Text}, выбрано" : chip.Text);
        }
    }

    // ===== Стрелки =====

    private Border CreateArrow(string geometry, Thickness margin, string description, Action onTap)
    {
        var path = new Microsoft.Maui.Controls.Shapes.Path {
            Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString(geometry)!,
            StrokeThickness = 2.5,
            StrokeLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Aspect = Stretch.Uniform,
            WidthRequest = 10,
            HeightRequest = 16,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
        };
        path.SetDynamicResource(Shape.StrokeProperty, "TextPrimary");

        var arrow = new Border {
            IsVisible = false,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            Padding = new Thickness(12, 8),
            Margin = margin,
            VerticalOptions = LayoutOptions.Center,
            Content = path,
        };
        arrow.SetDynamicResource(VisualElement.BackgroundColorProperty, "CardBg");
        arrow.SetDynamicResource(Border.StrokeProperty, "CardStroke");
        SemanticProperties.SetDescription(arrow, description);

        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => {
            if (arrow.IsEnabled)
                onTap();
        };
        arrow.GestureRecognizers.Add(tap);
        return arrow;
    }

    private void UpdateArrows()
    {
        if (!_showArrows || Width <= 0 || _host.Width <= Width + 1) {
            _leftArrow.IsVisible = false;
            _rightArrow.IsVisible = false;
            return;
        }

        _leftArrow.IsVisible = true;
        _rightArrow.IsVisible = true;

        double max = Math.Max(0, _scroll.ContentSize.Width - _scroll.Width);
        bool canScrollLeft = _scroll.ScrollX > 3;
        bool canScrollRight = max > 3 && _scroll.ScrollX < max - 3;

        UpdateArrowState(_leftArrow, canScrollLeft);
        UpdateArrowState(_rightArrow, canScrollRight);
    }

    private static void UpdateArrowState(Border arrow, bool enabled)
    {
        arrow.IsEnabled = enabled;
        arrow.Opacity = enabled ? 1.0 : 0.35;
        if (arrow.Content is Shape shape)
        {
            if (enabled)
                shape.SetDynamicResource(Shape.StrokeProperty, "TextPrimary");
            else
                shape.SetDynamicResource(Shape.StrokeProperty, "TextSecondary");
        }
    }

    private double StepTarget(int direction)
    {
        return NextOffset(_chips.Select(chip => chip.X), _scroll.ScrollX,
            _scroll.ContentSize.Width - _scroll.Width, direction);
    }

    internal static double NextOffset(IEnumerable<double> positions, double left, double overflow, int direction)
    {
        double max = Math.Max(0, overflow);
        var stops = positions.Select(x => x - EdgeInset);
        double target = direction > 0
            ? stops.FirstOrDefault(x => x > left + 2, max)
            : stops.LastOrDefault(x => x < left - 2, 0);
        return Math.Clamp(target, 0, max);
    }

    private async void ScrollBy(int direction)
    {
        try {
            await _scroll.ScrollToAsync(StepTarget(direction), 0, true);
        } catch (Exception ex) {
            System.Diagnostics.Debug.WriteLine($"ChipBar.ScrollBy: {ex}");
        }
    }

#if WINDOWS
    private Microsoft.UI.Xaml.Controls.ScrollViewer? _wheelViewer;
    private Microsoft.UI.Xaml.Input.PointerEventHandler? _wheelHandler;

    private void HookWheel()
    {
        if (_wheelViewer is not null && _wheelHandler is not null)
            _wheelViewer.RemoveHandler(Microsoft.UI.Xaml.UIElement.PointerWheelChangedEvent, _wheelHandler);

        _wheelViewer = _scroll.Handler?.PlatformView as Microsoft.UI.Xaml.Controls.ScrollViewer;
        _wheelHandler ??= OnPointerWheelChanged;
        _wheelViewer?.AddHandler(Microsoft.UI.Xaml.UIElement.PointerWheelChangedEvent, _wheelHandler, handledEventsToo: true);
    }

    private void OnPointerWheelChanged(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs args)
    {
        if (!_showArrows || sender is not Microsoft.UI.Xaml.Controls.ScrollViewer viewer || viewer.ScrollableWidth <= 0)
            return;

        var properties = args.GetCurrentPoint(viewer).Properties;
        if (properties.IsHorizontalMouseWheel)
            return;

        var target = StepTarget(-Math.Sign(properties.MouseWheelDelta));
        if (Math.Abs(target - viewer.HorizontalOffset) > 0.5)
            viewer.ChangeView(target, null, null, disableAnimation: true);
        args.Handled = true;
    }
#endif
}

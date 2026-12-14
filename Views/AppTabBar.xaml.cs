/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Компонент навигационной панели (левый rail на Windows, нижний бар на Android)
 * СОДЕРЖИМОЕ: AppTabBar
 * ЗАВИСИМОСТИ: Microsoft.Maui.Controls, GosTek.Views.Controls.IconView, GosTek.Services.HapticHelper
 * ==============================================================================
 */
using GosTek.Services;
using GosTek.Views.Controls;
using Microsoft.Maui.Controls.Shapes;

namespace GosTek.Views;

/// <summary>
/// Адаптивный таббар: на Windows отображается как левый вертикальный rail (боковая панель),
/// на Android — как нижняя навигационная панель.
/// Ключи вкладок: home, templates, scan, check, profile.
/// </summary>
public partial class AppTabBar : ContentView
{
    private sealed record Tab(string Key, string IconKey, string Title, string Route);

    private static readonly Tab[] TabList =
    {
        new("home",      "house",      "Главная",  "//MainPage"),
        new("templates", "files", "Шаблоны",  "//TemplatesPage"),
        new("scan",      "scan-line", "Оцифровка",     "//ScanPage"),
        new("check",     "clipboard-check",     "Проверка", "//CheckPage"),
        new("profile",   "user-round",   "Профиль",  "//ProfilePage"),
    };

    private static readonly Tab[] WindowsTabList =
    {
        new("home",      "house",           "Главная",   "//MainPage"),
        new("templates", "files",           "Шаблоны",   "//TemplatesPage"),
        new("scan",      "scan-line",       "Оцифровка", "//ScanPage"),
        new("check",     "clipboard-check", "Проверка",  "//CheckPage"),
        new("profile",   "user-round",      "Профиль",   "//ProfilePage"),
        new("settings",  "settings-2",      "Настройки", "//SettingsPage"),
    };

    public static readonly BindableProperty ActiveTabProperty = BindableProperty.Create(
        nameof(ActiveTab), typeof(string), typeof(AppTabBar), string.Empty,
        propertyChanged: (bindable, _, _) => ((AppTabBar)bindable).ApplyStates());

    public string ActiveTab
    {
        get => (string)GetValue(ActiveTabProperty);
        set => SetValue(ActiveTabProperty, value);
    }

    private readonly List<(string Key, Border Border, IconView Icon, Label Label, BoxView? Indicator)> _tabViews = new();
    private string? _hoveredKey;

    internal static int WindowsRailWidthFor(double width) => width is > 0 and < 1000 ? 176 : 214;

    public AppTabBar()
    {
        InitializeComponent();

        if (DeviceInfo.Platform == DevicePlatform.Android)
            BuildAndroidTabs();
        else if (DeviceInfo.Platform == DevicePlatform.WinUI)
            BuildWindowsRailTabs();
        ApplyStates();

        Loaded += OnAppTabBarLoaded;
        Unloaded += OnAppTabBarUnloaded;
    }

    private void OnAppTabBarLoaded(object? sender, EventArgs e)
    {
        ThemeService.Changed -= ApplyStates;
        ThemeService.Changed += ApplyStates;
        ApplyStates();
        if (Shell.Current is { } shell)
        {
            shell.Navigated -= OnShellNavigated;
            shell.Navigated += OnShellNavigated;
            SyncActiveTabFromRoute(shell.CurrentItem?.CurrentItem?.Route ?? shell.CurrentState?.Location?.OriginalString);

            // Гарантируем установку ширины Flyout при загрузке
            if (DeviceInfo.Platform == DevicePlatform.WinUI && shell.FlyoutBehavior == FlyoutBehavior.Locked)
                shell.FlyoutWidth = WindowsRailWidthFor(shell.Width);
        }
    }

    private void OnAppTabBarUnloaded(object? sender, EventArgs e)
    {
        ThemeService.Changed -= ApplyStates;
        if (Shell.Current is { } shell)
            shell.Navigated -= OnShellNavigated;
    }

    private void OnShellNavigated(object? sender, ShellNavigatedEventArgs e)
    {
        SyncActiveTabFromRoute(e.Current?.Location?.OriginalString);
    }

    internal void SyncActiveTabFromRoute(string? route)
    {
        if (string.IsNullOrEmpty(route))
            return;

        foreach (var tab in WindowsTabList)
        {
            if (route.Contains(tab.Route.TrimStart('/'), StringComparison.OrdinalIgnoreCase))
            {
                if (ActiveTab != tab.Key)
                    ActiveTab = tab.Key;
                break;
            }
        }
    }

    private void BuildAndroidTabs()
    {
        for (int i = 0; i < TabList.Length; i++)
        {
            var tab = TabList[i];
            var (border, icon, label) = CreateAndroidTab(tab);
            Grid.SetColumn(border, i);

            TabsGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            TabsGrid.Children.Add(border);
            _tabViews.Add((tab.Key, border, icon, label, null));
        }
    }

    private void BuildWindowsRailTabs()
    {
        SizeChanged += (_, _) =>
        {
            var inset = Width is > 0 and < 200 ? 6 : 14;
            WindowsTabsStack.Padding = new Thickness(inset, 23, inset, 12);
        };
        for (int i = 0; i < WindowsTabList.Length; i++)
        {
            var tab = WindowsTabList[i];
            var (border, icon, label, indicator) = CreateWindowsRailTab(tab);
            WindowsTabsStack.Children.Add(border);
            _tabViews.Add((tab.Key, border, icon, label, indicator));
        }
    }

    public void ResetHover()
    {
        _hoveredKey = null;
        ApplyStates();
    }

    private (Border Border, IconView Icon, Label Label) CreateAndroidTab(Tab tab)
    {
        var icon = new IconView
        {
            Icon = tab.IconKey,
            Size = 24,
            IconColor = "TextSecondary",
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
        };

        var label = new Label
        {
            Text = tab.Title,
            FontSize = 10,
            LineBreakMode = LineBreakMode.NoWrap,
            HorizontalOptions = LayoutOptions.Center,
        };

        var content = new VerticalStackLayout
        {
            Spacing = 3,
            Children = { icon, label }
        };

        var border = new Border
        {
            Margin = new Thickness(2, 0),
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            Padding = new Thickness(2, 6),
            Content = content,
        };

        AttachGestures(border, tab);
        return (border, icon, label);
    }

    private (Border Border, IconView Icon, Label Label, BoxView Indicator) CreateWindowsRailTab(Tab tab)
    {
        var icon = new IconView
        {
            Icon = tab.IconKey,
            Size = 20,
            IconColor = "TextSecondary",
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
        };

        var label = new Label
        {
            Text = tab.Title,
            FontSize = 14,
            VerticalOptions = LayoutOptions.Center,
        };

        var grid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
            },
            ColumnSpacing = 12,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Center,
            Children = { icon }
        };

        Grid.SetColumn(icon, 0);
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);

        var indicator = new BoxView
        {
            WidthRequest = 3,
            HeightRequest = 24,
            CornerRadius = 1,
            HorizontalOptions = LayoutOptions.Start,
            VerticalOptions = LayoutOptions.Center,
            InputTransparent = true,
            IsVisible = false
        };
        indicator.SetDynamicResource(BoxView.ColorProperty, "AccentGreen");
        grid.Margin = new Thickness(12, 0);

        var border = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            MinimumHeightRequest = 45,
            Content = new Grid { Children = { grid, indicator } }
        };

        AttachGestures(border, tab);
        return (border, icon, label, indicator);
    }

    private void AttachGestures(Border border, Tab tab)
    {
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await OnTabTappedAsync(tab);

        var pointer = new PointerGestureRecognizer();
        pointer.PointerEntered += (_, _) => SetHover(tab.Key);
        pointer.PointerExited += (_, _) =>
        {
            if (_hoveredKey == tab.Key)
                SetHover(null);
        };

        border.GestureRecognizers.Add(tap);
        border.GestureRecognizers.Add(pointer);
    }

    private async Task OnTabTappedAsync(Tab tab)
    {
        HapticHelper.Click();
        if (tab.Key == ActiveTab && Shell.Current?.Navigation.NavigationStack.Count <= 1)
            return;

        ResetHover();
        SettingsOverlay.Dismiss();

        await NavigationGuard.NavigateAsync(async () =>
        {
            SettingsOverlay.Dismiss();
            await Shell.Current.GoToAsync(tab.Route);
        });
    }

    private void SetHover(string? key)
    {
        _hoveredKey = key;
        ApplyStates();
    }

    private void ApplyStates()
    {
        foreach (var (key, border, icon, label, indicator) in _tabViews)
        {
            bool active = key == ActiveTab;
            bool hover = key == _hoveredKey;

            if (indicator is not null)
            {
                indicator.IsVisible = active;
                border.SetDynamicResource(VisualElement.BackgroundProperty,
                    hover ? "RailHoverBrush" : "RailIdleBrush");
                if (key == "home")
                    icon.Icon = ThemeService.IsDark ? "house" : "house-filled";
                var railText = active ? "RailSelectedText" : hover ? "RailTextPrimary" : "RailTextSecondary";
                label.FontAttributes = active ? FontAttributes.Bold : FontAttributes.None;
                icon.IconColor = railText;
                label.SetDynamicResource(Label.TextColorProperty, railText);
                continue;
            }

            if (active)
            {
                border.RemoveDynamicResource(VisualElement.BackgroundColorProperty);
                border.BackgroundColor = Colors.Transparent;
                if (key == "home")
                    icon.Icon = ThemeService.IsDark ? "house" : "house-filled";
                icon.IconColor = "BrandGreen";
                label.SetDynamicResource(Label.TextColorProperty, "BrandGreen");
            }
            else if (hover)
            {
                border.SetDynamicResource(VisualElement.BackgroundColorProperty, "CardHoverBg");
                icon.IconColor = "TextPrimary";
                label.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
            }
            else
            {
                border.RemoveDynamicResource(VisualElement.BackgroundColorProperty);
                border.BackgroundColor = Colors.Transparent;
                if (key == "home")
                    icon.Icon = "house";
                icon.IconColor = "TextSecondary";
                label.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
            }

        }
    }

}

/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Управление динамическим переключением светлой и тёмной тем оформления и градиентов
 * СОДЕРЖИМОЕ: ThemeService, ThemeMode
 * ЗАВИСИМОСТИ: Microsoft.Maui.Controls, GosTek.SettingsService
 * ==============================================================================
 */
namespace GosTek;

// Числовые значения сохраняют совместимость с установленными версиями.
public enum ThemeMode { Dark = 1, Light = 2 }

public static class ThemeService
{
    private const string PrefKey = "app_theme_dark";      // старый ключ (bool), нужен для переноса
    private const string ModeKey = "app_theme_mode";

    /// <summary>Цвет ошибки и подсветки пустых полей (одинаков в обеих темах).</summary>
    public static readonly Color ErrorColor = Color.FromArgb("#EF4444");

    /// <summary>Выбранное оформление.</summary>
    public static ThemeMode Mode { get; private set; } = ThemeMode.Dark;

    /// <summary>Сейчас на экране тёмная тема (с учётом режима).</summary>
    public static bool IsDark => Mode == ThemeMode.Dark;

    /// <summary>Тема оформления изменилась.</summary>
    public static event Action? Changed;

    // Ключ ресурса, цвет в тёмной теме, цвет в светлой
    private static readonly (string Key, string Dark, string Light)[] Palette = {
        ("RailText", "#E9E5DE", "#3E3C38"),
        ("RailIndicator", "#FFBE48", "#D69C38"),
        ("FoldColor", "#B3FFBE48", "#A8D59B38"),
        ("RailFoldColor", "#8FFFBE48", "#8CD59B38"),
        ("PageBg",        "#222224", "#FAFAF9"),
        ("CardBg",        "#303033", "#FFFFFF"),
        ("CardHoverBg",   "#3C3A3E", "#F2F3F0"),
        ("CardStroke",    "#575458", "#DEDEDA"),
        ("TextPrimary",   "#F8F5EE", "#242729"),
        ("TextSecondary", "#C0BCC1", "#55595D"),
        ("BrandGreen",    "#FFBE48", "#754900"),
        ("AccentGreen",   "#FFBE48", "#9A6B18"),
        ("ActionBg",      "#FFBE48", "#FFC45D"),
        ("ActionHoverBg", "#FFD079", "#FFCF78"),
        ("ActionText",    "#241F1A", "#282014"),
        ("Divider",       "#48484C", "#DEDEDA"),
        ("IconBoxBg",     "#38383A", "#EBEBE7"),
        ("ListAvatarBg",  "#494646", "#F1EDE3"),
        ("FieldBg",       "#29292D", "#FFFFFF"),
        ("FieldFocusBg",  "#F7F1E5", "#FFFAED"),
        ("FieldFocusText","#241F1A", "#242729"),
        ("SuccessText",   "#A9D4B5", "#24553B"),
        ("SuccessBg",     "#294135", "#E1F2E6"),
        ("TabBarBg",      "#252527", "#F8F8F5"),
        ("TabActiveBg",   "#4E3B21", "#FFF0CD"),
        ("ToggleTrackBg", "#575458", "#CFD0CB"),

        ("SecondaryAction", "#37373A", "#F5F5F2"),
        ("StageInset", "#1E1E20", "#F5F5F2"),
        ("HelperStroke", "#575458", "#D6D7D1"),
        ("SheetBg", "#F7F1E5", "#FFFAED"),
        ("SheetText", "#241F1A", "#242729"),
        ("SheetSecondary", "#62584E", "#55595D"),
        ("SheetStroke", "#C8BDAC", "#DEDEDA"),
        ("SheetSuccessText", "#315440", "#24553B"),

        // Экран «Проверка»: важное замечание (красный), желательное (жёлтый) и их мягкие фоны
        ("BadColor",      "#FFABA4", "#B42318"),
        ("BadSoftBg",     "#4A2625", "#FBE5E2"),
        ("WarnColor",     "#F1C778", "#805003"),
        ("WarnSoftBg",    "#453720", "#FCEFD6"),
    };

    // Вызвать один раз при старте приложения
    public static void Init()
    {
        var preferences = Preferences.Default;
        if (preferences.ContainsKey(ModeKey))
        {
            var storedMode = preferences.Get(ModeKey, (int)ThemeMode.Dark);
            Mode = storedMode switch
            {
                (int)ThemeMode.Light => ThemeMode.Light,
                0 when Application.Current?.RequestedTheme == AppTheme.Light => ThemeMode.Light,
                _ => ThemeMode.Dark,
            };
            if (storedMode != (int)Mode)
                preferences.Set(ModeKey, (int)Mode);
        }
        else
        {
            Mode = preferences.Get(PrefKey, true) ? ThemeMode.Dark : ThemeMode.Light;
            preferences.Set(ModeKey, (int)Mode);
        }

        Apply();
    }

    public static void SetMode(ThemeMode mode)
    {
        if (mode is not (ThemeMode.Dark or ThemeMode.Light) || mode == Mode)
            return;

        Preferences.Default.Set(ModeKey, (int)mode);
        Mode = mode;
        Apply();
        NotifyChanged();
    }

    private static void NotifyChanged()
    {
        var handler = Changed;
        if (handler == null) return;
        foreach (var d in handler.GetInvocationList())
        {
            try
            {
                ((Action)d)();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[ThemeService.Changed] Handler error: {ex.Message}");
            }
        }
    }

    /// <summary>Синхронизировать нативные элементы окна с оформлением GosTek.</summary>
    public static void ApplyPlatformTheme(Window? window = null)
    {
#if WINDOWS
        var w = window ?? Application.Current?.Windows.FirstOrDefault();
        if (w?.Handler?.PlatformView is Microsoft.UI.Xaml.Window win)
        {
            if (win.Content is Microsoft.UI.Xaml.FrameworkElement fe)
            {
                fe.RequestedTheme = IsDark
                    ? Microsoft.UI.Xaml.ElementTheme.Dark
                    : Microsoft.UI.Xaml.ElementTheme.Light;
            }

            ApplyTitleBarTheme(win);
        }
#elif ANDROID
        if (Microsoft.Maui.ApplicationModel.Platform.CurrentActivity?.Window is { } nativeWindow)
        {
            var barColor = global::Android.Graphics.Color.ParseColor(IsDark ? "#262628" : "#F7F7F4");
#pragma warning disable CA1422
            nativeWindow.SetStatusBarColor(barColor);
            nativeWindow.SetNavigationBarColor(barColor);
#pragma warning restore CA1422
            var insets = AndroidX.Core.View.WindowCompat.GetInsetsController(nativeWindow, nativeWindow.DecorView);
            insets.AppearanceLightStatusBars = !IsDark;
            insets.AppearanceLightNavigationBars = !IsDark;
        }
#endif
    }

#if WINDOWS
    /// <summary>Кастомизация TitleBar окна Windows: расширение контента и прозрачные кнопки управления.</summary>
    public static void ApplyTitleBarTheme(Microsoft.UI.Xaml.Window win)
    {
        if (win.AppWindow is { } appWindow && Microsoft.UI.Windowing.AppWindowTitleBar.IsCustomizationSupported())
        {
            var titleBar = appWindow.TitleBar;
            titleBar.ExtendsContentIntoTitleBar = true;
            titleBar.BackgroundColor = Microsoft.UI.Colors.Transparent;
            titleBar.InactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
            titleBar.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
            titleBar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;

            var fgColor = IsDark
                ? Microsoft.UI.Colors.White
                : Microsoft.UI.Colors.Black;

            titleBar.ButtonForegroundColor = fgColor;
            titleBar.ButtonHoverForegroundColor = fgColor;
            titleBar.ButtonPressedForegroundColor = fgColor;
            titleBar.ButtonInactiveForegroundColor = IsDark
                ? global::Windows.UI.Color.FromArgb(120, 255, 255, 255)
                : global::Windows.UI.Color.FromArgb(120, 0, 0, 0);

            titleBar.ButtonHoverBackgroundColor = IsDark
                ? Microsoft.UI.ColorHelper.FromArgb(25, 255, 255, 255)
                : Microsoft.UI.ColorHelper.FromArgb(20, 0, 0, 0);

            titleBar.ButtonPressedBackgroundColor = IsDark
                ? Microsoft.UI.ColorHelper.FromArgb(50, 255, 255, 255)
                : Microsoft.UI.ColorHelper.FromArgb(40, 0, 0, 0);
        }
        else
        {
            win.ExtendsContentIntoTitleBar = true;
        }
    }
#endif

    private static void Apply()
    {
        var app = Application.Current;
        if (app is null) return;

        app.UserAppTheme = IsDark ? AppTheme.Dark : AppTheme.Light;

        foreach (var (key, dark, light) in Palette)
            app.Resources[key] = Color.FromArgb(IsDark ? dark : light);
        app.Resources["RailHoverBrush"] = new SolidColorBrush((Color)app.Resources["CardHoverBg"]);
        app.Resources["WorkspaceBrush"] = IsDark
            ? Gradient("#39383C", "#29292D", "#1A1A1D")
            : Gradient("#FFFFFF", "#FCFCFB", "#FFFAEE");
        app.Resources["PreviewStageBrush"] = IsDark
            ? Gradient("#49464A", "#343338", "#242427")
            : Gradient("#FFFFFF", "#FCFCFB", "#FFFAEE");
        app.Resources["PanelBrush"] = IsDark
            ? Gradient("#373538", "#2D2C30", "#242427")
            : Gradient("#FFFFFF", "#FCFCFB", "#F6F6F2");
        app.Resources["HeaderBrush"] = IsDark
            ? Gradient("#343437", "#2B2B2D", "#262628")
            : Gradient("#FFFFFF", "#FDFCFA", "#F7F7F4");
        app.Resources["RailBrush"] = IsDark
            ? Gradient("#2D2C30", "#242428", "#1E1E21")
            : new SolidColorBrush(Colors.White);
        app.Resources["WorkspaceLightBrush"] = IsDark
            ? new RadialGradientBrush(new GradientStopCollection
            {
                new GradientStop(Color.FromArgb("#355A575A"), 0),
                new GradientStop(Color.FromArgb("#145A575A"), 0.6f),
                new GradientStop(Colors.Transparent, 1)
            }, new Point(0.35, 0.29), 0.69)
            : new SolidColorBrush(Colors.Transparent);

        foreach (var window in app.Windows)
        {
            if (window.Page is { } page)
                page.SetDynamicResource(VisualElement.BackgroundColorProperty, "PageBg");

            ApplyPlatformTheme(window);
        }
    }

    private static LinearGradientBrush Gradient(string start, string middle, string end) => new(
        new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(start), 0),
            new GradientStop(Color.FromArgb(middle), 0.52f),
            new GradientStop(Color.FromArgb(end), 1)
        }, new Point(0, 0), new Point(1, 1));
}

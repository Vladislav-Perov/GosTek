/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Управление динамическим переключением светлой/тёмной тем, цветовых палитр, фонов и скругления
 * СОДЕРЖИМОЕ: ThemeService, ThemeMode, ThemeAccentPreset, ThemeSurfacePreset, ThemeCornerPreset
 * ЗАВИСИМОСТИ: Microsoft.Maui.Controls, GosTek.SettingsService
 * ==============================================================================
 */
namespace GosTek;

// Числовые значения сохраняют совместимость с установленными версиями.
public enum ThemeMode { Dark = 1, Light = 2 }

public enum ThemeAccentPreset
{
    Default = 0,
    Emerald = 1,
    Vest = 2,
    Cobalt = 3,
    Slate = 4,
    Terra = 5,
    Custom = 99
}

public enum ThemeSurfacePreset
{
    Default = 0,
    Paper = 1,
    Office = 2,
    Slate = 3,
    DarkRail = 4
}

public enum ThemeCornerPreset
{
    Sharp = 0,
    Default = 1,
    Soft = 2
}

public sealed record AccentPresetInfo(ThemeAccentPreset Preset, string Title, string LightHex, string DarkHex);

public sealed record SurfacePresetInfo(ThemeSurfacePreset Preset, string Title);

public sealed record CornerPresetInfo(ThemeCornerPreset Preset, string Title, int ButtonRadius);

public static class ThemeService
{
    private const string PrefKey = "app_theme_dark";      // старый ключ (bool), нужен для переноса
    private const string ModeKey = "app_theme_mode";
    private const string AccentPresetKey = "app_theme_accent_preset";
    private const string CustomAccentHexKey = "app_theme_custom_accent_hex";
    private const string SurfacePresetKey = "app_theme_surface_preset";
    private const string CornerPresetKey = "app_theme_corner_preset";
    private const string DefaultCustomHex = "#0D6B57";

    /// <summary>Цвет ошибки и подсветки пустых полей (одинаков в обеих темах).</summary>
    public static readonly Color ErrorColor = Color.FromArgb("#EF4444");

    public static IReadOnlyList<AccentPresetInfo> AccentPresets { get; } =
    [
        new(ThemeAccentPreset.Default, "По умолчанию", "#FFC45D", "#FFBE48"),
        new(ThemeAccentPreset.Emerald, "Изумруд",      "#0D6B57", "#35C69A"),
        new(ThemeAccentPreset.Vest,    "Жилет",        "#243B5C", "#729CE8"),
        new(ThemeAccentPreset.Cobalt,  "Синий",        "#1D4ED8", "#60A5FA"),
        new(ThemeAccentPreset.Slate,   "Графит",       "#2D3440", "#A6B0BF"),
        new(ThemeAccentPreset.Terra,   "Бордо",        "#9E382E", "#EB867B"),
    ];

    public static IReadOnlyList<SurfacePresetInfo> SurfacePresets { get; } =
    [
        new(ThemeSurfacePreset.Default,  "По умолчанию"),
        new(ThemeSurfacePreset.Paper,    "Бумажный"),
        new(ThemeSurfacePreset.Office,   "Офисный"),
        new(ThemeSurfacePreset.Slate,    "Сланец"),
        new(ThemeSurfacePreset.DarkRail, "Тёмная панель"),
    ];

    public static IReadOnlyList<CornerPresetInfo> CornerPresets { get; } =
    [
        new(ThemeCornerPreset.Sharp,   "Строгое (6 px)",   6),
        new(ThemeCornerPreset.Default, "Стандарт (10 px)", 10),
        new(ThemeCornerPreset.Soft,    "Мягкое (14 px)",   14),
    ];

    /// <summary>Выбранное оформление.</summary>
    public static ThemeMode Mode { get; private set; } = ThemeMode.Dark;

    /// <summary>Выбранный пресет акцентного цвета (по умолчанию — стандартный янтарный).</summary>
    public static ThemeAccentPreset AccentPreset { get; private set; } = ThemeAccentPreset.Default;

    /// <summary>Пользовательский HEX-цвет для режима AccentPreset == Custom.</summary>
    public static string CustomAccentHex { get; private set; } = DefaultCustomHex;

    /// <summary>Выбранный оттенок фонов и поверхностей (по умолчанию — исходный).</summary>
    public static ThemeSurfacePreset SurfacePreset { get; private set; } = ThemeSurfacePreset.Default;

    /// <summary>Выбранное скругление кнопок (по умолчанию — 10 px).</summary>
    public static ThemeCornerPreset CornerPreset { get; private set; } = ThemeCornerPreset.Default;

    /// <summary>Сейчас на экране тёмная тема.</summary>
    public static bool IsDark => Mode == ThemeMode.Dark;

    public static bool HasCustomAppearance =>
        AccentPreset != ThemeAccentPreset.Default
        || SurfacePreset != ThemeSurfacePreset.Default
        || CornerPreset != ThemeCornerPreset.Default;

    /// <summary>Тема или цвета оформления изменились.</summary>
    public static event Action? Changed;

    // Ключ ресурса, цвет в тёмной теме, цвет в светлой (оригинальная палитра по умолчанию)
    private static readonly (string Key, string Dark, string Light)[] Palette =
    {
        ("RailSelectedText", "#FFBE48", "#754900"),
        ("RailTextPrimary",  "#F8F5EE", "#242729"),
        ("RailTextSecondary","#C0BCC1", "#55595D"),
        ("PageBg",           "#222224", "#FAFAF9"),
        ("CardBg",           "#303033", "#FFFFFF"),
        ("CardHoverBg",      "#3C3A3E", "#F2F3F0"),
        ("CardStroke",       "#575458", "#DEDEDA"),
        ("TextPrimary",      "#F8F5EE", "#242729"),
        ("TextSecondary",    "#C0BCC1", "#55595D"),
        ("BrandGreen",       "#FFBE48", "#754900"),
        ("AccentGreen",      "#FFBE48", "#9A6B18"),
        ("ActionBg",         "#FFBE48", "#FFC45D"),
        ("ActionHoverBg",    "#FFD079", "#FFCF78"),
        ("ActionText",       "#241F1A", "#282014"),
        ("Divider",          "#48484C", "#DEDEDA"),
        ("IconBoxBg",        "#38383A", "#EBEBE7"),
        ("FieldBg",          "#29292D", "#FFFFFF"),
        ("FieldFocusBg",     "#F7F1E5", "#FFFAED"),
        ("FieldFocusText",   "#241F1A", "#242729"),
        ("SuccessText",      "#A9D4B5", "#24553B"),
        ("SuccessBg",        "#294135", "#E1F2E6"),
        ("TabBarBg",         "#252527", "#F8F8F5"),
        ("TabActiveBg",      "#4E3B21", "#FFF0CD"),
        ("ToggleTrackBg",    "#575458", "#CFD0CB"),

        ("SecondaryAction",  "#37373A", "#F5F5F2"),
        ("StageInset",       "#1E1E20", "#F5F5F2"),
        ("HelperStroke",     "#575458", "#D6D7D1"),
        ("SheetBg",          "#F7F1E5", "#FFFAED"),
        ("SheetText",        "#241F1A", "#242729"),
        ("SheetSecondary",   "#62584E", "#55595D"),
        ("SheetStroke",      "#C8BDAC", "#DEDEDA"),
        ("SheetSuccessText", "#315440", "#24553B"),

        // Экран «Проверка»: важное замечание (красный), желательное (жёлтый) и их мягкие фоны
        ("BadColor",         "#FFABA4", "#B42318"),
        ("DangerButtonBg",   "#B42318", "#B42318"),
        ("DangerButtonText", "#FFFFFF", "#FFFFFF"),
        ("BadSoftBg",        "#4A2625", "#FBE5E2"),
        ("WarnColor",        "#F1C778", "#805003"),
        ("WarnSoftBg",       "#453720", "#FCEFD6"),
    };

    private sealed record SurfaceThemeValues(
        string PageBg,
        string CardBg,
        string CardHoverBg,
        string CardStroke,
        string TextPrimary,
        string TextSecondary,
        string Divider,
        string IconBoxBg,
        string FieldBg,
        string SecondaryAction,
        string StageInset,
        string HelperStroke,
        string TabBarBg,
        string ToggleTrackBg,
        string WorkspaceStart,
        string WorkspaceMid,
        string WorkspaceEnd,
        string PanelStart,
        string PanelMid,
        string PanelEnd,
        string HeaderStart,
        string HeaderMid,
        string HeaderEnd,
        string RailStart,
        string RailMid,
        string RailEnd,
        string RailTextPrimary,
        string RailTextSecondary,
        string RailHover,
        bool RailAlwaysDark);

    private static SurfaceThemeValues? GetSurfaceOverride(ThemeSurfacePreset preset, bool dark) => preset switch
    {
        ThemeSurfacePreset.Paper => dark
            ? new("#16171B", "#1F2127", "#272A32", "#343843", "#F3EFE6", "#A4AAB6", "#30343F", "#282B34", "#1B1D23", "#272A33", "#131418", "#3D424F", "#191B20", "#464B58",
                  "#1C1E24", "#17191E", "#121317", "#22242B", "#1E2026", "#191B20", "#21232A", "#1C1E24", "#181A20", "#1C1E23", "#181A1F", "#14161A", "#F3EFE6", "#A4AAB6", "#272A32", true)
            : new("#F4F1E8", "#FFFFFF", "#F6F2E7", "#DFD9CA", "#1D222B", "#5B6270", "#DFD9CA", "#ECE6D8", "#FFFFFF", "#EFEBE0", "#EDE8DC", "#CFC7B4", "#EBE6D9", "#CFC8B6",
                  "#FFFDF8", "#F4F1E8", "#EAE4D5", "#FFFFFF", "#FAF7F0", "#F1ECE0", "#FFFFFF", "#FAF7EF", "#F2EDE0", "#F3EFE5", "#ECE7DA", "#E4DEC9", "#1D222B", "#5B6270", "#E3DDD0", false),
        ThemeSurfacePreset.Office => dark
            ? new("#12161E", "#1A202B", "#232B39", "#2E3747", "#EDF1F7", "#98A4B8", "#2B3342", "#222936", "#161B24", "#232A38", "#0F131A", "#364054", "#151A23", "#414C62",
                  "#181D27", "#131820", "#0E1218", "#1D2330", "#181E29", "#141922", "#1B212D", "#171C26", "#131720", "#171C26", "#141922", "#10141C", "#EDF1F7", "#98A4B8", "#232B39", true)
            : new("#F0F2F6", "#FFFFFF", "#E8ECF2", "#D8DEE8", "#171C26", "#586274", "#D8DEE8", "#E9EDF4", "#FFFFFF", "#EDF0F5", "#E8ECF2", "#C4CDDC", "#E7EBF1", "#C6CEDC",
                  "#F7F8FB", "#F0F2F6", "#E5E9F0", "#FFFFFF", "#F8FAFC", "#EFF2F7", "#FFFFFF", "#F7F9FC", "#EEF1F6", "#EFF2F6", "#E8ECF2", "#DFE5EE", "#171C26", "#586274", "#DCE2EC", false),
        ThemeSurfacePreset.Slate => dark
            ? new("#0E141D", "#161F2C", "#1F2B3C", "#29384D", "#EBF2FA", "#94A4BA", "#263346", "#1E2939", "#121A26", "#1D2838", "#0B1018", "#32425A", "#111824", "#3B4B64",
                  "#141C28", "#0F1620", "#0B1018", "#182230", "#141C28", "#101722", "#17202D", "#131B26", "#0F1620", "#131B27", "#101722", "#0C121B", "#EBF2FA", "#94A4BA", "#1F2B3C", true)
            : new("#EAEFF5", "#FFFFFF", "#E2EAF2", "#D3DCE8", "#122036", "#52617A", "#D3DCE8", "#E5ECF4", "#FFFFFF", "#EBF0F6", "#E3E9F2", "#BAC6D8", "#F4F7FB", "#C0CCE0",
                  "#F4F7FB", "#EAEFF5", "#DFE6F0", "#FFFFFF", "#F6F9FC", "#EDF2F8", "#FFFFFF", "#F5F8FC", "#EBF0F6", "#F7FAFD", "#EEF3F9", "#E5ECF4", "#122036", "#52617A", "#DFEAFA", false),
        ThemeSurfacePreset.DarkRail => dark
            ? new("#11141B", "#1A1E28", "#232936", "#2D3444", "#EFF2F8", "#9AA3B5", "#293040", "#222836", "#151922", "#222836", "#0D1016", "#384156", "#10131A", "#3F485E",
                  "#171B24", "#12151C", "#0D1016", "#1C212C", "#181C26", "#141720", "#1A1F29", "#161A23", "#12151D", "#121620", "#0E121A", "#0B0E14", "#EFF2F8", "#9AA3B5", "#212838", true)
            : new("#F4F5F8", "#FFFFFF", "#ECEEF3", "#DCDEE6", "#181E29", "#5A6375", "#DCDEE6", "#EBEEF4", "#FFFFFF", "#EFF1F6", "#EAECEF", "#C5C9D4", "#1E2738", "#C5CAD6",
                  "#FAFBFD", "#F4F5F8", "#EBEEF3", "#FFFFFF", "#F8F9FB", "#F1F3F6", "#FFFFFF", "#FAFBFD", "#F2F4F8", "#222C3F", "#1D2638", "#171F2E", "#F1F5F9", "#A2ADC0", "#2B374F", true),
        _ => null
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

        int rawAccent = preferences.Get(AccentPresetKey, (int)ThemeAccentPreset.Default);
        AccentPreset = Enum.IsDefined(typeof(ThemeAccentPreset), rawAccent)
            ? (ThemeAccentPreset)rawAccent
            : ThemeAccentPreset.Default;

        CustomAccentHex = TryNormalizeHex(preferences.Get(CustomAccentHexKey, DefaultCustomHex), out var normalizedHex)
            ? normalizedHex
            : DefaultCustomHex;

        int rawSurface = preferences.Get(SurfacePresetKey, (int)ThemeSurfacePreset.Default);
        SurfacePreset = Enum.IsDefined(typeof(ThemeSurfacePreset), rawSurface)
            ? (ThemeSurfacePreset)rawSurface
            : ThemeSurfacePreset.Default;

        int rawCorner = preferences.Get(CornerPresetKey, (int)ThemeCornerPreset.Default);
        CornerPreset = Enum.IsDefined(typeof(ThemeCornerPreset), rawCorner)
            ? (ThemeCornerPreset)rawCorner
            : ThemeCornerPreset.Default;

        SettingsService.SyncAnimationPreference();
        Apply();
    }

    public static void SetMode(ThemeMode mode)
    {
        if (mode is not (ThemeMode.Dark or ThemeMode.Light) || mode == Mode)
            return;

        TrySetPref(ModeKey, (int)mode);
        Mode = mode;
        Apply();
        NotifyChanged();
    }

    public static void SetAccentPreset(ThemeAccentPreset preset)
    {
        if (!Enum.IsDefined(typeof(ThemeAccentPreset), preset))
            return;

        if (AccentPreset == preset && preset != ThemeAccentPreset.Custom)
            return;

        AccentPreset = preset;
        TrySetPref(AccentPresetKey, (int)preset);
        Apply();
        NotifyChanged();
    }

    public static bool SetCustomAccentHex(string? hex, bool persist = true)
    {
        if (!TryNormalizeHex(hex, out var normalized))
            return false;

        AccentPreset = ThemeAccentPreset.Custom;
        CustomAccentHex = normalized;
        if (persist)
        {
            TrySetPref(AccentPresetKey, (int)ThemeAccentPreset.Custom);
            TrySetPref(CustomAccentHexKey, normalized);
        }
        Apply();
        NotifyChanged();
        return true;
    }

    public static void SetSurfacePreset(ThemeSurfacePreset preset)
    {
        if (!Enum.IsDefined(typeof(ThemeSurfacePreset), preset) || SurfacePreset == preset)
            return;

        SurfacePreset = preset;
        TrySetPref(SurfacePresetKey, (int)preset);
        Apply();
        NotifyChanged();
    }

    public static void SetCornerPreset(ThemeCornerPreset preset)
    {
        if (!Enum.IsDefined(typeof(ThemeCornerPreset), preset) || CornerPreset == preset)
            return;

        CornerPreset = preset;
        TrySetPref(CornerPresetKey, (int)preset);
        Apply();
        NotifyChanged();
    }

    public static void ResetAppearance()
    {
        AccentPreset = ThemeAccentPreset.Default;
        CustomAccentHex = DefaultCustomHex;
        SurfacePreset = ThemeSurfacePreset.Default;
        CornerPreset = ThemeCornerPreset.Default;

        TrySetPref(AccentPresetKey, (int)ThemeAccentPreset.Default);
        TrySetPref(CustomAccentHexKey, DefaultCustomHex);
        TrySetPref(SurfacePresetKey, (int)ThemeSurfacePreset.Default);
        TrySetPref(CornerPresetKey, (int)ThemeCornerPreset.Default);

        Apply();
        NotifyChanged();
    }

    public static int GetButtonCornerRadius(ThemeCornerPreset preset) => preset switch
    {
        ThemeCornerPreset.Sharp => 6,
        ThemeCornerPreset.Soft => 14,
        _ => 10
    };

    public static string ResolveAccentHex(ThemeAccentPreset preset, string? customHex, bool isDark)
    {
        if (preset == ThemeAccentPreset.Custom)
            return TryNormalizeHex(customHex, out var norm) ? norm : DefaultCustomHex;

        foreach (var item in AccentPresets)
        {
            if (item.Preset == preset)
                return isDark ? item.DarkHex : item.LightHex;
        }
        return isDark ? "#FFBE48" : "#FFC45D";
    }

    public static bool TryNormalizeHex(string? input, out string normalized)
    {
        normalized = DefaultCustomHex;
        var s = (input ?? "").Trim();
        if (s.StartsWith('#'))
            s = s[1..];
        if (s.Length != 6)
            return false;

        foreach (char ch in s)
        {
            if (!Uri.IsHexDigit(ch))
                return false;
        }

        normalized = "#" + s.ToUpperInvariant();
        return true;
    }

    public static string ColorToHex(Color color)
    {
        int r = Math.Clamp((int)Math.Round(color.Red * 255), 0, 255);
        int g = Math.Clamp((int)Math.Round(color.Green * 255), 0, 255);
        int b = Math.Clamp((int)Math.Round(color.Blue * 255), 0, 255);
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    public static double RelativeLuminance(Color c)
    {
        static double Linear(double ch) => ch <= 0.03928 ? ch / 12.92 : Math.Pow((ch + 0.055) / 1.055, 2.4);
        return 0.2126 * Linear(c.Red) + 0.7152 * Linear(c.Green) + 0.0722 * Linear(c.Blue);
    }

    internal static double Contrast(Color a, Color b)
    {
        double x = RelativeLuminance(a), y = RelativeLuminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    public static Color PickContrastingText(Color background)
    {
        var ink = Color.FromArgb("#151922");
        if (Contrast(ink, background) >= 4.5) return ink;
        return Contrast(Colors.White, background) >= 4.5 ? Colors.White : Colors.Black;
    }

    internal static Color ReadableInk(Color ink, Color surface)
    {
        if (Contrast(ink, surface) >= 4.5) return ink;
        var target = PickContrastingText(surface);
        for (int step = 1; step < 20; step++)
        {
            var candidate = MixColors(ink, target, step / 20d);
            if (Contrast(candidate, surface) >= 4.55) return candidate;
        }
        return target;
    }

    public static Color MixColors(Color a, Color b, double weightB)
    {
        double w = Math.Clamp(weightB, 0.0, 1.0);
        return new Color(
            (float)(a.Red + (b.Red - a.Red) * w),
            (float)(a.Green + (b.Green - a.Green) * w),
            (float)(a.Blue + (b.Blue - a.Blue) * w),
            1f);
    }

    public static (double H, double S, double L) RgbToHsl(Color c)
    {
        double r = c.Red, g = c.Green, b = c.Blue;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double h = 0, s, l = (max + min) / 2.0;

        if (Math.Abs(max - min) < 1e-6)
        {
            h = 0;
            s = 0;
        }
        else
        {
            double d = max - min;
            s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);
            if (max == r)
                h = ((g - b) / d + (g < b ? 6 : 0)) * 60.0;
            else if (max == g)
                h = ((b - r) / d + 2) * 60.0;
            else
                h = ((r - g) / d + 4) * 60.0;
        }
        return (h, s, l);
    }

    public static Color HslToColor(double hDeg, double s01, double l01)
    {
        double h = ((hDeg % 360.0) + 360.0) % 360.0 / 360.0;
        double s = Math.Clamp(s01, 0.0, 1.0);
        double l = Math.Clamp(l01, 0.0, 1.0);

        if (s < 1e-6)
            return new Color((float)l, (float)l, (float)l, 1f);

        static double HueToRgb(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            if (t < 1.0 / 6.0) return p + (q - p) * 6.0 * t;
            if (t < 1.0 / 2.0) return q;
            if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6.0;
            return p;
        }

        double q = l < 0.5 ? l * (1.0 + s) : l + s - l * s;
        double p = 2.0 * l - q;
        return new Color(
            (float)HueToRgb(p, q, h + 1.0 / 3.0),
            (float)HueToRgb(p, q, h),
            (float)HueToRgb(p, q, h - 1.0 / 3.0),
            1f);
    }

    public static Color EnsureReadableAccentInk(Color accent, bool onDarkBackground)
    {
        var (h, s, l) = RgbToHsl(accent);
        if (onDarkBackground)
        {
            if (l < 0.58)
                l = 0.62;
            return HslToColor(h, s, l);
        }

        if (l > 0.36)
            l = 0.32;
        return HslToColor(h, s, l);
    }

    private static void TrySetPref<T>(string key, T value)
    {
        try
        {
            switch (value)
            {
                case int i: Preferences.Default.Set(key, i); break;
                case string s: Preferences.Default.Set(key, s); break;
                case bool b: Preferences.Default.Set(key, b); break;
            }
        }
        catch
        {
        }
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
            string barHex = IsDark ? "#262628" : "#F7F7F4";
            if (GetSurfaceOverride(SurfacePreset, IsDark) is { } surf)
                barHex = surf.HeaderMid;
            var barColor = global::Android.Graphics.Color.ParseColor(barHex);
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

        // 1. Базовая палитра (по умолчанию — точная исходная)
        foreach (var (key, dark, light) in Palette)
            app.Resources[key] = Color.FromArgb(IsDark ? dark : light);

        // 2. Поверхности и фоны (переопределяем только если выбран не Default)
        var surf = GetSurfaceOverride(SurfacePreset, IsDark);
        if (surf is not null)
        {
            app.Resources["PageBg"] = Color.FromArgb(surf.PageBg);
            app.Resources["CardBg"] = Color.FromArgb(surf.CardBg);
            app.Resources["CardHoverBg"] = Color.FromArgb(surf.CardHoverBg);
            app.Resources["CardStroke"] = Color.FromArgb(surf.CardStroke);
            app.Resources["TextPrimary"] = Color.FromArgb(surf.TextPrimary);
            app.Resources["TextSecondary"] = Color.FromArgb(surf.TextSecondary);
            app.Resources["Divider"] = Color.FromArgb(surf.Divider);
            app.Resources["IconBoxBg"] = Color.FromArgb(surf.IconBoxBg);
            app.Resources["FieldBg"] = Color.FromArgb(surf.FieldBg);
            app.Resources["SecondaryAction"] = Color.FromArgb(surf.SecondaryAction);
            app.Resources["StageInset"] = Color.FromArgb(surf.StageInset);
            app.Resources["HelperStroke"] = Color.FromArgb(surf.HelperStroke);
            app.Resources["TabBarBg"] = Color.FromArgb(surf.TabBarBg);
            app.Resources["ToggleTrackBg"] = Color.FromArgb(surf.ToggleTrackBg);
            app.Resources["RailTextPrimary"] = Color.FromArgb(surf.RailTextPrimary);
            app.Resources["RailTextSecondary"] = Color.FromArgb(surf.RailTextSecondary);
            app.Resources["RailHoverBrush"] = new SolidColorBrush(Color.FromArgb(surf.RailHover));

            app.Resources["WorkspaceBrush"] = Gradient(surf.WorkspaceStart, surf.WorkspaceMid, surf.WorkspaceEnd);
            app.Resources["PreviewStageBrush"] = Gradient(surf.StageInset, surf.CardHoverBg, surf.Divider);
            app.Resources["PanelBrush"] = Gradient(surf.PanelStart, surf.PanelMid, surf.PanelEnd);
            app.Resources["HeaderBrush"] = Gradient(surf.HeaderStart, surf.HeaderMid, surf.HeaderEnd);
            app.Resources["RailBrush"] = Gradient(surf.RailStart, surf.RailMid, surf.RailEnd);
            app.Resources["WorkspaceLightBrush"] = new SolidColorBrush(Colors.Transparent);
        }
        else
        {
            app.Resources["RailHoverBrush"] = new SolidColorBrush((Color)app.Resources["CardHoverBg"]);
            app.Resources["WorkspaceBrush"] = IsDark
                ? Gradient("#39383C", "#29292D", "#1A1A1D")
                : Gradient("#FFFFFF", "#FAFAF9", "#F1F1EE");
            app.Resources["PreviewStageBrush"] = IsDark
                ? Gradient("#49464A", "#343338", "#242427")
                : Gradient("#F3F3F0", "#EBECE8", "#E1E3DD");
            app.Resources["PanelBrush"] = IsDark
                ? Gradient("#373538", "#2D2C30", "#242427")
                : Gradient("#FFFFFF", "#FCFCFB", "#F6F6F2");
            app.Resources["HeaderBrush"] = IsDark
                ? Gradient("#343437", "#2B2B2D", "#262628")
                : Gradient("#FFFFFF", "#FDFCFA", "#F7F7F4");
            app.Resources["RailBrush"] = IsDark
                ? Gradient("#2D2C30", "#252527", "#202023")
                : new SolidColorBrush(Colors.White);
            app.Resources["WorkspaceLightBrush"] = IsDark
                ? new RadialGradientBrush(new GradientStopCollection
                {
                    new GradientStop(Color.FromArgb("#355A575A"), 0),
                    new GradientStop(Color.FromArgb("#145A575A"), 0.6f),
                    new GradientStop(Colors.Transparent, 1)
                }, new Point(0.35, 0.29), 0.69)
                : new SolidColorBrush(Colors.Transparent);
        }

        // 3. Акцентный цвет (если выбран не Default)
        bool railIsDark = surf?.RailAlwaysDark ?? IsDark;
        if (AccentPreset != ThemeAccentPreset.Default)
        {
            var accentHex = ResolveAccentHex(AccentPreset, CustomAccentHex, IsDark);
            var accent = Color.FromArgb(accentHex);
            var cardBg = (Color)app.Resources["CardBg"];
            var readableInk = ReadableInk(EnsureReadableAccentInk(accent, IsDark), (Color)app.Resources["CardHoverBg"]);
            var railInk = ReadableInk(EnsureReadableAccentInk(accent, railIsDark),
                surf is null ? (Color)app.Resources["CardHoverBg"] : Color.FromArgb(surf.RailHover));

            app.Resources["ActionBg"] = accent;
            app.Resources["ActionHoverBg"] = MixColors(accent, IsDark ? Colors.White : Colors.Black, 0.14);
            app.Resources["ActionText"] = PickContrastingText(accent);
            app.Resources["BrandGreen"] = readableInk;
            app.Resources["AccentGreen"] = MixColors(accent, IsDark ? Colors.White : Colors.Black, 0.08);
            app.Resources["RailSelectedText"] = railInk;
            app.Resources["TabActiveBg"] = MixColors(cardBg, accent, IsDark ? 0.28 : 0.14);
            app.Resources["Primary"] = accent;
            app.Resources["Magenta"] = readableInk;
        }
        else if (railIsDark && !IsDark)
        {
            // Для режима «Тёмная панель» со стандартным янтарным акцентом делаем активный текст рельса светлым
            app.Resources["RailSelectedText"] = Color.FromArgb("#FFBE48");
        }

        app.Resources["RailIndicator"] = Color.FromArgb(railIsDark ? "#FFBE48" : "#D69C38");
        app.Resources["RailFoldColor"] = Color.FromArgb(railIsDark ? "#8FFFBE48" : "#8CD59B38");
        app.Resources["FoldColor"] = Color.FromArgb(IsDark ? "#B3FFBE48" : "#A8D59B38");


        var actionBg = (Color)app.Resources["ActionBg"];
        app.Resources["DraftActionIcon"] = ImageSource.FromFile(
            Contrast(actionBg, Color.FromArgb("#322B22")) >= Contrast(actionBg, Color.FromArgb("#FFC45D"))
                ? "silhouette_draft_light.png" : "silhouette_draft_dark.png");

        // 4. Скругление кнопок
        app.Resources["ButtonCornerRadius"] = GetButtonCornerRadius(CornerPreset);
        app.Resources["ErrorOutline"] = new SolidColorBrush((Color)app.Resources["BadColor"]);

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

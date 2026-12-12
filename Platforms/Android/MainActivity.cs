/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Главная Activity Android-приложения, настройка цветов системных панелей и ориентации
 * СОДЕРЖИМОЕ: MainActivity
 * ЗАВИСИМОСТИ: AndroidX.AppCompat, Microsoft.Maui
 * ==============================================================================
 */
using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;

namespace GosTek;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, WindowSoftInputMode = SoftInput.AdjustResize, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        // Гарантируем сжатие рабочей области при открытии экранной клавиатуры (без перекрытия полей ввода)
        Window?.SetSoftInputMode(SoftInput.AdjustResize);

        ThemeService.ApplyPlatformTheme();
    }
}

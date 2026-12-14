/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Корневой класс приложения .NET MAUI, управление жизненным циклом и окном Windows
 * СОДЕРЖИМОЕ: App
 * ЗАВИСИМОСТИ: Microsoft.Maui.Controls, GosTek.ThemeService, GosTek.Services.TemplateSeeder
 * ==============================================================================
 */
namespace GosTek
{
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();
            Models.DraftStore.Recovery.StorageFailed += () =>
                Views.Controls.Toast.Show("Хранилище черновиков недоступно. Сохраните документ перед выходом.", "alert", 6000);
            ThemeService.Init();
            _ = GosTek.Services.TemplateSeeder.EnsureDefaultTemplatesAsync();
            _ = Task.Run(() => FileSaveService.ClearTemp());
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            var window = new Window(new AppShell());
#if WINDOWS
            var shell = (AppShell)window.Page;
            var header = new Views.Controls.AppHeader();
            var titleBar = new TitleBar { HeightRequest = 54, LeadingContent = header };
            titleBar.SetDynamicResource(VisualElement.BackgroundProperty, "HeaderBrush");
            titleBar.SetDynamicResource(TitleBar.ForegroundColorProperty, "TextPrimary");
            window.TitleBar = titleBar;
            shell.Navigated += (_, _) => header.Section = shell.CurrentPage switch
            {
                Views.FieldsPage => "Документ в центре",
                Views.MainPage or Views.TemplatesPage or Views.ScanPage or Views.CheckPage
                    or Views.ProfilePage or Views.SettingsPage => string.Empty,
                { } page => page.Title,
                _ => string.Empty
            };

            // Минимальные десктопные пропорции окна: 800x600
            window.MinimumWidth = 800;
            window.MinimumHeight = 600;
            // На WinUI Shell.Width может оставаться -1 даже после изменения размера окна.
            window.SizeChanged += (_, _) =>
            {
                if (shell.FlyoutBehavior == FlyoutBehavior.Locked)
                    shell.FlyoutWidth = Views.AppTabBar.WindowsRailWidthFor(window.Width);
            };
            window.Created += (_, _) =>
            {
                ThemeService.ApplyPlatformTheme(window);
                (window.Page as AppShell)?.HookGlobalEscape();
                if (window.Handler?.PlatformView is Microsoft.UI.Xaml.Window native)
                    ProtectDraftsOnClose(native);
            };
#endif
            return window;
        }

#if WINDOWS
        private static void ProtectDraftsOnClose(Microsoft.UI.Xaml.Window native)
        {
            bool asking = false;
            bool confirmed = false;
            var recovery = Models.DraftStore.Recovery;
            native.AppWindow.Closing += async (_, args) =>
            {
                if (confirmed || !recovery.HasSessionChanges)
                    return;
                args.Cancel = true;
                if (asking)
                    return;
                asking = true;
                try
                {
                    var saved = await recovery.FlushAsync();
                    var close = await Views.Dialogs.ConfirmAsync(
                        saved ? "Закрыть GosTek?" : "Черновик не сохранён",
                        saved ? "Есть изменения, не сохранённые в документ. Черновики защищены и будут доступны при следующем запуске."
                              : "Хранилище недоступно. Если выйти сейчас, последние изменения будут потеряны.",
                        saved ? "Закрыть" : "Выйти без сохранения", cancel: "Продолжить работу", danger: !saved);
                    if (close)
                    {
                        confirmed = true;
                        native.DispatcherQueue.TryEnqueue(() => native.Close());
                    }
                }
                finally
                {
                    asking = false;
                }
            };
        }
#endif

        protected override void OnSleep()
        {
            base.OnSleep();
            _ = Models.DraftStore.Recovery.FlushAsync();
            // При сворачивании приложения (особенно на Android) закрываем модальные оверлеи
            Views.SettingsOverlay.Dismiss();
        }

        protected override void OnResume()
        {
            base.OnResume();
            // При возвращении из фона восстанавливаем актуальное состояние темы
            try
            {
                ThemeService.Init();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[App.OnResume] Error: {ex.Message}");
            }
        }
    }
}

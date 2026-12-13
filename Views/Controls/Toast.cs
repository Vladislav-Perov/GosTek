/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Компонент всплывающих уведомлений (Toast Notifications) с векторными иконками и плавной анимацией
 * СОДЕРЖИМОЕ: Toast
 * ЗАВИСИМОСТИ: Microsoft.Maui.Controls, GosTek.Services.HapticHelper, GosTek.Resources.Styles.Icons
 * ==============================================================================
 */
using GosTek.Resources.Styles;
using GosTek.Services;
using Microsoft.Maui.Controls.Shapes;

namespace GosTek.Views.Controls;

/// <summary>
/// Легковесные всплывающие уведомления (тосты), не блокирующие интерфейс.
/// Появляются снизу экрана, отображают векторную иконку с сообщением и плавно исчезают.
/// </summary>
public static class Toast
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private const string SavedDocumentAvatar = "list_avatar_done.png";

    internal static void ShowSavedDocument(string fileName)
        => Show($"Документ сохранён · {fileName}", SavedDocumentAvatar);

    /// <summary>
    /// Отображает всплывающее уведомление поверх текущей активной страницы.
    /// </summary>
    public static void Show(string message, string icon = "check_ok", int durationMs = 2200)
    {
        _ = ShowAsync(message, icon, durationMs);
    }

    /// <summary>
    /// Асинхронное отображение всплывающего уведомления с анимацией.
    /// </summary>
    public static async Task ShowAsync(string message, string icon = "check_ok", int durationMs = 2200)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;

        await Gate.WaitAsync();
        try
        {
            var page = Shell.Current?.CurrentPage ?? Application.Current?.Windows.FirstOrDefault()?.Page;
            if (page is null)
                return;

            var root = EnsureGrid(page);

            HapticHelper.Click();

            View symbol = icon == SavedDocumentAvatar
                ? new ListAvatar { Source = SavedDocumentAvatar, WidthRequest = 44, HeightRequest = 44 }
                : Icons.CreatePath(Icons.ResolvePath(icon), size: 16, strokeColorResource: "BrandGreen");

            var pill = new Border
            {
                BackgroundColor = Color.FromArgb("#0F172A"),
                Stroke = new SolidColorBrush(Color.FromArgb("#334155")),
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 16 },
                Padding = new Thickness(18, 12),
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.End,
                Margin = new Thickness(20, 0, 20, DeviceInfo.Platform == DevicePlatform.Android ? 86 : 40),
                InputTransparent = true,
                ZIndex = 9999,
                Opacity = 0,
                TranslationY = 24,
                Shadow = new Shadow
                {
                    Brush = new SolidColorBrush(Colors.Black),
                    Offset = new Point(0, 4),
                    Radius = 14,
                    Opacity = 0.35f,
                },
                Content = new HorizontalStackLayout
                {
                    Spacing = 10,
                    VerticalOptions = LayoutOptions.Center,
                    Children =
                    {
                        symbol,
                        new Label
                        {
                            Text = message,
                            FontSize = 13.5,
                            FontAttributes = FontAttributes.Bold,
                            TextColor = Colors.White,
                            VerticalOptions = LayoutOptions.Center,
                            LineBreakMode = LineBreakMode.TailTruncation,
                        },
                    },
                },
            };

            // Растягиваем на всю сетку страницы, чтобы тост центрировался по всему экрану
            Grid.SetRow(pill, 0);
            Grid.SetColumn(pill, 0);
            Grid.SetRowSpan(pill, 10);
            Grid.SetColumnSpan(pill, 10);

            root.Add(pill);

            // Анимация появления
            await Task.WhenAll(
                pill.FadeToAsync(1, 180, Easing.CubicOut),
                pill.TranslateToAsync(0, 0, 200, Easing.CubicOut));

            await Task.Delay(durationMs);

            // Анимация скрытия
            await Task.WhenAll(
                pill.FadeToAsync(0, 180, Easing.CubicIn),
                pill.TranslateToAsync(0, 24, 180, Easing.CubicIn));

            root.Remove(pill);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Toast] Ошибка отображения: {ex.Message}");
        }
        finally
        {
            Gate.Release();
        }
    }

    private static Grid EnsureGrid(Page page)
    {
        if (page is ContentPage { Content: Grid grid })
            return grid;

        if (page is not ContentPage contentPage)
            throw new InvalidOperationException("Тост можно показать только на ContentPage.");

        var wrapper = new Grid();
        var old = contentPage.Content;
        contentPage.Content = null;

        if (old is not null)
            wrapper.Add(old);

        contentPage.Content = wrapper;
        return wrapper;
    }
}

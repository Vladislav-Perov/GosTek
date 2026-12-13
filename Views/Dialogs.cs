/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Кроссплатформенный движок модальных диалоговых окон и шторок выбора по дизайн-системе
 * СОДЕРЖИМОЕ: Dialogs, DialogButton, DialogKind, DialogButtonStyle
 * ЗАВИСИМОСТИ: Microsoft.Maui.Controls, GosTek.ThemeService
 * ==============================================================================
 */
using Microsoft.Maui.Controls.Shapes;
using GosTek.Resources.Styles;
using GosTek.Views.Controls;

namespace GosTek.Views;

/// <summary>Смысл окна: от него зависят цвет и значок.</summary>
public enum DialogKind
{
    /// <summary>Синий кружок «i».</summary>
    Info,
    /// <summary>Зелёная галочка в круге.</summary>
    Success,
    /// <summary>Жёлтый треугольник: «Сохранить с ошибками?».</summary>
    Warning,
    /// <summary>Красный треугольник: ошибки («Не удалось сохранить»).</summary>
    Danger,
    /// <summary>Красная корзина: удаление данных.</summary>
    Delete,
    /// <summary>Синяя дискета: вопросы про сохранение.</summary>
    Question,
}

/// <summary>Вид кнопки окна.</summary>
public enum DialogButtonStyle
{
    /// <summary>Главная: изумрудная заливка.</summary>
    Primary,
    /// <summary>Опасная: красная заливка (удаление).</summary>
    Danger,
    /// <summary>Красная рамка без заливки («Выйти без сохранения»).</summary>
    DangerOutline,
    /// <summary>Серая рамка («Отмена», «Остаться»).</summary>
    Secondary,
}

public sealed record DialogButton(string Text, DialogButtonStyle Style = DialogButtonStyle.Secondary);

/// <summary>
/// Окна подтверждения в одном стиле: на телефоне шторка снизу, на ПК карточка по центру.
/// Кнопки на всю ширину, главная сверху, «Отмена» внизу.
/// Окно рисуется поверх текущей страницы и работает одинаково на Android и Windows.
/// </summary>
public static class Dialogs
{
    private const double PhoneMaxWidth = 600;   // уже этого: шторка снизу, шире: карточка по центру
    private const double CardWidth = 400;

    private static readonly SemaphoreSlim Gate = new(1, 1);   // окна показываются по очереди
    private static Action? _dismiss;                          // закрыть текущее окно как «отмена»

    /// <summary>Окно с одной кнопкой. По умолчанию «Понятно».</summary>
    public static Task AlertAsync(string title, string text, DialogKind kind = DialogKind.Info, string ok = "Понятно")
        => ChoiceAsync(title, text, kind, new DialogButton(ok, DialogButtonStyle.Primary));

    /// <summary>Подтверждение: true — нажали главную кнопку. danger = true: красная кнопка (удаление).</summary>
    public static async Task<bool> ConfirmAsync(string title, string text, string accept,
        DialogKind kind = DialogKind.Warning, string cancel = "Отмена", bool danger = false)
    {
        var index = await ChoiceAsync(title, text, kind,
            new DialogButton(accept, danger ? DialogButtonStyle.Danger : DialogButtonStyle.Primary),
            new DialogButton(cancel));

        return index == 0;
    }

    /// <summary>Возвращает индекс выбранной кнопки или -1 при отмене.</summary>
    public static Task<int> ChoiceAsync(string title, string text, DialogKind kind, params DialogButton[] buttons)
        => RunAsync(title, text, kind, buttons);

    internal static Task<int> DocumentSavedAsync(string title, string text, params DialogButton[] buttons)
        => RunAsync(title, text, DialogKind.Success, buttons, documentSaved: true);

    internal static async Task<int> OptionsAsync(string title, IReadOnlyList<string> options, int selected = -1)
    {
        if (options.Count == 0)
            return -1;

        var buttons = options.Select((option, index) => new DialogButton(option,
            index == selected ? DialogButtonStyle.Primary : DialogButtonStyle.Secondary)).ToArray();
        return await RunAsync(title, string.Empty, DialogKind.Question, buttons, optionsList: true);
    }

    internal static Task<int> PanelAsync(string title, View content, params DialogButton[] buttons)
        => RunAsync(title, string.Empty, DialogKind.Question, buttons, body: content, width: 500);

    internal static Task<int> PanelAsync(string title, Func<Action<int>, View> createContent, params DialogButton[] buttons)
        => RunAsync(title, string.Empty, DialogKind.Question, buttons, width: 500, createBody: createContent);

    internal static async Task<string?> PromptAsync(string title, string text,
        string accept = "Готово", string cancel = "Отмена", string placeholder = "",
        int maxLength = 200, string initialValue = "")
    {
        var entry = new Entry
        {
            Text = initialValue,
            Placeholder = placeholder,
            MaxLength = maxLength,
            ReturnType = ReturnType.Done
        };
        entry.SetDynamicResource(Entry.PlaceholderColorProperty, "TextSecondary");
        SemanticProperties.SetDescription(entry, string.IsNullOrEmpty(placeholder) ? text : placeholder);
        var field = new Border { Content = entry, StyleClass = ["FieldBox"] };
        int result = await RunAsync(title, text, DialogKind.Question,
            [new(accept, DialogButtonStyle.Primary), new(cancel)], field, entry);
        return result == 0 ? entry.Text : null;
    }

    private static async Task<int> RunAsync(string title, string text, DialogKind kind, DialogButton[] buttons,
        View? body = null, Entry? input = null, bool optionsList = false, double width = CardWidth,
        Func<Action<int>, View>? createBody = null, bool documentSaved = false)
    {
        var page = Shell.Current?.CurrentPage ?? Application.Current?.Windows.FirstOrDefault()?.Page;
        if (page is null)
            return -1;

        await Gate.WaitAsync();
        try
        {
            if (Shell.Current is { } shell && shell.CurrentPage != page)
                return -1;

            return await ShowAsync(page, title, text, kind, buttons, body, input, optionsList, width, createBody, documentSaved);
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>Для кнопки «Назад» на Android: закрывает окно, если оно открыто. true — окно было.</summary>
    public static bool TryDismiss()
    {
        var dismiss = _dismiss;
        if (dismiss is null)
            return false;

        dismiss();
        return true;
    }

    // =====================================================================
    //  ОТРИСОВКА
    // =====================================================================

    private static async Task<int> ShowAsync(Page page, string title, string text, DialogKind kind,
        DialogButton[] buttons, View? body, Entry? input, bool optionsList, double width,
        Func<Action<int>, View>? createBody, bool documentSaved)
    {
        var root = EnsureGrid(page);
        var phone = (page.Width > 0 ? page.Width : 400) < PhoneMaxWidth;
        var dark = ThemeService.IsDark;

        var cardBg = Res("CardBg", dark ? "#202C3B" : "#FFFFFF");
        var stroke = Res("CardStroke", dark ? "#405066" : "#D6E0EA");
        var textPrimary = Res("TextPrimary", dark ? "#EEF3FA" : "#17283B");
        var textSecondary = Res("TextSecondary", dark ? "#BBC9DA" : "#485B70");
        var (iconBg, iconFg, glyph) = IconStyle(kind, dark);

        var tcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var done = false;

        // Объявлены заранее: на них ссылается Close(), который кнопки вызывают позже
        Border card = null!;
        Grid overlay = null!;

        // ----- затемнение -----
        var scrim = new BoxView { Color = Color.FromArgb(SettingsOverlay.IsOpen ? "#40000000" : "#8A000000"), Opacity = 0 };

        // ----- содержимое карточки -----
        var content = new VerticalStackLayout { Spacing = 0 };

        if (phone)
        {
            content.Add(new BoxView
            {
                WidthRequest = 42,
                HeightRequest = 4,
                CornerRadius = 2,
                HorizontalOptions = LayoutOptions.Center,
                Margin = new Thickness(0, 0, 0, 16),
                Color = stroke,
            });
        }

        View icon = documentSaved
            ? new ListAvatar { Source = "list_avatar_done.png", VerticalOptions = LayoutOptions.Start }
            : new Border
        {
            WidthRequest = 46,
            HeightRequest = 46,
            VerticalOptions = LayoutOptions.Start,
            StrokeThickness = 0,
            BackgroundColor = iconBg,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(14) },
            Content = new Microsoft.Maui.Controls.Shapes.Path
            {
                Data = (Geometry)new PathGeometryConverter().ConvertFromInvariantString(glyph)!,
                Stroke = new SolidColorBrush(iconFg),
                StrokeThickness = 2,
                StrokeLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Aspect = Stretch.Uniform,
                WidthRequest = 26,
                HeightRequest = 26,
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
            },
        };

        var message = new VerticalStackLayout { Spacing = 6 };
        message.Add(new Label
        {
            Text = title,
            TextColor = textPrimary,
            FontSize = 18.5,
            FontAttributes = FontAttributes.Bold,
        });

        if (!string.IsNullOrWhiteSpace(text))
        {
            message.Add(new Label
            {
                Text = text,
                TextColor = textSecondary,
                FontSize = 16,
                LineHeight = 1.25,
            });
        }

        var head = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Star),
            },
            ColumnSpacing = 14,
        };
        head.Add(icon, 0, 0);
        head.Add(new ScrollView
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Never,
            MaximumHeightRequest = Math.Max(120, (page.Height > 0 ? page.Height : 700) * 0.45),
            Content = message,
        }, 1, 0);
        content.Add(head);
        body ??= createBody?.Invoke(Close);
        if (body is not null)
        {
            body.Margin = new Thickness(body.Margin.Left, body.Margin.Top + 16, body.Margin.Right, body.Margin.Bottom);
            content.Add(body);
        }

        var actions = buttons.Select((button, index) => (Button: button, Index: index));
        if (!optionsList)
            actions = actions.OrderBy(action => action.Button.Style == DialogButtonStyle.Secondary ? 1 : 0);

        var buttonStack = new VerticalStackLayout { Spacing = 8 };
        Button? selectedButton = null;
        foreach (var (button, index) in actions)
        {
            var control = MakeButton(button, dark, stroke, textPrimary, () => Close(index));
            if (optionsList && button.Style == DialogButtonStyle.Primary)
            {
                selectedButton = control;
                SemanticProperties.SetDescription(control, $"{button.Text}, выбрано");
            }

            buttonStack.Add(control);
        }

        if (optionsList)
        {
            // Отмена остаётся видимой, когда список вариантов длинный.
            var optionsScroll = new ScrollView
            {
                Content = buttonStack,
                MaximumHeightRequest = Math.Clamp(page.Height * 0.53, 144, 390),
                Margin = new Thickness(0, 16, 0, 0)
            };
            content.Add(optionsScroll);
            var cancel = MakeButton(new DialogButton("Отмена"), dark, stroke, textPrimary, () => Close(-1));
            cancel.Margin = new Thickness(0, 10, 0, 0);
            content.Add(cancel);
        }
        else if (buttonStack.Children.Count > 0)
        {
            buttonStack.Margin = new Thickness(0, 16, 0, 0);
            content.Add(buttonStack);
        }

        // ----- сама карточка -----
        card = new Border
        {
            BackgroundColor = cardBg,
            Stroke = new SolidColorBrush(stroke),
            StrokeThickness = 1,
            Padding = phone ? new Thickness(22, 14, 22, 28) : new Thickness(24, 24, 24, 22),
            StrokeShape = new RoundRectangle
            {
                CornerRadius = phone ? new CornerRadius(26, 26, 0, 0) : new CornerRadius(22),
            },
            HorizontalOptions = phone ? LayoutOptions.Fill : LayoutOptions.Center,
            VerticalOptions = phone ? LayoutOptions.End : LayoutOptions.Center,
            WidthRequest = phone ? -1 : width,
            Margin = phone ? new Thickness(0, 0, 0, -1) : new Thickness(16),
            Content = content,
            Shadow = new Shadow
            {
                Brush = new SolidColorBrush(Colors.Black),
                Offset = new Point(0, 8),
                Radius = 24,
                Opacity = 0.22f,
            },
        };

        // Нажатие на саму карточку не должно закрывать окно
        card.GestureRecognizers.Add(new TapGestureRecognizer());

        overlay = new Grid { ZIndex = SettingsOverlay.OverlayZIndex + 1, InputTransparent = false };
        overlay.Add(scrim);
        overlay.Add(card);

        Grid.SetRowSpan(overlay, Math.Max(1, root.RowDefinitions.Count));
        Grid.SetColumnSpan(overlay, Math.Max(1, root.ColumnDefinitions.Count));

        scrim.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => Close(-1)) });

        // Начальное положение до анимации
        if (phone)
        {
            card.TranslationY = (page.Height > 0 ? page.Height : 800);
        }
        else
        {
            card.Opacity = 0;
            card.Scale = 0.94;
        }

        root.Add(overlay);
        _dismiss = () => Close(-1);
        page.Disappearing += OnPageDisappearing;
        if (input is not null)
            input.Completed += OnInputCompleted;

        _ = Open();
        return await tcs.Task;

        void OnPageDisappearing(object? sender, EventArgs e) => Close(-1);

        void OnInputCompleted(object? sender, EventArgs e) => Close(0);

        // ----- анимации -----
        async Task Open()
        {
            try
            {
                await Task.Yield();

                if (phone)
                {
                    await Task.WhenAll(
                        scrim.FadeToAsync(1, 180, Easing.CubicOut),
                        card.TranslateToAsync(0, 0, 260, Easing.CubicOut));
                }
                else
                {
                    await Task.WhenAll(
                        scrim.FadeToAsync(1, 160, Easing.CubicOut),
                        card.FadeToAsync(1, 160, Easing.CubicOut),
                        card.ScaleToAsync(1, 180, Easing.CubicOut));
                }

                if (!done)
                {
                    if (input is not null)
                        input.Focus();
                    else if (!phone)
                        (selectedButton ?? buttonStack.Children.OfType<Button>().FirstOrDefault())?.Focus();
                }
            }
            catch (Exception ex)
            {
                // анимация не должна ломать окно
                System.Diagnostics.Debug.WriteLine("Ошибка: " + ex.Message);
            }
        }

        async void Close(int result)
        {
            if (done)
                return;

            done = true;
            page.Disappearing -= OnPageDisappearing;
            if (input is not null)
            {
                input.Completed -= OnInputCompleted;
                input.Unfocus();
            }

            try
            {
                if (phone)
                {
                    await Task.WhenAll(
                        scrim.FadeToAsync(0, 160, Easing.CubicIn),
                        card.TranslateToAsync(0, card.Height + 40, 200, Easing.CubicIn));
                }
                else
                {
                    await Task.WhenAll(
                        scrim.FadeToAsync(0, 140, Easing.CubicIn),
                        card.FadeToAsync(0, 140, Easing.CubicIn),
                        card.ScaleToAsync(0.96, 140, Easing.CubicIn));
                }
            }
            catch (Exception ex)
            {
                // не мешаем закрытию
                System.Diagnostics.Debug.WriteLine("Ошибка: " + ex.Message);
            }

            root.Remove(overlay);
            _dismiss = null;
            tcs.TrySetResult(result);
        }
    }

    private static Button MakeButton(DialogButton button, bool dark, Color stroke, Color primaryText, Action onTap)
    {
        var (background, foreground, border) = button.Style switch
        {
            DialogButtonStyle.Primary => (Res("ActionBg", "#FFC45D"), Res("ActionText", "#282014"), Colors.Transparent),
            DialogButtonStyle.Danger => (Color.FromArgb("#B42318"), Colors.White, Colors.Transparent),
            DialogButtonStyle.DangerOutline => (Colors.Transparent, Res("BadColor", dark ? "#FFABA4" : "#B42318"), stroke),
            _ => (Res("SecondaryAction", dark ? "#37373A" : "#F5F5F2"), primaryText, stroke)
        };

        var control = new Button
        {
            Text = button.Text,
            BackgroundColor = background,
            TextColor = foreground,
            BorderColor = border,
            BorderWidth = button.Style is DialogButtonStyle.DangerOutline or DialogButtonStyle.Secondary ? 1 : 0,
            CornerRadius = 8,
            MinimumHeightRequest = 42,
            Padding = new Thickness(12, 8)
        };
        control.Clicked += (_, _) => onTap();
        return control;
    }

    // Цвет плашки, цвет значка и контур значка для каждого смысла окна
    private static (Color Bg, Color Fg, string Glyph) IconStyle(DialogKind kind, bool dark) => kind switch
    {
        DialogKind.Warning => (Res("WarnSoftBg", dark ? "#453720" : "#FCEFD6"), Res("WarnColor", dark ? "#F1C778" : "#805003"), Icons.AlertTriangle),
        DialogKind.Danger => (Res("BadSoftBg", dark ? "#4A2625" : "#FBE5E2"), Res("BadColor", dark ? "#FFABA4" : "#B42318"), Icons.AlertTriangle),
        DialogKind.Delete => (Res("BadSoftBg", dark ? "#4A2625" : "#FBE5E2"), Res("BadColor", dark ? "#FFABA4" : "#B42318"), Icons.Trash),
        DialogKind.Success => (Res("IconBoxBg", dark ? "#2C405A" : "#E4EBF4"), Res("BrandGreen", dark ? "#BACBD9" : "#203C62"), Icons.Check),
        DialogKind.Question => (Res("IconBoxBg", dark ? "#38383A" : "#EBEBE7"), Res("BrandGreen", dark ? "#FFBE48" : "#754900"), Icons.Save),
        _ => (Res("IconBoxBg", dark ? "#38383A" : "#EBEBE7"), Res("BrandGreen", dark ? "#FFBE48" : "#754900"), Icons.Info),
    };

    // Цвет из ресурсов темы; если ресурса нет, берём запасной
    private static Color Res(string key, string fallback)
        => Application.Current?.Resources.TryGetValue(key, out var value) == true && value is Color color
            ? color
            : Color.FromArgb(fallback);

    // Корень страницы должен быть Grid, чтобы положить окно поверх всего. Если нет, оборачиваем.
    private static Grid EnsureGrid(Page page)
    {
        if (page is ContentPage { Content: Grid grid })
            return grid;

        if (page is not ContentPage contentPage)
            throw new InvalidOperationException("Окно можно показать только на ContentPage.");

        var wrapper = new Grid();
        var old = contentPage.Content;
        contentPage.Content = null;

        if (old is not null)
            wrapper.Add(old);

        contentPage.Content = wrapper;
        return wrapper;
    }
}

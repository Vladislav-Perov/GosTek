using GosTek.Views.Controls;
using Microsoft.Maui.Controls.Shapes;

namespace GosTek.Views;

public sealed class SettingsPage : ContentPage
{
    private readonly ChoiceField _theme;
    private readonly ChoiceField _preview;
    private readonly ChoiceField _format;
    private readonly ChoiceField _help;
    private readonly ChoiceField _motion;

    public SettingsPage()
    {
        Title = "Настройки";
        Shell.SetNavBarIsVisible(this, false);
        Shell.SetTabBarIsVisible(this, false);
        SetDynamicResource(BackgroundProperty, "WorkspaceBrush");

        bool desktop = DeviceInfo.Platform == DevicePlatform.WinUI;
        var body = new VerticalStackLayout
        {
            Padding = desktop ? new Thickness(38, 42, 38, 24) : new Thickness(16, 22),
            Spacing = 22
        };
        var heading = new VerticalStackLayout { Spacing = 8 };
        heading.Add(Text("Настройки", desktop ? 32 : 28, "TextPrimary", bold: true));
        heading.Add(Text("Оформление и параметры работы с документами.", 15, "TextSecondary"));
        body.Add(heading);

        var rows = new VerticalStackLayout();
        _theme = AddRow(rows, "silhouette_settings", "Тема", "Цвета интерфейса и рабочей области.",
            ["Белая тема", "Тёмная тема"], index =>
                ThemeService.SetMode(index == 0 ? ThemeMode.Light : ThemeMode.Dark));
        _preview = AddRow(rows, "silhouette_preview", "Предпросмотр", "Размер страницы при открытии документа.",
            ["Страница целиком", "По ширине"], index => SettingsService.FitPreviewPage = index == 0);
        _format = AddRow(rows, "silhouette_save", "Формат сохранения", "Формат файла, предложенный по умолчанию.",
            ["PDF", "DOCX"], index => SettingsService.PreferPdf = index == 0);
        _help = AddRow(rows, null, "Помощник «Ліст»", "Подсказки о незаполненных полях.",
            ["Включён", "Выключен"], index => SettingsService.ShowFieldHelp = index == 0);

        _motion = AddRow(rows, "silhouette_help", "Анимация Ліста", "Плавное появление помощника.",
            ["Включена", "Выключена"], index => SettingsService.MascotAnimationEnabled = index == 0);

        var card = new Border
        {
            Padding = desktop ? new Thickness(20, 6, 20, 14) : new Thickness(12, 4),
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            Content = rows
        };
        card.SetDynamicResource(BackgroundColorProperty, "CardBg");
        card.SetDynamicResource(Border.StrokeProperty, "CardStroke");
        body.Add(card);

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
        layout.Add(new ScrollView { Content = body }, 0, 1);
        Content = layout;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _theme.SelectedIndex = ThemeService.IsDark ? 1 : 0;
        _preview.SelectedIndex = SettingsService.FitPreviewPage ? 0 : 1;
        _format.SelectedIndex = SettingsService.PreferPdf ? 0 : 1;
        _motion.SelectedIndex = SettingsService.MascotAnimationEnabled ? 0 : 1;
        _help.SelectedIndex = SettingsService.ShowFieldHelp ? 0 : 1;
    }

    private static ChoiceField AddRow(VerticalStackLayout rows, string? icon, string title,
        string description, string[] options, Action<int> set)
    {
        var labels = new VerticalStackLayout { Spacing = 6, VerticalOptions = LayoutOptions.Center };
        labels.Add(Text(title, 16, "TextPrimary", bold: true));
        labels.Add(Text(description, 13, "TextSecondary"));

        bool desktop = DeviceInfo.Platform == DevicePlatform.WinUI;
        var picker = new ChoiceField
        {
            Title = title, ItemsSource = options, FontSize = 13, VerticalOptions = LayoutOptions.Center,
            WidthRequest = desktop ? 172 : -1
        };
        picker.SetDynamicResource(Button.TextColorProperty, "TextPrimary");
        picker.SetDynamicResource(BackgroundColorProperty, "SecondaryAction");
        picker.SelectedIndexChanged += (_, _) =>
        {
            if (picker.SelectedIndex >= 0)
                set(picker.SelectedIndex);
        };

        var row = new Grid
        {
            ColumnDefinitions = { new(new GridLength(52)), new(GridLength.Star), new(GridLength.Auto) },
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto) },
            ColumnSpacing = 13, RowSpacing = 6,
            Padding = desktop ? new Thickness(0, 21) : new Thickness(0, 14),
            MinimumHeightRequest = desktop ? 100 : 0
        };
        row.Add(icon is null ? new ListAvatar() : new IconView { Icon = icon, IconColor = "BrandGreen", Size = 20 });
        row.Add(labels, 1);
        row.Add(picker, desktop ? 2 : 1, desktop ? 0 : 1);
        rows.Add(row);
        var divider = new BoxView { HeightRequest = 1 };
        divider.SetDynamicResource(BoxView.ColorProperty, "Divider");
        rows.Add(divider);
        return picker;
    }

    private static Label Text(string text, double size, string color, bool bold = false)
    {
        var label = new Label { Text = text, FontSize = size, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None };
        label.SetDynamicResource(Label.TextColorProperty, color);
        return label;
    }
}

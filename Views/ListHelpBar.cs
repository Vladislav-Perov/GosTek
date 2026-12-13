using GosTek.Views.Controls;
using Microsoft.Maui.Controls.Shapes;

namespace GosTek.Views;

public sealed class ListHelpBar : ContentView
{
    private readonly Button _action = new() { Text = "К пустому полю" };
    private readonly ListAvatar _portrait = new();
    private bool _isHintAvatar;

    public event EventHandler? HelpRequested;

    public ListHelpBar()
    {
        var caption = new Label
        {
            Text = "Ліст",
            FontSize = 15,
            FontAttributes = FontAttributes.Bold,
            VerticalOptions = LayoutOptions.Center
        };
        caption.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        _action.SetDynamicResource(Button.TextColorProperty, "BrandGreen");
        _action.SetDynamicResource(Button.BorderColorProperty, "BrandGreen");
        _action.BackgroundColor = Colors.Transparent;
        _action.SetAppTheme<ImageSource>(Button.ImageSourceProperty,
            "silhouette_help_light.png", "silhouette_help_dark.png");
        _action.BorderWidth = 1;
        _action.FontSize = 13;
        _action.Padding = new Thickness(10, 4);
        _action.MinimumHeightRequest = 34;
        _action.Clicked += (_, _) => HelpRequested?.Invoke(this, EventArgs.Empty);

        var divider = new BoxView { WidthRequest = 1, HeightRequest = 24, VerticalOptions = LayoutOptions.Center };
        divider.SetDynamicResource(BoxView.ColorProperty, "AccentGreen");

        var description = new Label
        {
            Text = "Помощь с полями", FontSize = 13, VerticalOptions = LayoutOptions.Center,
            LineBreakMode = LineBreakMode.TailTruncation
        };
        description.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        var heading = new Grid
        {
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star) }, ColumnSpacing = 6
        };
        heading.Add(caption);
        if (DeviceInfo.Platform == DevicePlatform.WinUI)
            heading.Add(description, 1);

        var row = new Grid
        {
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
            ColumnSpacing = 10
        };
        row.Add(_portrait, 0);
        row.Add(divider, 1);
        row.Add(heading, 2);
        row.Add(_action, 3);

        var surface = new Border
        {
            StrokeShape = new RoundRectangle { CornerRadius = 9 },
            Padding = new Thickness(10, 5),
            Content = row
        };
        surface.SetDynamicResource(VisualElement.BackgroundColorProperty, "CardBg");
        surface.SetDynamicResource(Border.StrokeProperty, "HelperStroke");
        Content = surface;
    }

    public void SetMissingFieldAvailable(bool available, bool showHintAvatar = false)
    {
        bool isHintAvatar = available && showHintAvatar;
        if (_isHintAvatar != isHintAvatar)
        {
            _isHintAvatar = isHintAvatar;
            _portrait.Source = isHintAvatar ? "list_avatar_hint.png" : "list_avatar_standard.png";
        }
        _action.Text = available ? "К пустому полю" : "Все поля заполнены";
        _action.IsEnabled = available;
    }
}

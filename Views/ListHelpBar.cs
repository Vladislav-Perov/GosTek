using Microsoft.Maui.Controls.Shapes;

namespace GosTek.Views;

public sealed class ListHelpBar : ContentView
{
    private readonly Button _action = new() { Text = "К пустому полю" };

    public event EventHandler? HelpRequested;

    public ListHelpBar()
    {
        var image = new Image
        {
            Source = "milk_mascot_work.png",
            Aspect = Aspect.AspectFit,
            WidthRequest = 42,
            HeightRequest = 42,
            InputTransparent = true
        };
        var portrait = new Grid { WidthRequest = 44, HeightRequest = 44 };
        portrait.Children.Add(image);

        var caption = new Label
        {
            Text = "Гостик",
            FontSize = 15,
            FontAttributes = FontAttributes.Bold,
            VerticalOptions = LayoutOptions.Center
        };
        caption.SetDynamicResource(Label.TextColorProperty, "TextPrimary");
        _action.SetDynamicResource(Button.TextColorProperty, "BrandGreen");
        _action.SetDynamicResource(Button.BorderColorProperty, "BrandGreen");
        _action.BackgroundColor = Colors.Transparent;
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
        row.Add(portrait, 0);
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

    public void SetMissingFieldAvailable(bool available)
    {
        _action.Text = available ? "К пустому полю" : "Все поля заполнены";
        _action.IsEnabled = available;
    }
}

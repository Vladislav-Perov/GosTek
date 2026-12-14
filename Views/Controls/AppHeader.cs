namespace GosTek.Views.Controls;

public sealed class AppHeader : ContentView
{
    public static readonly BindableProperty SectionProperty = BindableProperty.Create(
        nameof(Section), typeof(string), typeof(AppHeader), string.Empty);

    public string Section
    {
        get => (string)GetValue(SectionProperty);
        set => SetValue(SectionProperty, value);
    }

    public AppHeader()
    {
        HeightRequest = 54;
        var brand = new Label
        {
            Text = "GosTek", FontSize = 22, FontAttributes = FontAttributes.Bold,
            VerticalOptions = LayoutOptions.Center
        };
        brand.SetDynamicResource(Label.TextColorProperty, "TextPrimary");

        var icon = new IconView { Icon = "gostek-mark", Size = 21 };
        var divider = new BoxView { WidthRequest = 1, HeightRequest = 22, VerticalOptions = LayoutOptions.Center };
        divider.SetDynamicResource(BoxView.ColorProperty, "Divider");

        var section = new Label { FontSize = 13, VerticalOptions = LayoutOptions.Center };
        section.SetDynamicResource(Label.TextColorProperty, "TextSecondary");
        section.SetBinding(Label.TextProperty, new Binding(nameof(Section), source: this));
        section.IsVisible = divider.IsVisible = !string.IsNullOrWhiteSpace(Section);
        PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(Section))
                section.IsVisible = divider.IsVisible = !string.IsNullOrWhiteSpace(Section);
        };

        var row = new HorizontalStackLayout
        {
            Padding = new Thickness(20, 0), Spacing = 10,
            Children = { icon, brand, divider, section }
        };
        var line = new BoxView { HeightRequest = 1, VerticalOptions = LayoutOptions.End, InputTransparent = true };
        line.SetDynamicResource(BoxView.ColorProperty, "Divider");
        var layout = new Grid { Children = { row } };
        if (DeviceInfo.Platform != DevicePlatform.WinUI)
        {
            layout.Add(line);
            layout.SetDynamicResource(BackgroundProperty, "HeaderBrush");
        }
        Content = layout;
    }
}

using Microsoft.Maui.Controls.Shapes;

namespace GosTek.Views.Controls;

public sealed class ListAvatar : Border
{
    private readonly Image _portrait = new()
    {
        Source = "list_avatar_standard.png",
        Aspect = Aspect.AspectFit,
    };

    public ImageSource Source
    {
        get => _portrait.Source;
        set => _portrait.Source = value;
    }

    public ListAvatar()
    {
        WidthRequest = 52;
        HeightRequest = 52;
        HorizontalOptions = LayoutOptions.Center;
        VerticalOptions = LayoutOptions.Center;
        InputTransparent = true;
        StrokeThickness = 0;
        StrokeShape = new RoundRectangle { CornerRadius = 9 };
        SetDynamicResource(BackgroundColorProperty, "ListAvatarBg");
        Content = _portrait;
        Loaded += (_, _) =>
        {
            if (!SettingsService.MascotAnimationEnabled || Helpers.AnimationHelper.ReduceMotionEnabled)
                return;
            _portrait.Opacity = 0.65;
            _ = _portrait.FadeToAsync(1, 180, Easing.CubicOut);
        };
    }
}

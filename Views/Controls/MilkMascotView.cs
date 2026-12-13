/*
 * ==============================================================================
 * НАЗНАЧЕНИЕ: Лёгкий анимированный компонент персонажа «Гостик» для загрузок, пустых состояний и подсказок
 * СОДЕРЖИМОЕ: MilkMascotView, MilkMascotPose
 * ЗАВИСИМОСТИ: Microsoft.Maui.Controls, GosTek.Helpers.AnimationHelper
 * ==============================================================================
 */
using GosTek.Helpers;

namespace GosTek.Views.Controls;

public enum MilkMascotPose
{
    Greet,
    Work,
    Inspect,
    Done
}

/// <summary>
/// Отображает образ персонажа «Гостик» с плавной ненавязчивой микроанимацией.
/// Автоматически останавливает цикл анимации при скрытии или выгрузке элемента.
/// </summary>
public sealed class MilkMascotView : ContentView
{
    private readonly Image _image;
    private CancellationTokenSource? _animCts;
    private bool _isLoaded;

    public static readonly BindableProperty PoseProperty =
        BindableProperty.Create(
            nameof(Pose),
            typeof(MilkMascotPose),
            typeof(MilkMascotView),
            MilkMascotPose.Greet,
            propertyChanged: (bindable, _, _) => ((MilkMascotView)bindable).UpdateSource());

    public static readonly BindableProperty SizeProperty =
        BindableProperty.Create(
            nameof(Size),
            typeof(double),
            typeof(MilkMascotView),
            64.0,
            propertyChanged: (bindable, _, _) => ((MilkMascotView)bindable).UpdateSize());

    public static readonly BindableProperty AnimateProperty =
        BindableProperty.Create(
            nameof(Animate),
            typeof(bool),
            typeof(MilkMascotView),
            true,
            propertyChanged: (bindable, _, _) => ((MilkMascotView)bindable).SyncAnimation());

    public MilkMascotPose Pose
    {
        get => (MilkMascotPose)GetValue(PoseProperty);
        set => SetValue(PoseProperty, value);
    }

    public double Size
    {
        get => (double)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    public bool Animate
    {
        get => (bool)GetValue(AnimateProperty);
        set => SetValue(AnimateProperty, value);
    }

    public MilkMascotView()
    {
        InputTransparent = true;
        _image = new Image
        {
            Aspect = Aspect.AspectFit,
            InputTransparent = true,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
        };
        Content = _image;
        UpdateSize();
        UpdateSource();

        Loaded += (_, _) =>
        {
            _isLoaded = true;
            SettingsService.Changed -= OnSettingsChanged;
            SettingsService.Changed += OnSettingsChanged;
            SyncAnimation();
        };
        Unloaded += (_, _) =>
        {
            _isLoaded = false;
            SettingsService.Changed -= OnSettingsChanged;
            StopAnimation();
        };
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsVisible))
                SyncAnimation();
        };
    }

    private void UpdateSize()
    {
        WidthRequest = Size;
        HeightRequest = Size;
        _image.WidthRequest = Size;
        _image.HeightRequest = Size;
    }

    private void UpdateSource()
    {
        _image.Source = Pose switch
        {
            MilkMascotPose.Work => "milk_mascot_work.png",
            MilkMascotPose.Inspect => "milk_mascot_inspect.png",
            MilkMascotPose.Done => "milk_mascot_done.png",
            _ => "milk_mascot_greet.png",
        };
        SyncAnimation();
    }

    private void OnSettingsChanged() => MainThread.BeginInvokeOnMainThread(SyncAnimation);

    private void SyncAnimation()
    {
        if (!_isLoaded || !IsVisible || !Animate || AnimationHelper.ReduceMotionEnabled)
        {
            StopAnimation();
            return;
        }

        if (_animCts is not null)
            return;

        _animCts = new CancellationTokenSource();
        _ = RunLoopAsync(_animCts.Token);
    }

    private void StopAnimation()
    {
        _animCts?.Cancel();
        _animCts?.Dispose();
        _animCts = null;
        try
        {
            _image.CancelAnimations();
            _image.TranslationY = 0;
            _image.Rotation = 0;
            _image.Scale = 1.0;
        }
        catch
        {
            // Игнорируем при разрушении визуального дерева
        }
    }

    private async Task RunLoopAsync(CancellationToken token)
    {
        try
        {
            if (Pose == MilkMascotPose.Done)
            {
                _image.Scale = 0.88;
                await _image.ScaleToAsync(1.06, 220, Easing.CubicOut);
                if (!token.IsCancellationRequested)
                    await _image.ScaleToAsync(1.0, 180, Easing.CubicInOut);
            }

            while (!token.IsCancellationRequested)
            {
                double bob = Pose == MilkMascotPose.Work ? -4.5 : -3.0;
                double tilt = Pose == MilkMascotPose.Greet ? -2.2 : Pose == MilkMascotPose.Inspect ? 1.5 : -1.0;

                await Task.WhenAll(
                    _image.TranslateToAsync(0, bob, 1100, Easing.SinInOut),
                    _image.RotateToAsync(tilt, 1100, Easing.SinInOut));

                if (token.IsCancellationRequested)
                    break;

                await Task.WhenAll(
                    _image.TranslateToAsync(0, 0, 1100, Easing.SinInOut),
                    _image.RotateToAsync(0, 1100, Easing.SinInOut));
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch
        {
        }
    }
}

namespace GosTek.Views.Controls;

/// <summary>Тонкие параллельные линии со сгибом в нижнем углу поверхности.</summary>
public sealed class FoldLines : GraphicsView, IDrawable
{
    public static readonly BindableProperty LineColorProperty = BindableProperty.Create(
        nameof(LineColor), typeof(Color), typeof(FoldLines), Colors.Transparent,
        propertyChanged: (view, _, _) => ((FoldLines)view).Invalidate());

    public Color LineColor
    {
        get => (Color)GetValue(LineColorProperty);
        set => SetValue(LineColorProperty, value);
    }

    public bool Compact { get; set; }

    public FoldLines()
    {
        Drawable = this;
        InputTransparent = true;
        SetDynamicResource(LineColorProperty, "FoldColor");
    }

    void IDrawable.Draw(ICanvas canvas, RectF bounds)
    {
        float width = Compact ? bounds.Width : bounds.Width * 0.55f;
        float height = Math.Min(bounds.Height * (Compact ? 0.13f : 0.36f), width * 0.53f);
        int count = Compact ? 4 : 5;
        float gap = Math.Min(Compact ? 8.5f : 17f, height / (count + 1));
        if (gap < 1)
            return;

        canvas.SaveState();
        canvas.ClipRectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        canvas.StrokeColor = LineColor;
        canvas.StrokeSize = Compact ? 1.2f : 1.6f;
        canvas.StrokeLineJoin = LineJoin.Miter;

        float right = bounds.Right;
        float bottom = bounds.Bottom;
        float bendX = right - width * 0.3f;
        float rise = height * 0.61f;
        for (int i = 0; i < count; i++)
        {
            float offset = i * gap;
            using var path = new PathF();
            path.MoveTo(bendX - rise - offset * MathF.Sqrt(2), bottom);
            path.LineTo(bendX - offset * (MathF.Sqrt(2) - 1), bottom - rise - offset);
            path.LineTo(right, bottom - rise - offset);
            canvas.DrawPath(path);
        }

        canvas.RestoreState();
    }
}

using GosTek.Services;

namespace GosTek.Views;

public partial class ScanPage
{
    private byte[]? _croppedImage;
    private readonly CropOutline _outline = new();
    private int _corners;

    private void OnCropImage(object? sender, EventArgs e)
    {
        if (_busy || _choosingDesktopImage || _desktopImage is not { } image) return;
        var size = ScanImage.Dimensions(image);
        _outline.Aspect = (double)size.Width / size.Height;
        ShowDesktopImage();
        CropCanvas.Drawable = _outline;
        CropTools.IsVisible = CropCanvas.IsVisible = true;
        SetCropMode(2);
    }

    private void OnRectangleMode(object? sender, EventArgs e) => SetCropMode(2);
    private void OnPerspectiveMode(object? sender, EventArgs e) => SetCropMode(4);

    private void SetCropMode(int count)
    {
        _corners = count;
        _outline.Rectangle = count == 2;
        _outline.Points.Clear();
        ImageHeading.Text = count == 2 ? "Обрезка снимка" : "Выравнивание перспективы";
        UpdateCrop();
    }

    private void OnUndoPoint(object? sender, EventArgs e)
    {
        if (_outline.Points.Count > 0) _outline.Points.RemoveAt(_outline.Points.Count - 1);
        UpdateCrop();
    }

    private void OnCropPoint(object? sender, TappedEventArgs e)
    {
        if (_choosingDesktopImage || e.GetPosition(CropCanvas) is not { } point) return;
        var box = _outline.Bounds(CropCanvas.Width, CropCanvas.Height);
        if (box.Width <= 0 || box.Height <= 0 || !box.Contains(point)) return;
        if (_outline.Points.Count == _corners) _outline.Points.Clear();
        _outline.Points.Add(new Point((point.X - box.X) / box.Width, (point.Y - box.Y) / box.Height));
        UpdateCrop();
    }

    private void UpdateCrop()
    {
        int n = _outline.Points.Count;
        ApplyCropButton.IsEnabled = n == _corners;
        string[] corners = ["верхний левый", "верхний правый", "нижний правый", "нижний левый"];
        CropHint.Text = n == _corners ? "Проверьте выделение. Щелчок по снимку начнёт выделение заново."
            : _corners == 4 ? $"Отметьте {corners[n]} угол листа ({n + 1} из 4)."
            : n == 0 ? "Нажмите на один угол нужной области." : "Теперь отметьте противоположный угол.";
        CropCanvas.Invalidate();
    }

    private async void OnApplyCrop(object? sender, EventArgs e)
    {
        if (_choosingDesktopImage || _busy || _outline.Points.Count != _corners ||
            (_croppedImage ?? _originalImage) is not { } source) return;
        var points = _outline.Points.ToArray();
        var turns = _turns;
        var contrast = _contrast;
        _choosingDesktopImage = true;
        CropTools.IsEnabled = false;
        try
        {
            if (!await CanReplaceScanAsync() || !_isPageVisible || !DesktopImageOverlay.IsVisible) return;
            CropHint.Text = "Обрабатываем снимок…";
            var result = await Task.Run(() =>
            {
                var crop = ScanImage.Crop(ScanImage.Render(source, turns, false), points);
                return (crop, preview: contrast ? ScanImage.Render(crop, 0, true) : crop);
            });
            if (!_isPageVisible || !DesktopImageOverlay.IsVisible || !CropTools.IsVisible) return;
            _croppedImage = result.crop;
            SetImage(result.preview, 0, contrast);
            TryCloseDesktopImage();
        }
        catch (InvalidDataException ex) { CropHint.Text = ex.Message; }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            CropHint.Text = "Не удалось обработать выделение. Попробуйте выбрать другую область.";
        }
        finally
        {
            _choosingDesktopImage = false;
            CropTools.IsEnabled = true;
        }
    }

    private sealed class CropOutline : IDrawable
    {
        public double Aspect { get; set; }
        public List<Point> Points { get; } = new();
        public bool Rectangle { get; set; }

        public Rect Bounds(double width, double height)
        {
            double w = Math.Min(width, height * Aspect);
            double h = w / Aspect;
            return new Rect((width - w) / 2, (height - h) / 2, w, h);
        }

        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            if (Points.Count == 0) return;
            var box = Bounds(dirtyRect.Width, dirtyRect.Height);
            var p = Points.Select(v => new PointF((float)(box.X + v.X * box.Width),
                (float)(box.Y + v.Y * box.Height))).ToList();
            if (Rectangle && p.Count == 2)
                p = [p[0], new(p[1].X, p[0].Y), p[1], new(p[0].X, p[1].Y)];
            canvas.StrokeColor = Colors.Black;
            var accent = Color.FromArgb("#FFBE48");
            canvas.FillColor = accent;
            foreach (var width in new[] { 4f, 2f })
            {
                canvas.StrokeSize = width;
                if (width == 2) canvas.StrokeColor = accent;
                for (int i = 1; i < p.Count; i++) canvas.DrawLine(p[i-1], p[i]);
                if (p.Count == 4) canvas.DrawLine(p[3], p[0]);
            }
            canvas.StrokeColor = Colors.Black;
            foreach (var v in p)
            {
                canvas.FillCircle(v.X, v.Y, 5);
                canvas.DrawCircle(v.X, v.Y, 5);
            }
        }
    }
}

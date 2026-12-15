using GosTek.Models;
using GosTek.Services;
using GosTek.Views.Controls;

namespace GosTek.Views;

public partial class ScanPage
{
    private static bool IsDesktop => DeviceInfo.Platform == DevicePlatform.WinUI;
    private static readonly string[] DesktopExtensions = [".jpg", ".jpeg", ".png"];
    private static readonly FilePickerFileType DesktopImageFiles = new(
        new Dictionary<DevicePlatform, IEnumerable<string>> { [DevicePlatform.WinUI] = DesktopExtensions });
    private byte[]? _desktopImage;
    private byte[]? _originalImage;
    private int _turns;
    private bool _contrast;
    private string? _lastRecognition;
    private bool _choosingDesktopImage;

    private void OnScanWorkspaceSizeChanged(object? sender, EventArgs e)
    {
        if (!IsDesktop || ScanWorkspace.Height <= 0)
            return;

        double height = Math.Clamp(ScanWorkspace.Height - 162, 140, 352);
        DesktopImageArea.HeightRequest = _desktopImage is null ? height : Math.Min(height, 300);
        DesktopTextArea.HeightRequest = height;
    }

    private async void OnChooseDesktopImageClicked(object? sender, EventArgs e) => await ChooseDesktopImageAsync();

    private async Task ChooseDesktopImageAsync()
    {
        if (!IsDesktop || _busy || _choosingDesktopImage)
            return;
        _choosingDesktopImage = true;
        try
        {
            var file = await DocumentPicker.PickFileAsync("Выберите фото или скан документа", DesktopImageFiles);
            if (file is not null && _isPageVisible)
                await LoadDesktopImageAsync(file.FullPath);
        }
        catch (Exception ex)
        {
            await Dialogs.AlertAsync("Не удалось открыть изображение", ex.Message, DialogKind.Danger);
        }
        finally
        {
            _choosingDesktopImage = false;
        }
    }

    private static async Task<byte[]> ReadImageAsync(string path)
    {
        var file = new FileInfo(path);
        if (!DesktopExtensions.Contains(file.Extension, StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Выберите изображение JPG или PNG.");
        if (file.Length > 32 * 1024 * 1024)
            throw new InvalidDataException("Размер изображения должен быть не больше 32 МБ.");

        var bytes = await File.ReadAllBytesAsync(path);
        await Task.Run(() => ScanImage.Render(bytes, 0, false));
        return bytes;
    }

    private async Task LoadDesktopImageAsync(string path)
    {
        var bytes = await ReadImageAsync(path);
        if (!_isPageVisible || !await CanReplaceScanAsync() || !_isPageVisible)
            return;

        _originalImage = bytes;
        _croppedImage = null;
        SetImage(bytes, 0, false);
        DesktopImage.IsVisible = true;
        OnScanWorkspaceSizeChanged(null, EventArgs.Empty);
        DesktopDropHint.IsVisible = false;
        DesktopChooseButton.IsVisible = false;
        DesktopFileName.Text = Path.GetFileName(path);
        DesktopFileName.IsVisible = true;
        DesktopImageActions.IsVisible = true;
        DesktopError.IsVisible = false;
    }

    private async void OnAppendScan(object? sender, EventArgs e)
    {
#if WINDOWS
        if (_busy || _choosingDesktopImage || !ResultPanel.IsVisible) return;
        _choosingDesktopImage = true;
        try
        {
            var file = await DocumentPicker.PickFileAsync("Добавить страницу в конец текста", DesktopImageFiles);
            if (file is null || !_isPageVisible) return;
            _busy = true;
            _processCts?.Dispose();
            _processCts = new CancellationTokenSource();
            var token = _processCts.Token;
            SetLoading(true, "Распознаём следующую страницу…");
            var bytes = await ReadImageAsync(file.FullPath);
            token.ThrowIfCancellationRequested();
            using var stream = new MemoryStream(bytes, writable: false);
            var page = await OcrService.RecognizeDocumentAsync(stream, token);
            token.ThrowIfCancellationRequested();
            if (!_isPageVisible) return;
            if (string.IsNullOrWhiteSpace(page))
            {
                DesktopError.Text = "Текст не найден. Предыдущие страницы сохранены в редакторе.";
                DesktopError.IsVisible = true;
                return;
            }
            RawTextEditor.Text = AppendPage(RawTextEditor.Text, page);
            _lastRecognition = null; // Ask before discarding combined pages.
            DesktopFileName.Text = $"Добавлено: {file.FileName}";
            _originalImage = bytes;
            _croppedImage = null;
            SetImage(bytes, 0, false, keepResult: true);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            DesktopError.Text = $"Не удалось добавить страницу. {ex.Message}";
            DesktopError.IsVisible = true;
        }
        finally
        {
            if (_busy) SetLoading(false);
            _busy = false;
            _choosingDesktopImage = false;
        }
#endif
    }

    internal static string AppendPage(string? text, string page) =>
        string.IsNullOrWhiteSpace(text) ? page : text.TrimEnd('\r', '\n') + "\n\n" + page.TrimStart('\r', '\n');

    private async Task<bool> CanReplaceScanAsync() =>
        !ResultPanel.IsVisible || RawTextEditor.Text == _lastRecognition ||
        await Dialogs.ConfirmAsync("Заменить результат?", "Текущий текст, включая добавленные страницы и ручные правки, будет потерян.", "Заменить");

    private void SetImage(byte[] bytes, int turns, bool contrast, bool keepResult = false)
    {
        _desktopImage = bytes;
        _turns = turns;
        _contrast = contrast;
        ContrastButton.Text = contrast ? "Убрать контраст" : "Усилить контраст";
        ResetImageButton.IsVisible = turns != 0 || contrast || _croppedImage != null;
        DesktopImage.Source = ImageSource.FromStream(() => new MemoryStream(bytes, writable: false));
        DesktopError.IsVisible = false;
        if (!keepResult) ShowResult(false);
    }

    private async void OnRotateImage(object? sender, EventArgs e) => await TransformAsync((_turns + 1) % 4, _contrast);
    private async void OnContrastImage(object? sender, EventArgs e) => await TransformAsync(_turns, !_contrast);
    private async void OnResetImage(object? sender, EventArgs e) => await TransformAsync(0, false, reset: true);

    private async Task TransformAsync(int turns, bool contrast, bool reset = false)
    {
        if (_originalImage is not { } original || _busy || _choosingDesktopImage) return;
        _choosingDesktopImage = true;
        DesktopImageActions.IsEnabled = false;
        try
        {
            if (!await CanReplaceScanAsync() || !_isPageVisible) return;
            var source = reset ? original : _croppedImage ?? original;
            var bytes = await Task.Run(() => ScanImage.Render(source, turns, contrast));
            if (!_isPageVisible) return;
            if (reset) _croppedImage = null;
            SetImage(bytes, turns, contrast);
        }
        catch (Exception ex)
        {
            if (_isPageVisible) await Dialogs.AlertAsync("Ошибка обработки снимка", ex.Message, DialogKind.Danger);
        }
        finally
        {
            _choosingDesktopImage = false;
            DesktopImageActions.IsEnabled = true;
        }
    }

    private void OnDesktopImageTapped(object? sender, TappedEventArgs e) => ShowDesktopImage();

    private void OnDesktopZoomClicked(object? sender, EventArgs e) => ShowDesktopImage();

    private void ShowDesktopImage()
    {
        if (_desktopImage is null)
            return;

        ImageHeading.Text = "Изображение";
        CropTools.IsVisible = CropCanvas.IsVisible = false;
        DesktopLargeImage.Source = DesktopImage.Source;
        DesktopImageOverlay.IsVisible = true;
        DesktopZoomCloseButton.Focus();
    }

    private void OnCloseDesktopZoomClicked(object? sender, EventArgs e) => TryCloseDesktopImage();

    internal bool TryCloseDesktopImage()
    {
        if (!DesktopImageOverlay.IsVisible)
            return false;

        DesktopImageOverlay.IsVisible = false;
        DesktopLargeImage.Source = null;
        return true;
    }

    private async void OnRecognizeDesktopClicked(object? sender, EventArgs e)
    {
        if (_desktopImage is not { } bytes || _choosingDesktopImage)
            return;
        await AcquireAndRecognizeAsync("Не удалось открыть изображение",
            _ => Task.FromResult<Stream?>(new MemoryStream(bytes, writable: false)), pausePreview: false);
    }

#if WINDOWS
    private void EnableDesktopDrop()
    {
        if (DesktopDropZone.Handler?.PlatformView is not Microsoft.UI.Xaml.UIElement target)
            return;

        target.AllowDrop = true;
        target.DragOver -= OnDesktopDragOver;
        target.DragOver += OnDesktopDragOver;
        target.Drop -= OnDesktopDrop;
        target.Drop += OnDesktopDrop;
    }

    private void OnDesktopDragOver(object sender, Microsoft.UI.Xaml.DragEventArgs e)
    {
        if (!_busy && !_choosingDesktopImage &&
            e.DataView.Contains(global::Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
            e.AcceptedOperation = global::Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy;
    }

    private async void OnDesktopDrop(object sender, Microsoft.UI.Xaml.DragEventArgs e)
    {
        if (_busy || _choosingDesktopImage)
            return;

        var deferral = e.GetDeferral();
        _choosingDesktopImage = true;
        try
        {
            if (e.DataView.Contains(global::Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
            {
                var items = await e.DataView.GetStorageItemsAsync();
                if (items.Count != 1 || items[0] is not global::Windows.Storage.StorageFile file)
                    throw new InvalidDataException("Перетащите один файл JPG или PNG.");

                await LoadDesktopImageAsync(file.Path);
            }
        }
        catch (Exception ex)
        {
            await Dialogs.AlertAsync("Не удалось открыть изображение", ex.Message, DialogKind.Danger);
        }
        finally
        {
            _choosingDesktopImage = false;
            deferral.Complete();
        }
    }
#endif

    private async void OnExportGostPdfClicked(object? sender, EventArgs e) => await ExportDesktopScanAsync(pdf: true);

    private async Task ExportDesktopScanAsync(bool pdf)
    {
        if (!IsDesktop || _busy || _choosingDesktopImage)
            return;

        var text = RawTextEditor.Text?.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            Toast.Show("Текст документа пуст", "alert");
            return;
        }

        _busy = true;
        var extension = pdf ? ".pdf" : ".docx";
        var temporaryBase = Path.Combine(FileSystem.CacheDirectory, Guid.NewGuid().ToString("N"));
        var docxPath = temporaryBase + ".docx";
        var exportPath = temporaryBase + extension;
        try
        {
            var title = ExportService.SafeFileName(ScanTemplateBuilder.DetectDocumentTitle(text), "Документ");
            var name = $"{title}_{DateTime.Now:yyyyMMdd_HHmmss}";
            var options = BuildGostFormattingOptions();
            if (pdf) options.RestoreTables = false;
            ScanLoading.Show("Подготовка документа...", canCancel: false);
            await Task.Run(() =>
            {
                GostDocxExporter.ExportToDocx(docxPath, text, options);
                if (pdf)
                {
                    var paragraphs = TemplateEngine.ReadPreview(docxPath, literalLayout: true);
                    var formatting = new DocumentFormatting(options.MarginLeftMm, options.MarginRightMm,
                        options.MarginTopMm, options.MarginBottomMm, options.FontFamily, null, null, null, null);
                    using var stream = File.Create(exportPath);
                    PdfExportService.GeneratePdf(title, paragraphs, new Dictionary<string, string>(), stream, formatting);
                }
            });
            ScanLoading.Hide();

            var result = await ExportService.SaveCopyAsync(exportPath, name, extension);
            if (result is not null)
            {
                Toast.Show(pdf ? "PDF сохранён" : "Документ Word сохранён", "file");
                await ExportService.AfterSaveAsync(result);
            }
        }
        catch (Exception ex)
        {
            ScanLoading.Hide();
            await Dialogs.AlertAsync("Ошибка экспорта", ex.Message, DialogKind.Danger);
        }
        finally
        {
            _busy = false;
            ScanLoading.Hide();
            RegisterTempFile(docxPath);
            RegisterTempFile(exportPath);
            CleanupTempFiles();
        }
    }
}

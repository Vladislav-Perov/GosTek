#if WINDOWS
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
#elif ANDROID
using Android.Graphics;
using Android.Graphics.Pdf;
using Android.OS;
#endif

namespace GosTek.Services;

internal static class PdfPagePreview
{
    private const int LongEdge = 1440;

    internal sealed record Page(byte[] Image, int Index, int Count, double Width, double Height);

    public static async Task<Page> RenderAsync(byte[] pdf, int index, CancellationToken cancellationToken)
    {
#if WINDOWS
        using var source = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(source))
        {
            writer.WriteBytes(pdf);
            await writer.StoreAsync();
            writer.DetachStream();
        }
        source.Seek(0);
        var document = await PdfDocument.LoadFromStreamAsync(source);
        int count = checked((int)document.PageCount);
        index = CheckedIndex(index, count);
        cancellationToken.ThrowIfCancellationRequested();

        using var page = document.GetPage((uint)index);
        using var output = new InMemoryRandomAccessStream();
        var size = page.Size;
        var (width, height) = RasterSize(size.Width, size.Height);
        await page.RenderToStreamAsync(output, new PdfPageRenderOptions
        {
            DestinationWidth = (uint)width,
            DestinationHeight = (uint)height,
            BitmapEncoderId = BitmapEncoder.PngEncoderId,
            BackgroundColor = Microsoft.UI.Colors.White,
            IsIgnoringHighContrast = true
        });
        cancellationToken.ThrowIfCancellationRequested();
        using var reader = new DataReader(output.GetInputStreamAt(0));
        uint length = await reader.LoadAsync(checked((uint)output.Size));
        var image = new byte[length];
        reader.ReadBytes(image);
        return new Page(image, index, count, size.Width, size.Height);
#elif ANDROID
        return await Task.Run(() => RenderAndroid(pdf, index, cancellationToken), cancellationToken);
#else
        throw new PlatformNotSupportedException();
#endif
    }

#if ANDROID
    private static Page RenderAndroid(byte[] pdf, int index, CancellationToken cancellationToken)
    {
        using var memory = SharedMemory.Create("GosTek preview", pdf.Length)
            ?? throw new IOException("Unable to allocate memory for the PDF preview.");
        using (var buffer = memory.MapReadWrite())
        {
            try { buffer.Put(pdf); }
            finally { SharedMemory.Unmap(buffer); }
        }

        // Transfer a seekable descriptor to PdfRenderer without writing a draft to storage.
        using var parcel = Parcel.Obtain();
        memory.WriteToParcel(parcel, ParcelableWriteFlags.None);
        parcel.SetDataPosition(0);
        using var descriptor = parcel.ReadFileDescriptor()
            ?? throw new IOException("Unable to open the PDF preview.");
        using var renderer = new PdfRenderer(descriptor);
        try
        {
            int count = renderer.PageCount;
            index = CheckedIndex(index, count);
            cancellationToken.ThrowIfCancellationRequested();

            using var page = renderer.OpenPage(index);
            try
            {
                var (width, height) = RasterSize(page.Width, page.Height);
                using var bitmap = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888!);
                try
                {
                    bitmap.EraseColor(global::Android.Graphics.Color.White);
                    page.Render(bitmap, null, null, PdfRenderMode.ForDisplay);
                    cancellationToken.ThrowIfCancellationRequested();
                    using var result = new MemoryStream();
                    if (!bitmap.Compress(Bitmap.CompressFormat.Png!, 100, result))
                        throw new IOException("Unable to encode the PDF preview.");
                    return new Page(result.ToArray(), index, count, page.Width, page.Height);
                }
                finally
                {
                    bitmap.Recycle();
                }
            }
            finally
            {
                page.Close();
            }
        }
        finally
        {
            renderer.Close();
            parcel.Recycle();
            memory.Close();
        }
    }
#endif

    private static int CheckedIndex(int index, int count) =>
        count > 0 ? Math.Clamp(index, 0, count - 1) : throw new InvalidDataException("PDF has no pages.");

    private static (int Width, int Height) RasterSize(double width, double height)
    {
        if (width <= 0 || height <= 0 || !double.IsFinite(width) || !double.IsFinite(height))
            throw new InvalidDataException("Invalid PDF page size.");
        double scale = LongEdge / Math.Max(width, height);
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }
}

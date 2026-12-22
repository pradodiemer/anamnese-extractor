using PDFtoImage;
using SkiaSharp;

namespace AnamneseExtractor.Core;

/// <summary>Renders the area around a form's drawings, including markings, to one PNG.</summary>
public static class ImageSnapshot
{
    public const int Dpi = 200;
    private const int PageGapPx = 20;

    public static void Save(string pdfPath, IReadOnlyList<PageImageRegion> regions, string pngPath)
    {
        if (regions.Count == 0)
        {
            throw new ArgumentException("Keine Bildbereiche vorhanden.", nameof(regions));
        }

        byte[] pdf = File.ReadAllBytes(pdfPath);
        var options = new RenderOptions(Dpi: Dpi, WithAnnotations: true, WithFormFill: true, BackgroundColor: SKColors.White);

        var crops = new List<SKBitmap>();
        try
        {
            foreach (var region in regions)
            {
                using var page = Conversion.ToImage(pdf, page: region.Page - 1, options: options);
                crops.Add(Crop(page, region));
            }

            using var combined = Stack(crops);
            using var image = SKImage.FromBitmap(combined);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var file = File.Create(pngPath);
            data.SaveTo(file);
        }
        finally
        {
            foreach (var c in crops)
            {
                c.Dispose();
            }
        }
    }

    private static SKBitmap Crop(SKBitmap page, PageImageRegion region)
    {
        // Scale from points to pixels, measured on the actual bitmap so rounding in the renderer doesn't matter.
        double sx = page.Width / region.CropBox.Width;
        double sy = page.Height / region.CropBox.Height;

        int left = Clamp((region.Region.Left - region.CropBox.Left) * sx, page.Width);
        int right = Clamp((region.Region.Right - region.CropBox.Left) * sx, page.Width);
        int top = Clamp((region.CropBox.Top - region.Region.Top) * sy, page.Height);
        int bottom = Clamp((region.CropBox.Top - region.Region.Bottom) * sy, page.Height);

        var rect = new SKRectI(left, top, Math.Max(right, left + 1), Math.Max(bottom, top + 1));
        using var subset = new SKBitmap();
        if (!page.ExtractSubset(subset, rect))
        {
            throw new InvalidOperationException("Bildbereich liegt außerhalb der Seite.");
        }

        // ExtractSubset shares pixels with the page bitmap, which is disposed after this call: copy them.
        return subset.Copy();
    }

    private static SKBitmap Stack(List<SKBitmap> parts)
    {
        int width = parts.Max(p => p.Width);
        int height = parts.Sum(p => p.Height) + PageGapPx * (parts.Count - 1);
        var result = new SKBitmap(width, height);
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.White);
        int y = 0;
        foreach (var p in parts)
        {
            using var image = SKImage.FromBitmap(p);
            canvas.DrawImage(image, 0, y, new SKSamplingOptions(SKFilterMode.Nearest));
            y += p.Height + PageGapPx;
        }

        return result;
    }

    private static int Clamp(double v, int max) => (int)Math.Clamp(Math.Round(v), 0, max);
}

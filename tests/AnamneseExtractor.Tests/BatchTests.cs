using AnamneseExtractor.Core;
using PdfSharp.Pdf;
using SkiaSharp;

namespace AnamneseExtractor.Tests;

public class BatchTests
{
    private readonly BatchProcessor processor = new(FormRegistry.LoadEmbedded());

    /// <summary>
    /// Version 2 does not save the PNG of the drawings (not decided yet). The code stays in Core; this keeps it working
    /// so it can be switched back on.
    /// </summary>
    [Fact]
    public void Snapshot_of_the_drawings_contains_the_marking()
    {
        string input = TestFiles.NewTempFolder();
        string pdf = TestFiles.Fill(TestFiles.G24, Path.Combine(input, "Anamnesebogen G 24.pdf"), f => f
            .Text("Name", "Test").Text("Vorname", "Anna").Text("Datum der Untersuchung", "05.11.2026")
            .Check("Neurodermitis")
            // Starts on the diagrams (top edge ≈ 546 pt) and sticks out above them.
            .Square(2, 300, 530, 340, 600));

        var item = processor.Analyze(pdf);
        Assert.Equal("G 24", item.Identification!.FormId);
        Assert.True(item.Form.HasImages);
        Assert.True(item.Form.ImageRegions[0].Region.Top >= 600, "Bildbereich wurde nicht um die Markierung erweitert.");

        string png = Path.Combine(input, "Zeichnungen.png");
        ImageSnapshot.Save(pdf, item.Form.ImageRegions, png);

        // The red square drawn over the diagrams' edge must be in the picture, not cut off.
        using var bmp = SKBitmap.Decode(png);
        int red = 0;
        for (int y = 0; y < bmp.Height; y += 2)
        {
            for (int x = 0; x < bmp.Width; x += 2)
            {
                var c = bmp.GetPixel(x, y);
                if (c.Red > 200 && c.Green < 80 && c.Blue < 80)
                {
                    red++;
                }
            }
        }

        // 40 × 70 pt at 200 DPI ≈ 21,000 px; every 2nd pixel in both directions sampled ≈ 5,400.
        Assert.True(red > 4000, $"Markierung nicht (vollständig) im Bild gefunden ({red} rote Pixel).");
    }

    [Fact]
    public void Unreadable_files_are_recognised_with_a_reason()
    {
        string input = TestFiles.NewTempFolder();

        string notPdf = Path.Combine(input, "foto.pdf");
        File.WriteAllBytes(notPdf, [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4, 5, 6, 7, 8]);

        string flat = Path.Combine(input, "flach.pdf");
        using (var doc = new PdfDocument())
        {
            doc.AddPage();
            doc.Save(flat);
        }

        string encrypted = Path.Combine(input, "geschuetzt.pdf");
        using (var doc = new PdfDocument())
        {
            doc.AddPage();
            doc.SecuritySettings.UserPassword = "geheim";
            doc.Save(encrypted);
        }

        string damaged = Path.Combine(input, "kaputt.pdf");
        File.WriteAllText(damaged, "%PDF-1.7\n this is not really a pdf");

        Assert.Equal(ExtractionErrorKind.NotPdf, processor.Analyze(notPdf).Form.Error);
        Assert.Equal(ExtractionErrorKind.NoFormFields, processor.Analyze(flat).Form.Error);
        Assert.Equal(ExtractionErrorKind.Encrypted, processor.Analyze(encrypted).Form.Error);
        Assert.NotNull(processor.Analyze(damaged).Form.Error);
        Assert.Contains("manuell", ErrorMessages.For(ExtractionErrorKind.NoFormFields));
    }
}

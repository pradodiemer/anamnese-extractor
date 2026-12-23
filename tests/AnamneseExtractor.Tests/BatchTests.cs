using AnamneseExtractor.Core;
using ClosedXML.Excel;
using PdfSharp.Pdf;
using SkiaSharp;

namespace AnamneseExtractor.Tests;

public class BatchTests
{
    private static readonly DateOnly Today = new(2026, 12, 22);
    private readonly BatchProcessor processor = new(FormRegistry.LoadEmbedded(), () => Today);

    [Fact]
    public void Mixed_batch_writes_one_workbook_per_form_and_a_png_for_drawings()
    {
        string input = TestFiles.NewTempFolder();
        string output = TestFiles.NewTempFolder();

        var files = new[]
        {
            TestFiles.Fill(TestFiles.G20, Path.Combine(input, "Anamnesebogen G 20 Muster.pdf"), f => f
                .Text("Name", "Muster").Text("Vorname", "Erika").Text("Untersuchungsdatum", "10.12.2026").Radio("Hörsturz", 0)),
            // Renamed file: must be recognised by its fields.
            TestFiles.Fill(TestFiles.G20, Path.Combine(input, "Beispiel_Max.pdf"), f => f
                .Text("Name", "Beispiel").Text("Vorname", "Max").Text("Untersuchungsdatum", "18.12.2026").Radio("Hörsturz", 1)),
            TestFiles.Fill(TestFiles.G24, Path.Combine(input, "Anamnesebogen G 24.pdf"), f => f
                .Text("Name", "Test").Text("Vorname", "Anna").Text("Datum der Untersuchung", "05.11.2026")
                .Check("Neurodermitis")
                // Starts on the diagrams (top edge ≈ 546 pt) and sticks out above them.
                .Square(2, 300, 530, 340, 600)),
        };

        var items = files.Select(processor.Analyze).ToList();
        var groups = processor.Group(items);

#pragma warning disable CS8631 // xUnit's span overload wants IEquatable<string?>; the comparison itself is unaffected.
        Assert.Equal(["G 20", "G 24"], groups.Select(g => g.FormId).ToArray());
#pragma warning restore CS8631
        Assert.Equal("20261218 - Ergebnisse Anamnesebogen G 20", groups[0].DefaultName);

        var result = processor.Run(groups, new Dictionary<string, string>(), output, []);

        Assert.Empty(result.Problems);
        Assert.Equal(3, result.ProcessedCount);
        Assert.True(File.Exists(Path.Combine(output, "20261218 - Ergebnisse Anamnesebogen G 20.xlsx")));
        Assert.True(File.Exists(Path.Combine(output, "20261105 - Ergebnisse Anamnesebogen G 24.xlsx")));
        string png = Path.Combine(output, "20261105 - Ergebnisse Anamnesebogen G 24 - Test, Anna.png");
        Assert.True(File.Exists(png));
        Assert.Equal(3, Directory.GetFiles(output).Length);

        using (var wb = new XLWorkbook(Path.Combine(output, "20261218 - Ergebnisse Anamnesebogen G 20.xlsx")))
        {
            var ws = wb.Worksheet(1);
            Assert.Equal("Datei", ws.Cell(1, 1).GetString());
            Assert.Equal("Anamnesebogen G 20 Muster.pdf", ws.Cell(1, 2).GetString());
            Assert.Equal("Beispiel_Max.pdf", ws.Cell(1, 3).GetString());

            var hoersturz = ws.Column(1).CellsUsed().Single(c => c.GetString() == "Hörsturz").Address.RowNumber;
            Assert.Equal("Ja", ws.Cell(hoersturz, 2).GetString());
            Assert.Equal("Nein", ws.Cell(hoersturz, 3).GetString());

            Assert.True(ws.Column(1).Width <= ExcelWriter.MaxLabelColumnWidth);
            Assert.True(ws.Column(2).Width <= ExcelWriter.MaxDataColumnWidth);
        }

        using (var wb = new XLWorkbook(Path.Combine(output, "20261105 - Ergebnisse Anamnesebogen G 24.xlsx")))
        {
            var ws = wb.Worksheet(1);
            Assert.Equal(ExcelWriter.ImageRowLabel, ws.Cell(2, 1).GetString());
            Assert.Equal(Path.GetFileName(png), ws.Cell(2, 2).GetString());
        }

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
        var form = items[2].Form;
        Assert.True(form.ImageRegions[0].Region.Top >= 600, "Bildbereich wurde nicht um die Markierung erweitert.");
    }

    [Fact]
    public void Existing_files_are_not_overwritten()
    {
        string input = TestFiles.NewTempFolder();
        string output = TestFiles.NewTempFolder();
        string pdf = TestFiles.Fill(TestFiles.G25, Path.Combine(input, "G25.pdf"), f => f.Text("Name", "A"));
        var groups = processor.Group([processor.Analyze(pdf)]);

        processor.Run(groups, new Dictionary<string, string>(), output, []);
        processor.Run(groups, new Dictionary<string, string>(), output, []);

        Assert.True(File.Exists(Path.Combine(output, "20261222 - Ergebnisse Anamnesebogen G 25.xlsx")));
        Assert.True(File.Exists(Path.Combine(output, "20261222 - Ergebnisse Anamnesebogen G 25 (01).xlsx")));
    }

    [Fact]
    public void Unknown_form_needs_a_name_from_the_user()
    {
        string input = TestFiles.NewTempFolder();
        string output = TestFiles.NewTempFolder();
        string unknown = MakeUnknownForm(input);
        var groups = processor.Group([processor.Analyze(unknown)]);
        Assert.Single(groups);
        Assert.False(groups[0].IsKnown);
        Assert.Equal(string.Empty, groups[0].DefaultName);

        Assert.Throws<InvalidOperationException>(() => processor.Run(groups, new Dictionary<string, string>(), output, []));

        var result = processor.Run(groups, new Dictionary<string, string> { [groups[0].Key] = "Meine Auswertung" }, output, []);
        Assert.Empty(result.Problems);
        Assert.True(File.Exists(Path.Combine(output, "Meine Auswertung.xlsx")));
    }

    [Fact]
    public void Missing_target_folder_is_an_error()
    {
        var groups = processor.Group([processor.Analyze(TestFiles.Blank(TestFiles.G25))]);
        var ex = Assert.Throws<InvalidOperationException>(() => processor.Run(groups, new Dictionary<string, string>(), "", []));
        Assert.Equal(ErrorMessages.NoTargetFolder, ex.Message);
    }

    [Fact]
    public void Unreadable_files_are_reported_with_a_reason()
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

        var failed = new[] { notPdf, flat }.Select(processor.Analyze).ToList();
        var result = processor.Run([], new Dictionary<string, string>(), TestFiles.NewTempFolder(), failed);
        Assert.Equal(2, result.Problems.Count);
        Assert.Contains("manuell", result.Problems[1].Message);
    }

    /// <summary>A G 20 form renamed and stripped of the fields that identify it, so nothing can recognise it.</summary>
    private static string MakeUnknownForm(string dir) =>
        TestFiles.Fill(TestFiles.G20, Path.Combine(dir, "scan_0002.pdf"), f =>
        {
            f.Text("Name", "Unbekannt");
            f.Rename("Spitzenschalldruckpegel", "Feld A");
            f.Rename("Ohroperationen_ja", "Feld B");
            f.Rename("Tonaudiometrie in Luftleitung", "Feld C");
        });
}

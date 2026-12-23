using AnamneseExtractor.Core;
using ClosedXML.Excel;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using static AnamneseExtractor.Tests.FailureModeHelpers;

namespace AnamneseExtractor.Tests;

/// <summary>
/// Failure paths: bad inputs must never crash a run, must be reported with the right German reason and the file name,
/// must never overwrite anything, and no message may contain what was written in a form.
/// </summary>
public sealed class FailureModeTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 22);
    private const string SecretName = "Geheimname-Zyx";
    private const string SecretValue = "Befund-4711-vertraulich";

    private readonly BatchProcessor processor = new(FormRegistry.LoadEmbedded(), () => Today);
    private readonly string input = TestFiles.NewTempFolder();
    private readonly string output = TestFiles.NewTempFolder();

    public void Dispose()
    {
        foreach (var dir in new[] { input, output })
        {
            try
            {
                if (Directory.Exists(dir))
                {
                    Directory.Delete(dir, recursive: true);
                }
                else if (File.Exists(dir))
                {
                    File.Delete(dir);
                }
            }
            catch (IOException)
            {
                // A file still held by a failing test; the temp folder gets cleaned up eventually.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private string FilledG25(string fileName) =>
        TestFiles.Fill(TestFiles.G25, Path.Combine(input, fileName), f => f
            .Text("Name", SecretName).Text("Vorname", "Erika").Text("Datum der Untersuchung", "10.12.2026"));

    private string FilledG24WithDrawing(string fileName) =>
        TestFiles.Fill(TestFiles.G24, Path.Combine(input, fileName), f => f
            .Text("Name", SecretName).Text("Vorname", "Anna").Text("Datum der Untersuchung", "05.11.2026")
            .Square(2, 300, 530, 340, 600));

    // ================================================================= FieldExtractor.Extract: never throws

    public static TheoryData<string> UnusablePaths => ["", "   ", "a\0b.pdf", "<missing>", "<directory>"];

    [Theory]
    [MemberData(nameof(UnusablePaths))]
    public void Extract_never_throws_for_unusable_paths(string path)
    {
        path = path switch
        {
            "<missing>" => Path.Combine(input, "gelöscht.pdf"),
            "<directory>" => Directory.CreateDirectory(Path.Combine(input, "Ordner.pdf")).FullName,
            _ => path,
        };

        var form = FieldExtractor.Extract(path);

        Assert.False(form.Succeeded);
        Assert.Equal(path, form.FilePath);
    }

    [Theory]
    [MemberData(nameof(UnusablePaths))]
    public void Analyze_never_throws_for_unusable_paths(string path)
    {
        path = path switch
        {
            "<missing>" => Path.Combine(input, "gelöscht.pdf"),
            "<directory>" => Directory.CreateDirectory(Path.Combine(input, "Ordner.pdf")).FullName,
            _ => path,
        };

        var item = processor.Analyze(path);

        Assert.False(item.Form.Succeeded);
        Assert.Null(item.Identification);
    }

    [Fact]
    public void File_opened_exclusively_by_another_program_is_reported_as_locked()
    {
        string pdf = FilledG25("G25 offen.pdf");
        using (new FileStream(pdf, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Equal(ExtractionErrorKind.Locked, FieldExtractor.Extract(pdf).Error);
        }

        // Once closed, the same file reads fine.
        Assert.True(FieldExtractor.Extract(pdf).Succeeded);
    }

    // ================================================================= FieldExtractor.Extract: error kinds

    [Theory]
    [InlineData("%PDF")]
    [InlineData("%PDF-")]
    [InlineData("%PDF-1.7\n")]
    public void File_cut_off_right_after_the_pdf_header_is_damaged_not_a_non_pdf(string content)
    {
        string path = Path.Combine(input, "abgebrochener Download.pdf");
        File.WriteAllText(path, content);

        Assert.Equal(ExtractionErrorKind.Damaged, FieldExtractor.Extract(path).Error);
    }

    [Theory]
    [InlineData(0.10)]
    [InlineData(0.40)]
    [InlineData(0.70)]
    [InlineData(0.90)]
    [InlineData(0.99)]
    public void Truncated_form_is_damaged_or_read_completely_never_partially(double keep)
    {
        string full = FilledG25("vollständig.pdf");
        var intact = FieldExtractor.Extract(full);
        Assert.True(intact.Succeeded);

        byte[] bytes = File.ReadAllBytes(full);
        string cut = Path.Combine(input, "abgeschnitten.pdf");
        File.WriteAllBytes(cut, bytes[..(int)(bytes.Length * keep)]);

        var form = FieldExtractor.Extract(cut);

        if (form.Succeeded)
        {
            // Recovering is fine only if nothing was lost silently.
            Assert.Equal(
                intact.Fields.Select(f => (f.Label, f.Value)).ToArray(),
                form.Fields.Select(f => (f.Label, f.Value)).ToArray());
        }
        else
        {
            Assert.Equal(ExtractionErrorKind.Damaged, form.Error);
        }
    }

    [Fact]
    public void Pdf_with_only_an_owner_password_opens_like_any_reader_would()
    {
        // Empty user password: every reader opens it without asking; only editing/printing is restricted.
        string filled = FilledG25("tmp.pdf");
        string restricted = Path.Combine(input, "G25 eingeschränkt.pdf");
        using (var doc = PdfReader.Open(filled, PdfDocumentOpenMode.Modify))
        {
            doc.SecuritySettings.OwnerPassword = "nur-der-besitzer";
            doc.SecuritySettings.PermitModifyDocument = false;
            doc.SecuritySettings.PermitPrint = false;
            doc.Save(restricted);
        }

        var form = FieldExtractor.Extract(restricted);

        Assert.Null(form.Error);
        Assert.Equal(SecretName, form.GetValue("Name"));
    }

    [Fact]
    public void Xfa_only_form_is_reported_as_having_no_form_fields()
    {
        string xfa = "<xdp:xdp xmlns:xdp=\"http://ns.adobe.com/xdp/\"><template/></xdp:xdp>";
        string path = RawPdf(
            Path.Combine(input, "LiveCycle-Formular.pdf"),
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [] /XFA 4 0 R >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] >>",
            $"<< /Length {xfa.Length} >>\nstream\n{xfa}\nendstream");

        Assert.Equal(ExtractionErrorKind.NoFormFields, FieldExtractor.Extract(path).Error);
    }

    [Fact]
    public void Form_fields_in_a_pdf_without_pages_are_read_or_reported_never_thrown()
    {
        string path = RawPdf(
            Path.Combine(input, "ohne Seiten.pdf"),
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [3 0 R] >> >>",
            "<< /Type /Pages /Kids [] /Count 0 >>",
            $"<< /FT /Tx /T (Name) /V ({SecretName}) >>");

        var form = FieldExtractor.Extract(path);

        if (form.Succeeded)
        {
            Assert.Equal(SecretName, form.GetValue("Name"));
            Assert.Empty(form.ImageRegions);
        }
        else
        {
            Assert.Contains(form.Error, new ExtractionErrorKind?[] { ExtractionErrorKind.Damaged, ExtractionErrorKind.NoFormFields });
        }
    }

    // ================================================================= silent data loss

    [Fact]
    public void Duplicate_field_names_never_collide_with_a_real_field_of_the_suffixed_name()
    {
        // Two fields "Name" plus a field really called "Name (2)": the second "Name" must not become a second "Name (2)",
        // otherwise Excel (which looks values up by label) shows one value twice and drops the other.
        string path = PdfWithTextFields(
            Path.Combine(input, "doppelte Namen.pdf"),
            ("Name", "Wert-A"),
            ("Name", "Wert-B"),
            ("Name (2)", "Wert-C"));

        var form = FieldExtractor.Extract(path);

        Assert.True(form.Succeeded);
        var labels = form.Fields.Select(f => f.Label).ToList();
        Assert.Equal(labels.Count, labels.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(["Wert-A", "Wert-B", "Wert-C"], labels.Select(l => form.GetValue(l)!).Order().ToArray());
    }

    [Fact]
    public void Value_longer_than_an_excel_cell_does_not_lose_the_whole_workbook()
    {
        // Excel cells hold at most 32,767 characters; a pasted report in a free-text field can be longer.
        var good = Item("gut.pdf", "G 20", ("Name", "Muster"), ("Bemerkungen", "kurz"));
        var huge = Item("riesig.pdf", "G 20", ("Name", "Beispiel"), ("Bemerkungen", SecretValue + new string('x', 40_000)));
        var groups = processor.Group([good, huge]);

        var result = processor.Run(groups, new Dictionary<string, string>(), output, []);

        string xlsx = Path.Combine(output, "20261222 - Ergebnisse Anamnesebogen G 20.xlsx");
        Assert.True(File.Exists(xlsx), "Die Excel-Datei wurde wegen eines einzelnen langen Werts gar nicht geschrieben.");
        using (var wb = new XLWorkbook(xlsx))
        {
            Assert.Contains("gut.pdf", wb.Worksheet(1).Row(1).CellsUsed().Select(c => c.GetString()));
        }

        // The cut or skipped value must be pointed out, naming the file, without quoting the value.
        Assert.Contains(Messages(result), m => m.Contains("riesig.pdf"));
        AssertNoneContain(Messages(result), SecretValue, "Muster", "Beispiel");
    }

    // ================================================================= FileNaming

    public static TheoryData<string> ReservedNames => ["CON", "nul", "COM1", "AUX ", "Con.txt"];

    [Theory]
    [MemberData(nameof(ReservedNames))]
    public void Sanitize_never_returns_a_reserved_windows_device_name(string typed)
    {
        // On Windows 10 "NUL.xlsx" is the null device: the save "succeeds" and the data is gone.
        string[] reserved = ["CON", "PRN", "AUX", "NUL", .. Enumerable.Range(1, 9).SelectMany(i => new[] { $"COM{i}", $"LPT{i}" })];

        string s = FileNaming.Sanitize(typed);

        string stem = s.Split('.')[0].TrimEnd(' ');
        Assert.DoesNotContain(stem, reserved, StringComparer.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("...")]
    [InlineData(". . .")]
    [InlineData("///")]
    [InlineData("<>:\"|?*")]
    [InlineData("\t\r\n")]
    [InlineData("Name mit Punkt am Ende.")]
    [InlineData("  Leerzeichen  ")]
    public void Sanitize_always_returns_a_usable_file_name(string typed)
    {
        string s = FileNaming.Sanitize(typed);

        Assert.NotEqual(string.Empty, s);
        Assert.Equal(-1, s.IndexOfAny(Path.GetInvalidFileNameChars()));
        Assert.False(s.EndsWith('.') || s.EndsWith(' ') || s.StartsWith(' '), $"„{s}“");

        // And the name really works as a file.
        string path = Path.Combine(output, s + ".xlsx");
        File.WriteAllText(path, "x");
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void Sanitize_cuts_very_long_names_without_splitting_a_character()
    {
        string typed = new string('a', 149) + "😀 und noch mehr Text";

        string s = FileNaming.Sanitize(typed);

        Assert.True(s.Length <= 150);
        Assert.False(char.IsHighSurrogate(s[^1]), "Der Name endet mit einem halben Zeichen (UTF-16-Surrogat).");
    }

    [Fact]
    public void UniquePath_does_not_hand_out_a_name_taken_by_a_folder()
    {
        Directory.CreateDirectory(Path.Combine(output, "Ergebnis.xlsx"));

        string path = FileNaming.UniquePath(output, "Ergebnis", ".xlsx");

        Assert.Equal(Path.Combine(output, "Ergebnis (01).xlsx"), path);
    }

    [Fact]
    public void UniquePath_keeps_counting_past_99()
    {
        File.WriteAllText(Path.Combine(output, "E.xlsx"), "x");
        for (int i = 1; i <= 99; i++)
        {
            File.WriteAllText(Path.Combine(output, $"E ({i:00}).xlsx"), "x");
        }

        string path = FileNaming.UniquePath(output, "E", ".xlsx");

        Assert.Equal(Path.Combine(output, "E (100).xlsx"), path);
        Assert.False(File.Exists(path));
    }

    // ================================================================= ExcelWriter

    [Theory]
    [InlineData("abcdefghijklmnopqrstuvwxyz0123'xyz")] // cut at 31 characters ends with an apostrophe
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaa😀")]   // cut at 31 characters splits the emoji
    [InlineData("History")]                             // reserved by Excel
    [InlineData("'")]
    [InlineData("[]:*?/\\")]
    public void Any_typed_name_gives_a_valid_sheet(string name)
    {
        string path = Path.Combine(output, "Blatt.xlsx");
        var form = new ExtractedForm { FilePath = "a.pdf", Fields = [new FieldValue("Feld", "Wert", 1, 0, 0)] };

        ExcelWriter.Write(path, name, [form]);

        using var wb = new XLWorkbook(path);
        string sheet = wb.Worksheet(1).Name;
        Assert.InRange(sheet.Length, 1, 31);
        Assert.False(sheet.StartsWith('\'') || sheet.EndsWith('\''));
        Assert.False(char.IsHighSurrogate(sheet[^1]));
        Assert.NotEqual("history", sheet.ToLowerInvariant());
        Assert.Equal("Wert", wb.Worksheet(1).Cell(2, 2).GetString());
    }

    // ================================================================= BatchProcessor.Run

    [Fact]
    public void Bad_files_are_reported_by_name_and_the_good_ones_are_still_written()
    {
        string good = FilledG25("Anamnesebogen G 25 Muster.pdf");

        string notPdf = Path.Combine(input, "Foto.pdf");
        File.WriteAllBytes(notPdf, [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4, 5, 6, 7, 8]);
        string damaged = Path.Combine(input, "kaputt.pdf");
        File.WriteAllText(damaged, "%PDF-1.7\n kein echtes PDF");
        string empty = Path.Combine(input, "leer.pdf");
        File.WriteAllBytes(empty, []);
        string gone = Path.Combine(input, "weg.pdf");
        string encrypted = Path.Combine(input, "geschützt.pdf");
        using (var doc = new PdfDocument())
        {
            doc.AddPage();
            doc.SecuritySettings.UserPassword = "geheim";
            doc.Save(encrypted);
        }

        string[] bad = [notPdf, damaged, empty, gone, encrypted];
        var items = new[] { good }.Concat(bad).Select(processor.Analyze).ToList();
        var failed = items.Where(i => !i.Form.Succeeded).ToList();
        Assert.Equal(bad.Length, failed.Count);

        var result = processor.Run(processor.Group(items), new Dictionary<string, string>(), output, failed);

        Assert.Equal(1, result.ProcessedCount);
        Assert.True(File.Exists(Path.Combine(output, "20261210 - Ergebnisse Anamnesebogen G 25.xlsx")));
        Assert.All(result.WrittenFiles, f => Assert.True(File.Exists(f)));
        foreach (var path in bad)
        {
            var problem = Assert.Single(result.Problems, p => p.File == Path.GetFileName(path));
            Assert.Equal(ErrorMessages.For(processor.Analyze(path).Form.Error!.Value), problem.Message);
        }

        AssertNoneContain(Messages(result), SecretName, "Erika");
    }

    [Fact]
    public void Source_deleted_after_reading_still_writes_the_data_and_reports_the_missing_picture()
    {
        string pdf = FilledG24WithDrawing("Anamnesebogen G 24.pdf");
        var item = processor.Analyze(pdf);
        Assert.True(item.Form.HasImages);
        File.Delete(pdf);

        var result = processor.Run(processor.Group([item]), new Dictionary<string, string>(), output, []);

        Assert.Equal(1, result.ProcessedCount);
        Assert.True(File.Exists(Path.Combine(output, "20261105 - Ergebnisse Anamnesebogen G 24.xlsx")));
        Assert.Empty(Directory.GetFiles(output, "*.png"));
        var problem = Assert.Single(result.Problems);
        Assert.Equal("Anamnesebogen G 24.pdf", problem.File);
        Assert.Equal(ErrorMessages.ImageFailed("Anamnesebogen G 24.pdf"), problem.Message);
        AssertNoneContain(Messages(result), SecretName, "Anna");
    }

    [Fact]
    public void Target_folder_disappearing_during_the_run_is_reported_not_thrown()
    {
        var a = Item("a.pdf", "G 20", ("Name", SecretName));
        var b = Item("b.pdf", "G 37", ("Name", "Zweiter"));
        var groups = processor.Group([a, b]);
        var progress = new SyncProgress(p =>
        {
            // The folder stops being usable (USB stick pulled, network drive gone). A file in its place
            // also stops ClosedXML from silently re-creating the folder.
            if (p.Done == 0 && Directory.Exists(output))
            {
                Directory.Delete(output, recursive: true);
                File.WriteAllText(output, string.Empty);
            }
        });

        var result = processor.Run(groups, new Dictionary<string, string>(), output, [], progress);

        Assert.Equal(0, result.ProcessedCount);
        Assert.Empty(result.WrittenFiles);
        Assert.Contains(result.Problems, p => p.File == "a.pdf");
        Assert.Contains(result.Problems, p => p.File == "b.pdf");
        AssertNoneContain(Messages(result), SecretName, "Zweiter");
    }

    [Fact]
    public void A_folder_named_like_the_workbook_does_not_stop_the_workbook()
    {
        Directory.CreateDirectory(Path.Combine(output, "20261222 - Ergebnisse Anamnesebogen G 20.xlsx"));
        var groups = processor.Group([Item("a.pdf", "G 20", ("Name", "Muster"))]);

        var result = processor.Run(groups, new Dictionary<string, string>(), output, []);

        Assert.Empty(result.Problems);
        Assert.True(File.Exists(Path.Combine(output, "20261222 - Ergebnisse Anamnesebogen G 20 (01).xlsx")));
    }

    [Fact]
    public void Existing_workbook_that_is_open_in_excel_is_left_untouched()
    {
        string existing = Path.Combine(output, "20261222 - Ergebnisse Anamnesebogen G 20.xlsx");
        File.WriteAllText(existing, "alte Auswertung");
        var groups = processor.Group([Item("a.pdf", "G 20", ("Name", "Muster"))]);

        RunResult result;
        using (new FileStream(existing, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            result = processor.Run(groups, new Dictionary<string, string>(), output, []);
        }

        Assert.Empty(result.Problems);
        Assert.Equal("alte Auswertung", File.ReadAllText(existing));
        Assert.True(File.Exists(Path.Combine(output, "20261222 - Ergebnisse Anamnesebogen G 20 (01).xlsx")));
    }

    [Fact]
    public void Missing_name_is_rejected_before_anything_is_written()
    {
        // Otherwise the known groups are written, the run aborts, and the retry writes them again as " (01)".
        var known = Item("bekannt.pdf", "G 20", ("Name", "Muster"));
        var unknown = Item("unbekannt.pdf", null, ("Feld A", "x"));
        var groups = processor.Group([known, unknown]);
        Assert.Equal(2, groups.Count);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            processor.Run(groups, new Dictionary<string, string> { [groups[1].Key] = "   " }, output, []));

        Assert.Equal(ErrorMessages.NameMissing, ex.Message);
        Assert.Empty(Directory.GetFileSystemEntries(output));
    }

    [Fact]
    public void Target_folder_errors_are_the_documented_german_messages()
    {
        var groups = processor.Group([Item("a.pdf", "G 20", ("Name", "Muster"))]);

        var none = Assert.Throws<InvalidOperationException>(() => processor.Run(groups, new Dictionary<string, string>(), "  ", []));
        var missing = Assert.Throws<InvalidOperationException>(() =>
            processor.Run(groups, new Dictionary<string, string>(), Path.Combine(output, "gibt es nicht"), []));

        Assert.Equal(ErrorMessages.NoTargetFolder, none.Message);
        Assert.Equal(ErrorMessages.TargetFolderMissing, missing.Message);
    }

    [Fact]
    public void Same_file_added_twice_overwrites_nothing()
    {
        string pdf = FilledG24WithDrawing("Anamnesebogen G 24.pdf");
        var items = new[] { processor.Analyze(pdf), processor.Analyze(pdf) };

        var result = processor.Run(processor.Group(items), new Dictionary<string, string>(), output, []);

        Assert.Empty(result.Problems);
        Assert.Equal(2, result.ProcessedCount);
        Assert.Equal(result.WrittenFiles.Count, result.WrittenFiles.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(result.WrittenFiles.Count, Directory.GetFiles(output).Length);
        Assert.Equal(2, Directory.GetFiles(output, "*.png").Length);
    }

    [Fact]
    public void Two_unknown_forms_given_the_same_name_get_separate_workbooks()
    {
        var x = new BatchItem(Item("x.pdf", null, ("Feld A", "1")).Form, new FormIdentification(null, IdentificationMethod.Unknown, "?A"));
        var y = new BatchItem(Item("y.pdf", null, ("Feld B", "2")).Form, new FormIdentification(null, IdentificationMethod.Unknown, "?B"));
        var groups = processor.Group([x, y]);
        var names = groups.ToDictionary(g => g.Key, _ => "Auswertung");

        var result = processor.Run(groups, names, output, []);

        Assert.Empty(result.Problems);
        Assert.True(File.Exists(Path.Combine(output, "Auswertung.xlsx")));
        Assert.True(File.Exists(Path.Combine(output, "Auswertung (01).xlsx")));
    }

    [Theory]
    [InlineData("NUL")]
    [InlineData("con")]
    [InlineData("Ergebnis. . .")]
    [InlineData("a/b\\c:d")]
    public void Odd_typed_names_still_produce_a_real_workbook(string typed)
    {
        var groups = processor.Group([Item("x.pdf", null, ("Feld A", "1"))]);

        var result = processor.Run(groups, new Dictionary<string, string> { [groups[0].Key] = typed }, output, []);

        Assert.Empty(result.Problems);
        string written = Assert.Single(result.WrittenFiles);
        Assert.Equal(output, Path.GetDirectoryName(written));
        Assert.Contains(written, Directory.GetFiles(output));
        using var wb = new XLWorkbook(written);
        Assert.Equal("1", wb.Worksheet(1).Cell(2, 2).GetString());
    }

    // ================================================================= messages

    [Fact]
    public void Every_error_kind_has_its_own_german_explanation()
    {
        var texts = Enum.GetValues<ExtractionErrorKind>().Select(ErrorMessages.For).ToList();

        Assert.All(texts, t => Assert.False(string.IsNullOrWhiteSpace(t)));
        Assert.Equal(texts.Count, texts.Distinct().Count());
        Assert.Contains("ImageX.pdf", ErrorMessages.ImageFailed("ImageX.pdf"));
        Assert.Contains("Mappe.xlsx", ErrorMessages.ExcelFailed("Mappe.xlsx"));
    }
}

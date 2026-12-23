using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using AnamneseExtractor.Core;
using ClosedXML.Excel;

namespace AnamneseExtractor.Tests;

/// <summary>
/// Data-driven tests over the synthetic cases in Fixtures/fixtures.json (all people invented).
/// Each case fills a blank form, then checks extraction, identification, naming and the Excel output.
/// </summary>
public class FixtureTests
{
    /// <summary>"Today" for every BatchProcessor here, so fallback dates are predictable.</summary>
    public static readonly DateOnly Today = new(2026, 12, 22);

    private readonly FormRegistry registry = FormRegistry.LoadEmbedded();
    private readonly BatchProcessor processor;

    public FixtureTests()
    {
        processor = new BatchProcessor(registry, () => Today);
    }

    public static IEnumerable<object[]> CaseIds() => Fixture.All.Select(c => new object[] { c.Id });

    // ------------------------------------------------------------------ per case: extraction, identification, naming

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void Extracts_identifies_and_names(string id)
    {
        var c = Fixture.Get(id);
        string pdf = c.Build(TestFiles.NewTempFolder());

        var form = FieldExtractor.Extract(pdf);
        Assert.True(form.Succeeded, $"{id}: extraction failed with {form.Error}");

        var identification = new FormIdentifier(registry).Identify(pdf, form.Fields.Select(f => f.Label));
        Assert.Equal(c.FormId, identification.FormId);
        Assert.Equal(c.Method, identification.Method);

        Assert.Equal(c.PatientName, FileNaming.PatientName(form));
        Assert.Equal(c.ExamDate, FileNaming.ExamDate(form, registry.DateFieldsFor(c.FormId)));

        foreach (var (label, expected) in c.Values)
        {
            string? actual = form.GetValue(label);
            Assert.True(actual is not null, $"{id}: no field '{label}'. Present: {string.Join(" | ", form.Fields.Select(f => f.Label))}");
            Assert.True(expected == actual, $"{id}: '{label}'\n  expected: {Show(expected)}\n  actual:   {Show(actual)}");
        }

        // The PNG name, exactly as BatchProcessor builds it for known forms.
        string imageBase = ImageBaseName(c.FormId!, FileNaming.ExamDate(form, registry.DateFieldsFor(c.FormId)), FileNaming.PatientName(form));
        if (c.ImageBaseName is not null)
        {
            Assert.Equal(c.ImageBaseName, imageBase);
        }

        AssertUsableFileName(imageBase);
    }

    // ------------------------------------------------------------------ per case: whole pipeline into Excel

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void Batch_writes_the_values_as_text_into_excel(string id)
    {
        var c = Fixture.Get(id);
        string pdf = c.Build(TestFiles.NewTempFolder());
        string output = TestFiles.NewTempFolder();

        var item = processor.Analyze(pdf);
        Assert.True(item.Form.Succeeded, $"{id}: {item.Form.Error}");
        var groups = processor.Group([item]);
        var group = Assert.Single(groups);
        Assert.Equal(c.FormId, group.FormId);

        string excelBase = FileNaming.DefaultExcelBaseName(c.FormId!, c.ExamDate ?? Today);
        Assert.Equal(excelBase, group.DefaultName);

        var result = processor.Run(groups, new Dictionary<string, string>(), output, []);

        Assert.True(result.Problems.Count == 0, $"{id}: {string.Join("; ", result.Problems.Select(p => $"{p.File}: {p.Message}"))}");
        Assert.Equal(1, result.ProcessedCount);
        string xlsx = Path.Combine(output, excelBase + ".xlsx");
        Assert.True(File.Exists(xlsx), $"{id}: {xlsx} missing. Written: {string.Join(", ", result.WrittenFiles)}");

        if (item.Form.HasImages && c.ImageBaseName is not null)
        {
            Assert.True(File.Exists(Path.Combine(output, c.ImageBaseName + ".png")),
                $"{id}: PNG '{c.ImageBaseName}.png' missing. Written: {string.Join(", ", result.WrittenFiles.Select(Path.GetFileName))}");
        }

        using var wb = new XLWorkbook(xlsx);
        var ws = wb.Worksheet(1);
        Assert.Equal(ExcelWriter.FileRowLabel, ws.Cell(1, 1).GetString());
        Assert.Equal(c.FileName, ws.Cell(1, 2).GetString());
        AssertCells(ws, column: 2, c);
    }

    // ------------------------------------------------------------------ all cases in one batch

    [Fact]
    public void Mixed_batch_of_all_fixtures_groups_by_form_and_keeps_every_value()
    {
        string input = TestFiles.NewTempFolder();
        string output = TestFiles.NewTempFolder();
        var cases = Fixture.All;
        var items = cases.Select(c => processor.Analyze(c.Build(input))).ToList();
        Assert.All(items, i => Assert.True(i.Form.Succeeded, $"{i.FileName}: {i.Form.Error}"));

        var groups = processor.Group(items);

        // One group per form, in the order the forms first appear, with the latest exam date (or today) in the name.
        var expectedGroups = cases.GroupBy(c => c.FormId!).ToList();
        Assert.Equal(expectedGroups.Select(g => g.Key).ToArray(), groups.Select(g => g.FormId).ToArray());
        foreach (var (expected, actual) in expectedGroups.Zip(groups))
        {
            Assert.Equal(expected.Select(c => c.FileName).ToArray(), actual.Items.Select(i => i.FileName).ToArray());
            var dates = expected.Where(c => c.ExamDate is not null).Select(c => c.ExamDate!.Value).ToList();
            Assert.Equal(FileNaming.DefaultExcelBaseName(expected.Key, dates.Count > 0 ? dates.Max() : Today), actual.DefaultName);
        }

        var result = processor.Run(groups, new Dictionary<string, string>(), output, []);
        Assert.True(result.Problems.Count == 0, string.Join("; ", result.Problems.Select(p => $"{p.File}: {p.Message}")));
        Assert.Equal(cases.Count, result.ProcessedCount);

        foreach (var group in groups)
        {
            using var wb = new XLWorkbook(Path.Combine(output, group.DefaultName + ".xlsx"));
            var ws = wb.Worksheet(1);
            foreach (var c in cases.Where(c => c.FormId == group.FormId))
            {
                var header = ws.Row(1).CellsUsed().Single(x => x.GetString() == c.FileName);
                AssertCells(ws, header.Address.ColumnNumber, c);
            }
        }
    }

    // ------------------------------------------------------------------ Excel robustness

    /// <summary>
    /// An Excel cell holds at most 32,767 characters. A very long entry (e.g. a pasted report) must not cost the whole
    /// workbook: the file is still written and the cell holds as much of the text as fits.
    /// (Judgement call: truncating the one cell is the most useful outcome; losing every patient of the group is not.)
    /// </summary>
    [Fact]
    public void Text_longer_than_an_excel_cell_does_not_lose_the_workbook()
    {
        const int ExcelCellLimit = 32767;
        string input = TestFiles.NewTempFolder();
        string output = TestFiles.NewTempFolder();
        string longText = string.Concat(Enumerable.Repeat("Beschwerden seit Jahren, Details siehe Befund. ", 900)).Trim(); // ≈ 42,000 chars
        Assert.True(longText.Length > ExcelCellLimit);

        string pdf = TestFiles.Fill(TestFiles.G37, Path.Combine(input, "Anamnesebogen G 37 - Lang.pdf"), f => f
            .Text("Name", "Langtext").Text("Vorname", "Lina").Text("Datum der Untersuchung", "03.04.2024")
            .Text("Bemerkungen Erläuterungen:", longText));
        string other = TestFiles.Fill(TestFiles.G37, Path.Combine(input, "Anamnesebogen G 37 - Kurz.pdf"), f => f
            .Text("Name", "Kurz").Text("Vorname", "Kai").Text("Datum der Untersuchung", "02.04.2024"));

        var item = processor.Analyze(pdf);
        Assert.Equal(longText, item.Form.GetValue("Bemerkungen Erläuterungen:"));

        var groups = processor.Group([item, processor.Analyze(other)]);
        var result = processor.Run(groups, new Dictionary<string, string>(), output, []);

        Assert.True(result.Problems.Count == 0, string.Join("; ", result.Problems.Select(p => $"{p.File}: {p.Message}")));
        string xlsx = Path.Combine(output, "20240403 - Ergebnisse Anamnesebogen G 37.xlsx");
        Assert.True(File.Exists(xlsx));
        using var wb = new XLWorkbook(xlsx);
        var ws = wb.Worksheet(1);
        string cell = ws.Cell(RowOf(ws, "Bemerkungen Erläuterungen:"), 2).GetString();
        Assert.True(cell.Length is > 1000 and <= ExcelCellLimit, $"cell length {cell.Length}");
        Assert.StartsWith(cell[..1000], longText);
        Assert.Equal("Kurz", ws.Cell(RowOf(ws, "Name"), 3).GetString());
    }

    /// <summary>Text pasted from Word can contain a vertical tab (soft line break) or other control characters.</summary>
    [Fact]
    public void Control_characters_in_values_do_not_break_the_workbook()
    {
        string input = TestFiles.NewTempFolder();
        string output = TestFiles.NewTempFolder();
        string pdf = TestFiles.Fill(TestFiles.G25, Path.Combine(input, "Anamnesebogen G 25 - Steuer.pdf"), f => f
            .Text("Name", "Steuer").Text("Vorname", "Zeichen").Text("Datum der Untersuchung", "03.04.2024")
            .Text("Medikamente", "Zeile 1\vZeile 2\u0001Ende"));

        var groups = processor.Group([processor.Analyze(pdf)]);
        var result = processor.Run(groups, new Dictionary<string, string>(), output, []);

        Assert.Empty(result.Problems);
        using var wb = new XLWorkbook(Path.Combine(output, "20240403 - Ergebnisse Anamnesebogen G 25.xlsx"));
        var ws = wb.Worksheet(1);
        string cell = ws.Cell(RowOf(ws, "Medikamente"), 2).GetString();
        Assert.Contains("Zeile 1", cell);
        Assert.Contains("Zeile 2", cell);
        Assert.Contains("Ende", cell);
    }

    // ------------------------------------------------------------------ helpers

    private string ImageBaseName(string formId, DateOnly? examDate, string patient) =>
        FileNaming.ImageBaseName(FileNaming.DefaultExcelBaseName(formId, examDate ?? Today), patient);

    /// <summary>A file name Windows accepts and that is valid UTF-16 (no half surrogate pairs).</summary>
    private static void AssertUsableFileName(string baseName)
    {
        Assert.InRange(baseName.Length, 1, 150);
        Assert.DoesNotContain(baseName, ch => Path.GetInvalidFileNameChars().Contains(ch));
        Assert.False(baseName.EndsWith('.') || baseName.EndsWith(' '), $"'{baseName}' ends with a dot or blank");
        for (int i = 0; i < baseName.Length; i++)
        {
            if (char.IsHighSurrogate(baseName[i]))
            {
                Assert.True(i + 1 < baseName.Length && char.IsLowSurrogate(baseName[i + 1]), $"Lone high surrogate at {i} in '{baseName}'");
                i++;
            }
            else
            {
                Assert.False(char.IsLowSurrogate(baseName[i]), $"Lone low surrogate at {i} in '{baseName}'");
            }
        }
    }

    private static void AssertCells(IXLWorksheet ws, int column, Fixture c)
    {
        foreach (var (label, expected) in c.Values)
        {
            var cell = ws.Cell(RowOf(ws, label), column);
            Assert.False(cell.HasFormula, $"{c.Id}: '{label}' was written as a formula");
            Assert.True(cell.DataType is XLDataType.Text or XLDataType.Blank, $"{c.Id}: '{label}' has type {cell.DataType}");
            string actual = cell.GetString();
            Assert.True(expected == actual, $"{c.Id}: Excel '{label}'\n  expected: {Show(expected)}\n  actual:   {Show(actual)}");
        }
    }

    private static int RowOf(IXLWorksheet ws, string label)
    {
        var cell = ws.Column(1).CellsUsed().FirstOrDefault(x => x.GetString() == label);
        Assert.True(cell is not null, $"No row '{label}' in column A");
        return cell!.Address.RowNumber;
    }

    private static string Show(string? s) =>
        s is null ? "<null>" : "\"" + s.Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t") + "\"" + $" (len {s.Length})";
}

/// <summary>One case of Fixtures/fixtures.json.</summary>
public sealed class Fixture
{
    private static readonly Lazy<IReadOnlyList<Fixture>> Cases = new(Load);

    public static IReadOnlyList<Fixture> All => Cases.Value;

    public static Fixture Get(string id) => All.Single(c => c.Id == id);

    public required string Id { get; init; }
    public required string Blank { get; init; }
    public required string FileName { get; init; }
    public required IReadOnlyList<JsonObject> Inputs { get; init; }
    public string? FormId { get; init; }
    public IdentificationMethod Method { get; init; }
    public required string PatientName { get; init; }
    public DateOnly? ExamDate { get; init; }
    public string? ImageBaseName { get; init; }
    public required IReadOnlyList<(string Label, string Value)> Values { get; init; }

    public override string ToString() => Id;

    /// <summary>Creates the filled PDF in <paramref name="folder"/> and returns its path.</summary>
    public string Build(string folder)
    {
        string blank = Blank switch
        {
            "G20" => TestFiles.G20,
            "G24" => TestFiles.G24,
            "G25" => TestFiles.G25,
            "G35" => TestFiles.G35,
            "G37" => TestFiles.G37,
            "Freien" => TestFiles.Freien,
            _ => throw new InvalidOperationException($"{Id}: unknown blank '{Blank}'"),
        };

        return TestFiles.Fill(blank, Path.Combine(folder, FileName), f =>
        {
            foreach (var input in Inputs)
            {
                string field = (string)input["field"]!;
                if (input["text"] is JsonNode text)
                {
                    int repeat = (int?)input["repeat"] ?? 1;
                    f.Text(field, string.Concat(Enumerable.Repeat((string)text!, repeat)));
                }
                else if (input["check"] is JsonNode check && (bool)check)
                {
                    f.Check(field);
                }
                else if (input["radio"] is JsonNode radio)
                {
                    f.Radio(field, (int)radio);
                }
                else
                {
                    throw new InvalidOperationException($"{Id}: input for '{field}' has no text/check/radio");
                }
            }
        });
    }

    private static IReadOnlyList<Fixture> Load()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "fixtures.json");
        var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        var root = JsonNode.Parse(File.ReadAllText(path), documentOptions: options)!.AsArray();
        var cases = root.Select(n => FromJson(n!.AsObject())).ToList();

        var duplicate = cases.GroupBy(c => c.Id).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new InvalidOperationException($"Duplicate fixture id '{duplicate.Key}'");
        }

        return cases;
    }

    private static Fixture FromJson(JsonObject o)
    {
        string id = (string)o["id"]!;
        var e = o["expected"]!.AsObject();
        string? date = (string?)e["examDate"];
        return new Fixture
        {
            Id = id,
            Blank = (string)o["blank"]!,
            FileName = (string)o["fileName"]!,
            Inputs = o["inputs"]!.AsArray().Select(i => i!.AsObject()).ToList(),
            FormId = (string?)e["formId"],
            Method = Enum.Parse<IdentificationMethod>((string)e["method"]!),
            PatientName = (string)e["patientName"]!,
            ExamDate = date is null ? null : DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            ImageBaseName = (string?)e["imageBaseName"],
            Values = e["values"]!.AsObject().Select(kv => (kv.Key, ExpectedValue(id, kv.Value))).ToList(),
        };
    }

    /// <summary>A plain string, or { "text": ..., "repeat": n, "trimEnd": bool } for long values.</summary>
    private static string ExpectedValue(string id, JsonNode? node)
    {
        if (node is JsonValue v)
        {
            return (string)v!;
        }

        if (node is JsonObject o)
        {
            string s = string.Concat(Enumerable.Repeat((string)o["text"]!, (int?)o["repeat"] ?? 1));
            return (bool?)o["trimEnd"] == true ? s.TrimEnd() : s;
        }

        throw new InvalidOperationException($"{id}: expected value must be a string or an object");
    }
}

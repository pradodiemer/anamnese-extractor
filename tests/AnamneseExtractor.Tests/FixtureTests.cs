using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using AnamneseExtractor.Core;
using static AnamneseExtractor.Tests.ListTestHelpers;

namespace AnamneseExtractor.Tests;

/// <summary>
/// Data-driven tests over the synthetic cases in Fixtures/fixtures.json (all people invented).
/// Each case fills a blank form, then checks extraction, identification and the entry in the Untersuchungsliste.
/// </summary>
public class FixtureTests
{
    private readonly FormRegistry registry = FormRegistry.LoadEmbedded();
    private readonly BatchProcessor processor;

    public FixtureTests()
    {
        processor = new BatchProcessor(registry, () => new DateTime(2026, 12, 23, 10, 30, 0));
    }

    public static IEnumerable<object[]> CaseIds() => Fixture.All.Select(c => new object[] { c.Id });

    // ------------------------------------------------------------------ per case: extraction and identification

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void Extracts_and_identifies(string id)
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
    }

    // ------------------------------------------------------------------ per case: whole pipeline into the list

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void Each_case_is_entered_into_the_list_as_plain_values(string id)
    {
        var c = Fixture.Get(id);
        string folder = TestFiles.NewTempFolder();
        string pdf = c.Build(folder);
        string list = CopyTemplate(folder);

        var item = processor.Analyze(pdf);
        Assert.True(item.Form.Succeeded, $"{id}: {item.Form.Error}");
        var record = processor.Record(item);
        var result = processor.Run([item], list);

        if (!record.HasName)
        {
            Assert.Equal(0, result.EnteredCount);
            Assert.Equal((c.FileName, ErrorMessages.NoName), Assert.Single(result.Problems));
            return;
        }

        Assert.True(result.Problems.Count == 0, $"{id}: {string.Join("; ", result.Problems.Select(p => $"{p.File}: {p.Message}"))}");
        Assert.Equal(1, result.EnteredCount);

        var cells = ListCells(list);
        AssertText(cells, "A10", record.Name, id);
        AssertText(cells, "B10", record.Vorname, id);
        AssertText(cells, "E10", record.Taetigkeit, id);

        // The examination comes from the list's own dropdown (G 35 is not in it and is written as is).
        string exam = cells["I10"].InnerText;
        Assert.Contains(registry.ListMatchFor(c.FormId!).Replace(" ", ""), exam.Replace(" ", ""), StringComparison.OrdinalIgnoreCase);

        // A readable exam date is a real date; one that can't be read stays text and is pointed out.
        if (record.ExamDate is { } date)
        {
            Assert.Equal(date.ToDateTime(TimeOnly.MinValue).ToOADate().ToString(CultureInfo.InvariantCulture), cells["F10"].CellValue!.Text);
        }
        else if (record.ExamDateText.Length > 0)
        {
            AssertText(cells, "F10", record.ExamDateText, id);
            Assert.Contains(ErrorMessages.DateUnreadable(c.FileName, "Untersuchungsdatum"), result.Warnings);
        }
    }

    /// <summary>Text cells hold exactly the text: no formula, nothing Excel could turn into a number or a link.</summary>
    private static void AssertText(Dictionary<string, DocumentFormat.OpenXml.Spreadsheet.Cell> cells, string reference, string expected, string id)
    {
        var cell = cells[reference];
        Assert.Null(cell.CellFormula);
        if (expected.Length > 0)
        {
            Assert.True(cell.DataType?.Value == DocumentFormat.OpenXml.Spreadsheet.CellValues.InlineString, $"{id}: {reference} is not text");
        }

        Assert.True(expected == cell.InnerText, $"{id}: {reference}\n  expected: {Show(expected)}\n  actual:   {Show(cell.InnerText)}");
    }

    // ------------------------------------------------------------------ all cases in one batch

    [Fact]
    public void All_cases_in_one_batch_are_entered_or_reported()
    {
        string folder = TestFiles.NewTempFolder();
        var items = Fixture.All.Select(c => processor.Analyze(c.Build(folder))).ToList();
        Assert.All(items, i => Assert.True(i.Form.Succeeded, $"{i.FileName}: {i.Form.Error}"));
        string list = CopyTemplate(folder);

        var result = processor.Run(items, list);

        Assert.Equal(items.Count, result.EnteredCount + result.Problems.Count);
        Assert.All(result.Problems, p => Assert.Contains(p.Message, new[] { ErrorMessages.NoName, ErrorMessages.AlreadyEntered }));

        var layout = ListLayout.Read(list);
        Assert.Equal(result.NewPersons, layout.Blocks.Count(b => !b.IsFree));
    }

    /// <summary>Text pasted from Word can contain a vertical tab or other control characters Excel cannot store.</summary>
    [Fact]
    public void Control_characters_in_values_do_not_break_the_list()
    {
        string folder = TestFiles.NewTempFolder();
        string pdf = TestFiles.Fill(TestFiles.G25, Path.Combine(folder, "Anamnesebogen G 25 - Steuer.pdf"), f => f
            .Text("Name", "Steuer").Text("Vorname", "Zeichen").Text("Datum der Untersuchung", "03.04.2024")
            .Text("Ausgeübte Tätigkeit", "Zeile 1\vZeile 2\u0001Ende"));
        string list = CopyTemplate(folder);

        var result = processor.Run([processor.Analyze(pdf)], list);

        Assert.Empty(result.Problems);
        Assert.Equal("Zeile 1 Zeile 2 Ende", ListCells(list)["E10"].InnerText);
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

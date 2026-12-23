using System.Xml.Linq;
using AnamneseExtractor.Core;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Spreadsheet;
using static AnamneseExtractor.Tests.FailureModeHelpers;
using static AnamneseExtractor.Tests.ListTestHelpers;

namespace AnamneseExtractor.Tests;

/// <summary>Version 2: entering forms into the customer's Untersuchungsliste.</summary>
public sealed class ListTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 23, 10, 30, 0);

    private readonly FormRegistry registry = FormRegistry.LoadEmbedded();
    private readonly BatchProcessor processor;
    private readonly string dir = TestFiles.NewTempFolder();

    public ListTests()
    {
        processor = new BatchProcessor(registry, () => Now);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(dir, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private ListPlan Plan(string list, params PatientRecord[] records) =>
        ListPlanner.Plan(list, ListLayout.Read(list), records, registry);

    private ListPlan Enter(string list, params PatientRecord[] records)
    {
        var plan = Plan(list, records);
        if (plan.Placements.Count > 0)
        {
            ListWriter.Write(plan, Now);
        }

        return plan;
    }

    // ================================================================= layout

    [Fact]
    public void Reads_the_layout_of_the_real_list()
    {
        var layout = ListLayout.Read(TemplatePath);

        Assert.Equal("Untersuchungsliste", layout.Sheet);
        Assert.Equal(9, layout.HeaderRow);
        Assert.Equal("A", layout.Columns[ListColumn.Name]);
        Assert.Equal("B", layout.Columns[ListColumn.Vorname]);
        Assert.Equal("C", layout.Columns[ListColumn.Geschlecht]);
        Assert.Equal("D", layout.Columns[ListColumn.Geburtsdatum]);
        Assert.Equal("E", layout.Columns[ListColumn.Taetigkeit]);
        Assert.Equal("F", layout.Columns[ListColumn.Untersuchungsdatum]);
        Assert.Equal("G", layout.Columns[ListColumn.Teilnahme]);
        Assert.Equal("I", layout.Columns[ListColumn.Untersuchung]);

        Assert.Equal(200, layout.Blocks.Count);
        Assert.Equal(10, layout.Blocks[0].WhiteRow);
        Assert.Equal([11, 12, 13], layout.Blocks[0].GreyRows);
        Assert.Equal(806, layout.Blocks[^1].WhiteRow);
        Assert.All(layout.Blocks, b => Assert.True(b.IsFree));

        Assert.Contains("Lärm (G20)", layout.ExamOptions);
        Assert.Contains("Arbeiten im Freien", layout.ExamOptions);
        Assert.DoesNotContain(layout.ExamOptions, o => o.Contains("G35", StringComparison.Ordinal));
    }

    [Fact]
    public void Finds_the_columns_by_their_header_in_other_list_versions()
    {
        // Another customer's version: header further up, an extra column in front, Vorname before Name.
        string[] headers = ["Pers.-Nr.", "Vorname", "Name", "Geburtsdatum", "Tätigkeit", "Untersuchungsdatum", "Teilnahme", "Untersuchungsart", "durchgeführte Untersuchung"];
        string list = CreateList(Path.Combine(dir, "andere Version.xlsx"), headerRow: 5, blocks: 2, headers: headers);

        var layout = ListLayout.Read(list);

        Assert.Equal(5, layout.HeaderRow);
        Assert.Equal("C", layout.Columns[ListColumn.Name]);
        Assert.Equal("B", layout.Columns[ListColumn.Vorname]);
        Assert.False(layout.Columns.ContainsKey(ListColumn.Geschlecht));
        Assert.Equal("I", layout.Columns[ListColumn.Untersuchung]);
        Assert.Equal([6, 10], layout.Blocks.Select(b => b.WhiteRow));
        Assert.Equal(StandardOptions, layout.ExamOptions);

        Enter(list, Person("Muster", gender: "w"));
        var cells = ListCells(list);
        Assert.Equal("Muster", cells["C6"].InnerText);
        Assert.Equal("Erika", cells["B6"].InnerText);
        Assert.Equal("Lärm (G20)", cells["I6"].InnerText);
    }

    [Fact]
    public void A_workbook_that_is_not_a_list_is_refused()
    {
        string other = CreateList(Path.Combine(dir, "falsch.xlsx"), headers: ["Artikel", "Menge", "Preis"]);
        string notExcel = Path.Combine(dir, "Liste.xlsm");
        File.WriteAllText(notExcel, "kein Excel");

        Assert.Equal(ErrorMessages.NotAList, Assert.Throws<ListException>(() => ListLayout.Read(other)).Message);
        Assert.Equal(ErrorMessages.ListUnreadable, Assert.Throws<ListException>(() => ListLayout.Read(notExcel)).Message);
    }

    // ================================================================= rules 1–8

    [Fact]
    public void A_new_person_fills_the_white_row()
    {
        string list = CopyTemplate(dir);

        var plan = Enter(list, Person("Muster", gender: "weiblich", job: "Gabelstaplerfahrerin"));

        Assert.Equal(10, Assert.Single(plan.Placements).Row);
        Assert.Empty(plan.Warnings);
        using var wb = new XLWorkbook(list);
        var ws = wb.Worksheet("Untersuchungsliste");
        Assert.Equal("Muster", ws.Cell("A10").GetString());
        Assert.Equal("Erika", ws.Cell("B10").GetString());
        Assert.Equal("w", ws.Cell("C10").GetString());
        Assert.Equal(new DateTime(1980, 2, 1), ws.Cell("D10").GetDateTime());
        Assert.Equal("Gabelstaplerfahrerin", ws.Cell("E10").GetString());
        Assert.Equal(new DateTime(2026, 12, 10), ws.Cell("F10").GetDateTime());
        Assert.Equal("teilgenommen", ws.Cell("G10").GetString());
        Assert.Equal("", ws.Cell("H10").GetString());
        Assert.Equal("Lärm (G20)", ws.Cell("I10").GetString());

        // The grey rows still copy the white row by formula.
        Assert.Equal("A10", ws.Cell("A11").FormulaA1);
        Assert.Equal("G10", ws.Cell("G13").FormulaA1);
    }

    [Fact]
    public void Dates_are_real_dates_in_the_cells_own_format()
    {
        string list = CopyTemplate(dir);
        var before = ListCells(list);

        Enter(list, Person("Muster"));

        var after = ListCells(list);
        foreach (var cell in new[] { "D10", "F10" })
        {
            Assert.Null(after[cell].DataType);
            Assert.Equal(before[cell].StyleIndex!.Value, after[cell].StyleIndex!.Value);
        }

        Assert.Equal(new DateTime(1980, 2, 1).ToOADate().ToString(System.Globalization.CultureInfo.InvariantCulture), after["D10"].CellValue!.Text);
    }

    [Fact]
    public void Further_forms_of_the_same_person_go_into_the_grey_rows()
    {
        string list = CopyTemplate(dir);

        var plan = Enter(list,
            Person("Muster", form: "G 20"),
            Person("Muster", form: "G 24"),
            Person("Becker", vorname: "Paul", form: "G 25"),
            Person("Muster", form: "G 37"));

        Assert.Equal([10, 11, 14, 12], plan.Placements.Select(p => p.Row));
        Assert.Equal(2, plan.NewPersons);
        var cells = ListCells(list);
        Assert.Equal("Haut (G24)", cells["I11"].InnerText);
        Assert.Equal("Bildschirmarbeitsplätze (G37)", cells["I12"].InnerText);
        Assert.Equal("Becker", cells["A14"].InnerText);

        // Grey rows get only the examination; Name etc. stay formulas.
        Assert.NotNull(cells["A11"].CellFormula);
        Assert.NotNull(cells["F11"].CellFormula);
    }

    [Fact]
    public void A_person_already_in_the_list_gets_their_next_grey_row()
    {
        string list = CopyTemplate(dir);
        Enter(list, Person("Muster", form: "G 20"), Person("Becker", vorname: "Paul"));

        // A later batch, with different spelling of the same person.
        var plan = Enter(list, Person("  MUSTER ", vorname: "erika", birth: "1.2.80", form: "G 24"));

        Assert.Equal(11, Assert.Single(plan.Placements).Row);
        Assert.Equal("Haut (G24)", ListCells(list)["I11"].InnerText);
    }

    [Fact]
    public void Same_name_with_another_birth_date_is_another_person()
    {
        string list = CopyTemplate(dir);

        var plan = Enter(list, Person("Muster", birth: "01.02.1980"), Person("Muster", birth: "03.04.1990", form: "G 24"));

        Assert.Equal([10, 14], plan.Placements.Select(p => p.Row));
    }

    [Fact]
    public void When_all_grey_rows_are_taken_the_person_gets_a_new_white_row()
    {
        string list = CopyTemplate(dir);

        var plan = Enter(list,
            Person("Muster", form: "G 20"),
            Person("Muster", form: "G 24"),
            Person("Muster", form: "G 25"),
            Person("Muster", form: "G 37"),
            Person("Muster", form: "Arbeiten im Freien"));

        Assert.Equal([10, 11, 12, 13, 14], plan.Placements.Select(p => p.Row));
        var cells = ListCells(list);
        Assert.Equal("Muster", cells["A14"].InnerText);
        Assert.Equal("Arbeiten im Freien", cells["I14"].InnerText);
    }

    [Fact]
    public void When_the_list_is_full_the_remaining_forms_are_reported_and_nothing_is_overwritten()
    {
        string list = CreateList(Path.Combine(dir, "klein.xlsx"), blocks: 1, greyRows: 1);

        var plan = Enter(list, Person("Muster"), Person("Muster", form: "G 24"), Person("Becker", file: "Becker.pdf"), Person("Muster", form: "G 37", file: "Muster G37.pdf"));

        Assert.Equal([10, 11], plan.Placements.Select(p => p.Row));
        Assert.Equal([("Becker.pdf", ErrorMessages.ListFull), ("Muster G37.pdf", ErrorMessages.ListFull)], plan.Skipped);
        Assert.Equal("Muster", ListCells(list)["A10"].InnerText);
    }

    [Fact]
    public void Running_the_same_batch_twice_enters_nothing_twice()
    {
        string list = CopyTemplate(dir);
        var records = new[] { Person("Muster"), Person("Muster", form: "G 24"), Person("Becker", vorname: "Paul") };
        Enter(list, records);
        byte[] before = File.ReadAllBytes(list);

        var plan = Plan(list, records);

        Assert.Empty(plan.Placements);
        Assert.All(plan.Skipped, s => Assert.Equal(ErrorMessages.AlreadyEntered, s.Message));
        Assert.Equal(3, plan.Skipped.Count);
        Assert.Equal(before, File.ReadAllBytes(list));
    }

    [Fact]
    public void A_grey_row_with_a_different_date_is_not_entered_again_on_a_second_run()
    {
        // The grey row's date cell is a formula copying the white row's date, so the second form's own date
        // (03.12.) can't be read back from the list. The second run must still recognise it.
        string list = CopyTemplate(dir);
        var records = new[] { Person("Muster", exam: "10.12.2026"), Person("Muster", exam: "03.12.2026") };
        var first = Enter(list, records);
        Assert.Equal([10, 11], first.Placements.Select(p => p.Row));

        var plan = Plan(list, records);

        Assert.Empty(plan.Placements);
        Assert.Equal(2, plan.Skipped.Count);
        Assert.All(plan.Skipped, s => Assert.Equal(ErrorMessages.AlreadyEntered, s.Message));
    }

    [Fact]
    public void The_same_file_twice_in_one_batch_is_entered_once()
    {
        string list = CopyTemplate(dir);

        var plan = Enter(list, Person("Muster", file: "a.pdf"), Person("Muster", file: "a.pdf"));

        Assert.Single(plan.Placements);
        Assert.Equal(("a.pdf", ErrorMessages.AlreadyEntered), Assert.Single(plan.Skipped));
    }

    [Fact]
    public void An_examination_missing_from_the_dropdown_is_written_as_text_with_a_warning()
    {
        string list = CopyTemplate(dir);

        var plan = Enter(list, Person("Muster", form: "G 35", file: "G35 Muster.pdf"));

        Assert.Equal("G 35", ListCells(list)["I10"].InnerText);
        Assert.Equal(ErrorMessages.ExamNotInList("G35 Muster.pdf", "G 35"), Assert.Single(plan.Warnings));

        // Run again: the form is skipped, and a skipped form gets no warning about its examination.
        var again = Plan(list, [Person("Muster", form: "G 35", file: "G35 Muster.pdf")]);
        Assert.Single(again.Skipped);
        Assert.Empty(again.Warnings);
    }

    [Fact]
    public void A_new_dropdown_entry_is_used_as_soon_as_the_list_has_it()
    {
        string list = CreateList(Path.Combine(dir, "mit G35.xlsx"), options: [.. StandardOptions, "Arbeitsaufenthalt im Ausland (G35)"]);

        var plan = Enter(list, Person("Muster", form: "G 35"));

        Assert.Empty(plan.Warnings);
        Assert.Equal("Arbeitsaufenthalt im Ausland (G35)", ListCells(list)["I10"].InnerText);
    }

    [Fact]
    public void An_unknown_form_is_entered_and_the_user_is_told_which_row_to_complete()
    {
        string list = CopyTemplate(dir);

        var plan = Enter(list, Person("Muster", form: null, file: "scan.pdf"));

        var cells = ListCells(list);
        Assert.Equal("Muster", cells["A10"].InnerText);
        Assert.Equal(string.Empty, cells["I10"].InnerText);
        Assert.Equal(ErrorMessages.ExamUnknown("scan.pdf", 10), Assert.Single(plan.Warnings));
    }

    [Fact]
    public void A_form_without_a_name_is_not_entered()
    {
        string list = CopyTemplate(dir);

        var plan = Plan(list, Person("", vorname: "", file: "leer.pdf"));

        Assert.Empty(plan.Placements);
        Assert.Equal(("leer.pdf", ErrorMessages.NoName), Assert.Single(plan.Skipped));
    }

    [Theory]
    [InlineData("männlich", "m", false)]
    [InlineData("W", "w", false)]
    [InlineData("divers", "d", false)]
    [InlineData("", "", false)]
    [InlineData("keine Angabe", "keine Angabe", true)]
    public void Gender_is_written_as_m_w_or_d(string written, string expected, bool warns)
    {
        string list = CopyTemplate(dir);

        var plan = Enter(list, Person("Muster", gender: written, file: "g.pdf"));

        Assert.Equal(expected, ListCells(list)["C10"].InnerText);
        Assert.Equal(warns, plan.Warnings.Contains(ErrorMessages.GenderUnclear("g.pdf")));
    }

    [Fact]
    public void Unreadable_dates_are_written_as_text_with_a_warning()
    {
        string list = CopyTemplate(dir);

        var plan = Enter(list, Person("Muster", birth: "Frühjahr 1980", exam: "3. April 2026", file: "d.pdf"));

        var cells = ListCells(list);
        Assert.Equal("Frühjahr 1980", cells["D10"].InnerText);
        Assert.Equal("3. April 2026", cells["F10"].InnerText);
        Assert.Contains(ErrorMessages.DateUnreadable("d.pdf", "Geburtsdatum"), plan.Warnings);
        Assert.Contains(ErrorMessages.DateUnreadable("d.pdf", "Untersuchungsdatum"), plan.Warnings);
    }

    [Fact]
    public void A_different_exam_date_in_a_grey_row_is_reported()
    {
        string list = CopyTemplate(dir);

        var plan = Enter(list, Person("Muster", exam: "10.12.2026"), Person("Muster", form: "G 24", exam: "17.12.2026", file: "später.pdf"));

        Assert.Equal(11, plan.Placements[1].Row);
        Assert.Equal(ErrorMessages.DateDiffers("später.pdf"), Assert.Single(plan.Warnings));
    }

    [Fact]
    public void No_message_contains_patient_data()
    {
        string list = CreateList(Path.Combine(dir, "klein.xlsx"), blocks: 1, greyRows: 1);

        var plan = Enter(list,
            Person("Geheimname", vorname: "Vertraulich", birth: "Frühjahr 1980", gender: "unklar", form: "G 35", file: "a.pdf"),
            Person("Geheimname", vorname: "Vertraulich", birth: "Frühjahr 1980", form: null, exam: "11.12.2026", file: "b.pdf"),
            Person("Anderer", vorname: "Mensch", file: "c.pdf"),
            Person("", vorname: "", file: "d.pdf"));

        var messages = plan.Skipped.Select(s => s.Message).Concat(plan.Warnings).ToList();
        Assert.True(messages.Count >= 5, string.Join("\n", messages));
        AssertNoneContain(messages, "Geheimname", "Vertraulich", "Frühjahr", "unklar", "Anderer", "Mensch");
    }

    // ================================================================= safety of the workbook

    [Fact]
    public void Everything_outside_the_filled_cells_stays_exactly_as_it_was()
    {
        string list = CopyTemplate(dir);
        var before = Parts(list);
        var beforeCells = ListCells(list);

        var plan = Enter(list, Person("Muster", gender: "w"), Person("Muster", form: "G 24"), Person("Becker", vorname: "Paul", form: "G 35"));

        var after = Parts(list);
        Assert.Equal(before.Keys.Order(), after.Keys.Order());

        // The list sheet: only the planned cells differ.
        const string sheet = "xl/worksheets/sheet1.xml";
        const string workbook = "xl/workbook.xml";
        foreach (var (name, bytes) in before.Where(p => p.Key is not sheet and not workbook))
        {
            Assert.True(bytes.AsSpan().SequenceEqual(after[name]), $"{name} wurde verändert.");
        }

        var changed = plan.Placements
            .SelectMany(p => p.IsWhiteRow ? "ABCDEFGI".Select(c => $"{c}{p.Row}") : [$"I{p.Row}"])
            .ToHashSet();
        var afterCells = ListCells(list);
        Assert.Equal(beforeCells.Keys.Order(), afterCells.Keys.Order());
        foreach (var (reference, cell) in beforeCells.Where(c => !changed.Contains(c.Key)))
        {
            Assert.True(cell.OuterXml == afterCells[reference].OuterXml, $"Zelle {reference} wurde verändert.");
        }

        // Outside the cells (columns, validations, buttons, page setup …) the sheet is the same.
        Assert.Equal(Canonical(WithoutSheetData(before[sheet])), Canonical(WithoutSheetData(after[sheet])));

        // The workbook only gets "recalculate on open".
        var wbBefore = WithoutNamespaceDeclarations(XDocument.Load(new MemoryStream(before[workbook])).Root!);
        var wbAfter = WithoutNamespaceDeclarations(XDocument.Load(new MemoryStream(after[workbook])).Root!);
        var calc = wbAfter.Descendants().Single(e => e.Name.LocalName == "calcPr");
        Assert.Equal("1", calc.Attribute("fullCalcOnLoad")?.Value);
        calc.Attribute("fullCalcOnLoad")!.Remove();
        Assert.Equal(Canonical(wbBefore), Canonical(wbAfter));
    }

    /// <summary>
    /// The sheet without its cells and without namespace declarations: the SDK may write <c>x:sortState</c> where Excel
    /// wrote <c>sortState</c> with a default namespace. Element names (namespace + name) and content are compared.
    /// </summary>
    private static XElement WithoutSheetData(byte[] xml)
    {
        var root = XDocument.Load(new MemoryStream(xml)).Root!;
        root.Elements().Single(e => e.Name.LocalName == "sheetData").Remove();
        return WithoutNamespaceDeclarations(root);
    }

    private static XElement WithoutNamespaceDeclarations(XElement root)
    {
        foreach (var e in root.DescendantsAndSelf())
        {
            e.Attributes().Where(a => a.IsNamespaceDeclaration).Remove();
        }

        return root;
    }

    /// <summary>Element names, attributes (sorted: their order has no meaning in XML), text and children, recursively.</summary>
    private static string Canonical(XElement e) =>
        $"<{e.Name}" +
        string.Concat(e.Attributes().Select(a => $" {a.Name}=\"{a.Value}\"").Order(StringComparer.Ordinal)) + ">" +
        (e.HasElements ? string.Concat(e.Elements().Select(Canonical)) : e.Value) +
        $"</{e.Name}>\n";

    [Fact]
    public void A_backup_of_the_unchanged_list_is_made_first()
    {
        string list = CopyTemplate(dir);
        byte[] original = File.ReadAllBytes(list);

        var result = processor.Run([PdfItem("Anamnesebogen G 20 Muster.pdf", TestFiles.G20, "Untersuchungsdatum")], list);

        Assert.Equal(Path.Combine(dir, "Untersuchungsliste Test GmbH_0001_2026 - Backup 20261223-103000.xlsm"), result.BackupPath);
        Assert.Equal(original, File.ReadAllBytes(result.BackupPath!));
        Assert.NotEqual(original, File.ReadAllBytes(list));
        Assert.Equal(2, Directory.GetFiles(dir).Length); // no temporary copy left behind
    }

    [Fact]
    public void A_list_that_is_open_in_excel_is_not_touched()
    {
        string list = CopyTemplate(dir);
        byte[] original = File.ReadAllBytes(list);
        var items = new[] { PdfItem("Anamnesebogen G 20 Muster.pdf", TestFiles.G20, "Untersuchungsdatum") };

        ListException ex;
        using (new FileStream(list, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            ex = Assert.Throws<ListException>(() => processor.Run(items, list));
        }

        Assert.Equal(ErrorMessages.ListLocked, ex.Message);
        Assert.Equal(original, File.ReadAllBytes(list));
        Assert.Single(Directory.GetFiles(dir));
    }

    [Fact]
    public void Missing_list_is_a_clear_error()
    {
        Assert.Equal(ErrorMessages.NoList, Assert.Throws<ListException>(() => processor.Run([], "  ")).Message);
        Assert.Equal(ErrorMessages.ListMissing, Assert.Throws<ListException>(() => processor.Run([], Path.Combine(dir, "weg.xlsm"))).Message);
    }

    // ================================================================= whole pipeline

    [Fact]
    public void Filled_pdfs_are_entered_and_unreadable_files_reported()
    {
        string list = CopyTemplate(dir);
        string input = Path.Combine(dir, "Bögen");
        Directory.CreateDirectory(input);
        string g20 = TestFiles.Fill(TestFiles.G20, Path.Combine(input, "Anamnesebogen G 20 Muster.pdf"), f => f
            .Text("Name", "Muster").Text("Vorname", "Erika").Text("Geburtsdatum", "01.02.1980")
            .Text("Tätigkeit", "Lager").Text("Untersuchungsdatum", "10.12.2026"));
        string g24 = TestFiles.Fill(TestFiles.G24, Path.Combine(input, "Scan_0815.pdf"), f => f
            .Text("Name", "Muster").Text("Vorname", "Erika").Text("Geburtsdatum", "1.2.1980")
            .Text("Ausgeübte Tätigkeit", "Lager").Text("Datum der Untersuchung", "10.12.2026"));
        string freien = TestFiles.Fill(TestFiles.Freien, Path.Combine(input, "Arbeiten im Freien Becker.pdf"), f => f
            .Text("Name", "Becker").Text("Vorname", "Paul").Text("Geburtsdatum", "03.04.1975")
            .Text("Ausgeübte Tätigkeit aktuell", "Dachdecker").Text("Datum", "11.12.2026"));
        string photo = Path.Combine(input, "Foto.pdf");
        File.WriteAllBytes(photo, [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4]);

        var items = new[] { g20, g24, freien, photo }.Select(processor.Analyze).ToList();
        var result = processor.Run(items, list);

        Assert.Equal(3, result.EnteredCount);
        Assert.Equal(2, result.NewPersons);
        Assert.Equal(("Foto.pdf", ErrorMessages.For(ExtractionErrorKind.NotPdf)), Assert.Single(result.Problems));
        Assert.Empty(result.Warnings);

        using var wb = new XLWorkbook(list);
        var ws = wb.Worksheet("Untersuchungsliste");
        Assert.Equal("Muster", ws.Cell("A10").GetString());
        Assert.Equal("Lager", ws.Cell("E10").GetString());
        Assert.Equal("Lärm (G20)", ws.Cell("I10").GetString());
        Assert.Equal("Haut (G24)", ws.Cell("I11").GetString());
        Assert.Equal("Becker", ws.Cell("A14").GetString());
        Assert.Equal("Dachdecker", ws.Cell("E14").GetString());
        Assert.Equal(new DateTime(2026, 12, 11), ws.Cell("F14").GetDateTime());
        Assert.Equal("Arbeiten im Freien", ws.Cell("I14").GetString());
    }

    private BatchItem PdfItem(string fileName, string blank, string dateField)
    {
        string input = Path.Combine(dir, "pdf");
        Directory.CreateDirectory(input);
        string pdf = TestFiles.Fill(blank, Path.Combine(input, fileName), f => f
            .Text("Name", "Muster").Text("Vorname", "Erika").Text(dateField, "10.12.2026"));
        return processor.Analyze(pdf);
    }
}

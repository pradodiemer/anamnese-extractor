using System.IO.Compression;
using AnamneseExtractor.Core;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace AnamneseExtractor.Tests;

/// <summary>Untersuchungslisten for tests: the real (sanitized) template and small synthetic lists.</summary>
internal static class ListTestHelpers
{
    /// <summary>The real list with its VBA, button and logo; customer header and author names removed.</summary>
    public static string TemplatePath { get; } = Path.Combine(AppContext.BaseDirectory, "Templates", "Untersuchungsliste_Vorlage.xlsm");

    public static readonly string[] StandardHeaders =
    [
        "Name", "Vorname", "Geschlecht", "Geburtsdatum", "ausgeübte\nTätigkeit", "Untersuchungs-datum",
        "Teilnahme", "Untersuchungsart", "durchgeführte Untersuchung",
    ];

    public static readonly string[] StandardOptions =
    [
        "Lärm (G20)", "Haut (G24)", "Fahr-, Steuer-, Überwachungstätigkeit (G25)", "Bildschirmarbeitsplätze (G37)",
        "Arbeiten im Freien", "Grippeschutzimpfungen",
    ];

    /// <summary>A copy of the template in <paramref name="folder"/>.</summary>
    public static string CopyTemplate(string folder, string name = "Untersuchungsliste Test GmbH_0001_2026.xlsm")
    {
        string path = Path.Combine(folder, name);
        File.Copy(TemplatePath, path);
        return path;
    }

    /// <summary>
    /// A minimal list: header in <paramref name="headerRow"/>, <paramref name="blocks"/> blocks of one white row and
    /// <paramref name="greyRows"/> grey rows (formulas copying the white row, except the two examination columns), and a
    /// dropdown on "durchgeführte Untersuchung" that refers to a second sheet.
    /// </summary>
    public static string CreateList(
        string path,
        int headerRow = 9,
        int blocks = 3,
        int greyRows = 3,
        string[]? headers = null,
        string[]? options = null)
    {
        headers ??= StandardHeaders;
        options ??= StandardOptions;
        string Col(int i) => ((char)('A' + i)).ToString();
        int examIndex = Array.FindIndex(headers, h => h.StartsWith("durchgeführte", StringComparison.Ordinal));
        string examCol = Col(examIndex);

        using var doc = SpreadsheetDocument.Create(path, SpreadsheetDocumentType.Workbook);
        var wbp = doc.AddWorkbookPart();
        wbp.Workbook = new Workbook();
        var sheets = wbp.Workbook.AppendChild(new Sheets());

        var data = new SheetData();
        data.Append(new Row(new Cell(InlineText("Kunde:")) { CellReference = "A1", DataType = CellValues.InlineString }) { RowIndex = 1 });
        data.Append(new Row(headers.Select((h, i) => new Cell(InlineText(h)) { CellReference = $"{Col(i)}{headerRow}", DataType = CellValues.InlineString }))
        {
            RowIndex = (uint)headerRow,
        });

        int first = headerRow + 1, row = first;
        for (int b = 0; b < blocks; b++)
        {
            int white = row;
            data.Append(new Row(headers.Select((_, i) => new Cell { CellReference = $"{Col(i)}{white}" })) { RowIndex = (uint)white });
            row++;
            for (int g = 0; g < greyRows; g++, row++)
            {
                int r = row;
                data.Append(new Row(headers.Select((h, i) =>
                    i == examIndex || h == "Untersuchungsart"
                        ? new Cell { CellReference = $"{Col(i)}{r}" }
                        : new Cell(new CellFormula($"{Col(i)}{white}"), new CellValue("0")) { CellReference = $"{Col(i)}{r}" }))
                {
                    RowIndex = (uint)r,
                });
            }
        }

        var validation = new DataValidation(new Formula1($"Auswahl!$A$1:$A${options.Length}"))
        {
            Type = DataValidationValues.List,
            SequenceOfReferences = new ListValue<StringValue> { InnerText = $"{examCol}{first}:{examCol}{row - 1}" },
        };
        var listPart = wbp.AddNewPart<WorksheetPart>();
        listPart.Worksheet = new Worksheet(data, new DataValidations(validation) { Count = 1 });
        sheets.Append(new Sheet { Name = ListLayout.SheetName, SheetId = 1, Id = wbp.GetIdOfPart(listPart) });

        var optionData = new SheetData(options.Select((o, i) =>
            new Row(new Cell(InlineText(o)) { CellReference = $"A{i + 1}", DataType = CellValues.InlineString }) { RowIndex = (uint)(i + 1) }));
        var optionPart = wbp.AddNewPart<WorksheetPart>();
        optionPart.Worksheet = new Worksheet(optionData);
        sheets.Append(new Sheet { Name = "Auswahl", SheetId = 2, Id = wbp.GetIdOfPart(optionPart) });

        wbp.Workbook.Save();
        return path;
    }

    private static InlineString InlineText(string s) => new(new Text(s) { Space = SpaceProcessingModeValues.Preserve });

    /// <summary>A record as <see cref="PatientRecord.From"/> would build it.</summary>
    public static PatientRecord Person(
        string name,
        string vorname = "Erika",
        string birth = "01.02.1980",
        string? form = "G 20",
        string exam = "10.12.2026",
        string gender = "",
        string job = "Lager",
        string? file = null) => new()
    {
        SourceFile = file ?? $"{name} {form ?? "unbekannt"} {exam}.pdf",
        FormId = form,
        Name = name,
        Vorname = vorname,
        Geschlecht = gender,
        Taetigkeit = job,
        BirthDateText = birth,
        BirthDate = FileNaming.TryParseDate(birth, out var b) ? b : null,
        ExamDateText = exam,
        ExamDate = FileNaming.TryParseDate(exam, out var e) ? e : null,
    };

    /// <summary>Every part of an xlsx/xlsm package, uncompressed.</summary>
    public static Dictionary<string, byte[]> Parts(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        return zip.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var s = e.Open();
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        });
    }

    /// <summary>The cells of the list sheet, read directly (formula, value type, style) — what Excel stores.</summary>
    public static Dictionary<string, Cell> ListCells(string path)
    {
        using var doc = SpreadsheetDocument.Open(path, false);
        var (_, ws) = ListLayout.FindSheet(doc.WorkbookPart!)!.Value;
        return ws.Descendants<Cell>().ToDictionary(c => c.CellReference!.Value!, c => (Cell)c.CloneNode(true));
    }
}

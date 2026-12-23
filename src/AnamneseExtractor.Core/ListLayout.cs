using System.Globalization;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace AnamneseExtractor.Core;

/// <summary>Columns of the "Untersuchungsliste" sheet that the tool reads or fills.</summary>
public enum ListColumn
{
    Name,
    Vorname,
    Geschlecht,
    Geburtsdatum,
    Taetigkeit,
    Untersuchungsdatum,
    Teilnahme,
    Untersuchung,
}

/// <summary>
/// An examination already entered in a block (or planned in this run).
/// <paramref name="DateKey"/> is null when the list doesn't show the form's own date: a grey row copies the white
/// row's date by formula, so a grey row read from the file may stand for a form with any date.
/// </summary>
public sealed record ListExam(int Row, string Exam, string? DateKey);

/// <summary>
/// One person's block: a white row with the person's data, followed by grey rows whose Name…Teilnahme cells are
/// formulas copying the white row. Each further examination of the person goes into a free grey row.
/// </summary>
public sealed class ListBlock
{
    public required int WhiteRow { get; init; }
    public required IReadOnlyList<int> GreyRows { get; init; }

    /// <summary>Normalized person key (<see cref="ListKeys.Person"/>), or empty when the white row is free.</summary>
    public string PersonKey { get; set; } = string.Empty;

    /// <summary>Normalized exam date of the white row (<see cref="ListKeys.Date"/>).</summary>
    public string DateKey { get; set; } = string.Empty;

    /// <summary>Examinations in this block (white and grey rows), with their row.</summary>
    public List<ListExam> Exams { get; init; } = [];

    /// <summary>Grey rows whose examination cell is already filled.</summary>
    public HashSet<int> UsedGreyRows { get; init; } = [];

    public bool IsFree => PersonKey.Length == 0;

    public int? FreeGreyRow => GreyRows.Cast<int?>().FirstOrDefault(r => !UsedGreyRows.Contains(r!.Value));

    public ListBlock Clone() => new()
    {
        WhiteRow = WhiteRow,
        GreyRows = GreyRows,
        PersonKey = PersonKey,
        DateKey = DateKey,
        Exams = [.. Exams],
        UsedGreyRows = [.. UsedGreyRows],
    };
}

/// <summary>Comparison keys: case, spaces and date spelling must not make the same person look different.</summary>
public static class ListKeys
{
    public static string Text(string? s) =>
        string.IsNullOrWhiteSpace(s) ? string.Empty : Regex.Replace(s, @"\s+", " ").Trim().ToLowerInvariant();

    public static string Date(DateOnly? date, string? text) =>
        date is { } d ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        : FileNaming.TryParseDate(text ?? string.Empty, out var parsed) ? parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        : Text(text);

    /// <summary>Name + Vorname + birth date; empty when all three are empty.</summary>
    public static string Person(string? name, string? vorname, string birthKey)
    {
        string n = Text(name), v = Text(vorname);
        return n.Length == 0 && v.Length == 0 && birthKey.Length == 0 ? string.Empty : $"{n}|{v}|{birthKey}";
    }

    public static string Person(PatientRecord r) => Person(r.Name, r.Vorname, Date(r.BirthDate, r.BirthDateText));

    /// <summary>For matching dropdown entries: lower case, no whitespace.</summary>
    public static string Compact(string s) => Regex.Replace(s, @"\s+", string.Empty).ToLowerInvariant();
}

/// <summary>
/// The structure of an Untersuchungsliste as found in the file: header row, columns (by header text, so lists with a
/// different header or logo work too), the person blocks and the entries of the examination dropdown.
/// </summary>
public sealed class ListLayout
{
    public const string SheetName = "Untersuchungsliste";

    /// <summary>How far down the header row is searched.</summary>
    private const int MaxHeaderRow = 60;

    public required string Sheet { get; init; }
    public required int HeaderRow { get; init; }

    /// <summary>Column letters, e.g. Name → "A". Optional columns may be missing.</summary>
    public required IReadOnlyDictionary<ListColumn, string> Columns { get; init; }

    public required IReadOnlyList<ListBlock> Blocks { get; init; }

    /// <summary>Entries of the dropdown in the "durchgeführte Untersuchung" column; empty if none was found.</summary>
    public required IReadOnlyList<string> ExamOptions { get; init; }

    /// <summary>Reads the layout of the list at <paramref name="path"/>. Throws <see cref="ListException"/> with a German message.</summary>
    public static ListLayout Read(string path)
    {
        SpreadsheetDocument doc;
        try
        {
            doc = SpreadsheetDocument.Open(path, isEditable: false);
        }
        catch (IOException)
        {
            throw new ListException(ErrorMessages.ListLocked);
        }
        catch (UnauthorizedAccessException)
        {
            throw new ListException(ErrorMessages.ListLocked);
        }
        catch (Exception)
        {
            throw new ListException(ErrorMessages.ListUnreadable);
        }

        using (doc)
        {
            return Read(doc);
        }
    }

    internal static ListLayout Read(SpreadsheetDocument doc)
    {
        var workbookPart = doc.WorkbookPart ?? throw new ListException(ErrorMessages.NotAList);
        var (sheetName, worksheet) = FindSheet(workbookPart) ?? throw new ListException(ErrorMessages.NotAList);
        var strings = SharedStrings(workbookPart);
        var sheetData = worksheet.GetFirstChild<SheetData>() ?? throw new ListException(ErrorMessages.NotAList);

        var (headerRow, columns) = FindHeader(sheetData, strings) ?? throw new ListException(ErrorMessages.NotAList);
        var blocks = FindBlocks(sheetData, headerRow, columns, strings);
        if (blocks.Count == 0)
        {
            throw new ListException(ErrorMessages.NotAList);
        }

        var options = ExamOptionsFor(workbookPart, worksheet, columns[ListColumn.Untersuchung], blocks[0].WhiteRow);
        return new ListLayout
        {
            Sheet = sheetName,
            HeaderRow = headerRow,
            Columns = columns,
            Blocks = blocks,
            ExamOptions = options,
        };
    }

    // ------------------------------------------------------------------ sheet and header

    internal static (string Name, Worksheet Worksheet)? FindSheet(WorkbookPart workbookPart)
    {
        var sheet = workbookPart.Workbook?.Sheets?.Elements<Sheet>()
            .FirstOrDefault(s => string.Equals(s.Name?.Value?.Trim(), SheetName, StringComparison.OrdinalIgnoreCase));
        if (sheet?.Id?.Value is not { } id || workbookPart.GetPartById(id) is not WorksheetPart { Worksheet: { } worksheet })
        {
            return null;
        }

        return (sheet.Name!.Value!, worksheet);
    }

    private static (int Row, Dictionary<ListColumn, string> Columns)? FindHeader(SheetData sheetData, IReadOnlyList<string> strings)
    {
        foreach (var row in sheetData.Elements<Row>().TakeWhile(r => (r.RowIndex?.Value ?? 0) <= MaxHeaderRow))
        {
            var columns = new Dictionary<ListColumn, string>();
            foreach (var cell in row.Elements<Cell>())
            {
                string header = Regex.Replace(CellText(cell, strings), @"[\s\-\u00AD.]+", string.Empty).ToLowerInvariant();
                ListColumn? column = header switch
                {
                    "name" or "nachname" => ListColumn.Name,
                    "vorname" => ListColumn.Vorname,
                    "geschlecht" => ListColumn.Geschlecht,
                    "geburtsdatum" => ListColumn.Geburtsdatum,
                    "teilnahme" => ListColumn.Teilnahme,
                    _ when header.Contains("durchgeführt", StringComparison.Ordinal) => ListColumn.Untersuchung,
                    _ when header.Contains("untersuchungsdatum", StringComparison.Ordinal) => ListColumn.Untersuchungsdatum,
                    _ when header.Contains("tätigkeit", StringComparison.Ordinal) => ListColumn.Taetigkeit,
                    _ => null,
                };
                if (column is { } c && !columns.ContainsKey(c))
                {
                    columns[c] = ColumnLetters(cell.CellReference?.Value);
                }
            }

            if (columns.ContainsKey(ListColumn.Name) && columns.ContainsKey(ListColumn.Vorname) && columns.ContainsKey(ListColumn.Untersuchung))
            {
                return ((int)row.RowIndex!.Value, columns);
            }
        }

        return null;
    }

    // ------------------------------------------------------------------ blocks

    private static List<ListBlock> FindBlocks(SheetData sheetData, int headerRow, Dictionary<ListColumn, string> columns, IReadOnlyList<string> strings)
    {
        var rows = sheetData.Elements<Row>().Where(r => r.RowIndex?.Value > headerRow).ToList();
        string nameCol = columns[ListColumn.Name];
        var blocks = new List<ListBlock>();

        for (int i = 0; i < rows.Count; i++)
        {
            var white = rows[i];
            if (FindCell(white, nameCol) is { CellFormula: not null })
            {
                continue;
            }

            // Grey rows: directly following rows whose Name cell is a formula (copying the white row).
            var grey = new List<Row>();
            uint expected = white.RowIndex!.Value + 1;
            for (int j = i + 1; j < rows.Count && rows[j].RowIndex!.Value == expected && FindCell(rows[j], nameCol) is { CellFormula: not null }; j++)
            {
                grey.Add(rows[j]);
                expected++;
            }

            if (grey.Count == 0)
            {
                continue;
            }

            blocks.Add(ReadBlock(white, grey, columns, strings));
            i += grey.Count;
        }

        return blocks;
    }

    private static ListBlock ReadBlock(Row white, List<Row> grey, Dictionary<ListColumn, string> columns, IReadOnlyList<string> strings)
    {
        string Value(Row row, ListColumn column) =>
            columns.TryGetValue(column, out var letters) && FindCell(row, letters) is { CellFormula: null } cell ? CellText(cell, strings) : string.Empty;

        string DateKey(Row row) =>
            columns.TryGetValue(ListColumn.Untersuchungsdatum, out var letters) && FindCell(row, letters) is { CellFormula: null } cell
                ? CellDateKey(cell, strings)
                : string.Empty;

        string birthKey = columns.TryGetValue(ListColumn.Geburtsdatum, out var birthCol) && FindCell(white, birthCol) is { } birthCell
            ? CellDateKey(birthCell, strings)
            : string.Empty;

        var block = new ListBlock
        {
            WhiteRow = (int)white.RowIndex!.Value,
            GreyRows = grey.Select(r => (int)r.RowIndex!.Value).ToList(),
            PersonKey = ListKeys.Person(Value(white, ListColumn.Name), Value(white, ListColumn.Vorname), birthKey),
            DateKey = DateKey(white),
        };

        if (Value(white, ListColumn.Untersuchung) is { Length: > 0 } whiteExam)
        {
            block.Exams.Add(new ListExam(block.WhiteRow, whiteExam, block.DateKey));
        }

        foreach (var row in grey)
        {
            if (Value(row, ListColumn.Untersuchung) is { Length: > 0 } exam)
            {
                int r = (int)row.RowIndex!.Value;
                block.UsedGreyRows.Add(r);

                // A grey row normally copies the date by formula, so the form's own date is unknown; a typed date there wins.
                string date = DateKey(row);
                block.Exams.Add(new ListExam(r, exam, date.Length > 0 ? date : null));
            }
        }

        return block;
    }

    // ------------------------------------------------------------------ examination dropdown

    /// <summary>
    /// The entries of the dropdown (data validation list) on the examination column, read from the range it refers to,
    /// e.g. "Untersuchungsart!$B$1:$B$13" or a defined name. Both the classic and the Excel 2010 form are read.
    /// </summary>
    private static List<string> ExamOptionsFor(WorkbookPart workbookPart, Worksheet worksheet, string column, int row)
    {
        foreach (var validation in worksheet.Descendants().Where(e => e.LocalName == "dataValidation"))
        {
            string sqref = validation.GetAttributes().FirstOrDefault(a => a.LocalName == "sqref").Value
                ?? validation.ChildElements.FirstOrDefault(c => c.LocalName == "sqref")?.InnerText
                ?? string.Empty;
            if (!Covers(sqref, column, row))
            {
                continue;
            }

            string formula = validation.ChildElements.FirstOrDefault(c => c.LocalName == "formula1")?.InnerText.Trim().TrimStart('=') ?? string.Empty;
            var options = ResolveList(workbookPart, formula, depth: 0);
            if (options.Count > 0)
            {
                return options;
            }
        }

        return [];
    }

    private static List<string> ResolveList(WorkbookPart workbookPart, string formula, int depth)
    {
        if (formula.Length == 0 || depth > 3)
        {
            return [];
        }

        if (formula.StartsWith('"'))
        {
            return formula.Trim('"').Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
        }

        // A defined name, e.g. "Untersuchung" → "Untersuchungsart!$B$1:$B$5".
        var named = workbookPart.Workbook?.DefinedNames?.Elements<DefinedName>()
            .FirstOrDefault(d => d.LocalSheetId is null && string.Equals(d.Name?.Value, formula, StringComparison.OrdinalIgnoreCase));
        if (named is not null)
        {
            return ResolveList(workbookPart, named.Text.Trim().TrimStart('='), depth + 1);
        }

        var m = Regex.Match(formula, @"^'?(?<sheet>[^'!]+)'?!\$?(?<c1>[A-Z]+)\$?(?<r1>\d+)(:\$?(?<c2>[A-Z]+)\$?(?<r2>\d+))?$");
        if (!m.Success)
        {
            return [];
        }

        var sheet = workbookPart.Workbook?.Sheets?.Elements<Sheet>().FirstOrDefault(s => s.Name?.Value == m.Groups["sheet"].Value);
        if (sheet?.Id?.Value is not { } id || workbookPart.GetPartById(id) is not WorksheetPart { Worksheet: { } listSheet })
        {
            return [];
        }

        string c1 = m.Groups["c1"].Value, c2 = m.Groups["c2"].Success ? m.Groups["c2"].Value : c1;
        int r1 = int.Parse(m.Groups["r1"].Value, CultureInfo.InvariantCulture);
        int r2 = m.Groups["r2"].Success ? int.Parse(m.Groups["r2"].Value, CultureInfo.InvariantCulture) : r1;
        int col1 = ColumnNumber(c1), col2 = ColumnNumber(c2);

        var strings = SharedStrings(workbookPart);
        return listSheet.Descendants<Cell>()
            .Select(c => (Cell: c, Ref: ParseReference(c.CellReference?.Value)))
            .Where(x => x.Ref is { } r && r.Row >= r1 && r.Row <= r2 && r.Column >= col1 && r.Column <= col2)
            .OrderBy(x => x.Ref!.Value.Row).ThenBy(x => x.Ref!.Value.Column)
            .Select(x => CellText(x.Cell, strings).Trim())
            .Where(s => s.Length > 0)
            .ToList();
    }

    private static bool Covers(string sqref, string column, int row)
    {
        int col = ColumnNumber(column);
        foreach (var range in sqref.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = range.Split(':');
            var a = ParseReference(parts[0]);
            var b = parts.Length > 1 ? ParseReference(parts[1]) : a;
            if (a is { } from && b is { } to && col >= from.Column && col <= to.Column && row >= from.Row && row <= to.Row)
            {
                return true;
            }
        }

        return false;
    }

    // ------------------------------------------------------------------ cell helpers

    internal static IReadOnlyList<string> SharedStrings(WorkbookPart workbookPart) =>
        workbookPart.SharedStringTablePart?.SharedStringTable?.Elements<SharedStringItem>().Select(i => i.InnerText).ToList() ?? [];

    internal static string CellText(Cell cell, IReadOnlyList<string> strings)
    {
        if (cell.DataType?.Value == CellValues.InlineString)
        {
            return cell.InlineString?.InnerText ?? string.Empty;
        }

        string raw = cell.CellValue?.Text ?? string.Empty;
        if (cell.DataType?.Value == CellValues.SharedString)
        {
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) && i >= 0 && i < strings.Count ? strings[i] : string.Empty;
        }

        return raw;
    }

    /// <summary>A date cell holds a serial number; a typed text date is parsed; anything else is compared as text.</summary>
    private static string CellDateKey(Cell cell, IReadOnlyList<string> strings)
    {
        string text = CellText(cell, strings);
        bool isNumber = cell.DataType is null || cell.DataType.Value == CellValues.Number;
        if (isNumber && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double serial) && serial is > 0 and < 2958466)
        {
            return ListKeys.Date(DateOnly.FromDateTime(DateTime.FromOADate(serial)), null);
        }

        return ListKeys.Date(null, text);
    }

    internal static Cell? FindCell(Row row, string column) =>
        row.Elements<Cell>().FirstOrDefault(c => string.Equals(ColumnLetters(c.CellReference?.Value), column, StringComparison.Ordinal));

    internal static string ColumnLetters(string? reference) =>
        reference is null ? string.Empty : new string(reference.TakeWhile(char.IsLetter).ToArray()).ToUpperInvariant();

    internal static int ColumnNumber(string letters) =>
        letters.ToUpperInvariant().Aggregate(0, (n, ch) => (n * 26) + (ch - 'A' + 1));

    private static (int Column, int Row)? ParseReference(string? reference)
    {
        var m = Regex.Match(reference ?? string.Empty, @"^\$?([A-Za-z]+)\$?(\d+)$");
        return m.Success ? (ColumnNumber(m.Groups[1].Value), int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)) : null;
    }
}

/// <summary>A problem with the Untersuchungsliste itself. The message is a fixed German text that may be shown as is.</summary>
public sealed class ListException(string message) : Exception(message);

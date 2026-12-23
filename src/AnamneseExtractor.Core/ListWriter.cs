using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace AnamneseExtractor.Core;

/// <summary>Where one form goes: a new person's white row (all values) or a grey row (examination only).</summary>
public sealed record ListPlacement(PatientRecord Record, int Row, bool IsWhiteRow, string? Exam);

/// <summary>What a run would enter, and what it skips or warns about. Built without touching the file.</summary>
public sealed class ListPlan
{
    public required string ListPath { get; init; }
    public required ListLayout Layout { get; init; }
    public List<ListPlacement> Placements { get; } = [];

    /// <summary>File name → reason, for every form that is not entered.</summary>
    public List<(string File, string Message)> Skipped { get; } = [];

    public List<string> Warnings { get; } = [];

    public int NewPersons => Placements.Count(p => p.IsWhiteRow);
}

/// <summary>Decides where each form goes in the list (pure: no file access).</summary>
public static class ListPlanner
{
    public static ListPlan Plan(string listPath, ListLayout layout, IEnumerable<PatientRecord> records, FormRegistry registry)
    {
        var plan = new ListPlan { ListPath = listPath, Layout = layout };
        var blocks = layout.Blocks.Select(b => b.Clone()).ToList();

        foreach (var record in records)
        {
            if (!record.HasName)
            {
                plan.Skipped.Add((record.SourceFile, ErrorMessages.NoName));
                continue;
            }

            // Collected separately: only a form that is actually entered gets its warning about the examination.
            var examWarnings = new List<string>();
            string? exam = ExamText(record, layout.ExamOptions, registry, examWarnings);
            string person = ListKeys.Person(record);
            string date = ListKeys.Date(record.ExamDate, record.ExamDateText);
            var own = blocks.Where(b => b.PersonKey == person).ToList();

            // Rule 6: same person, same examination, same date → already entered (also within this batch).
            // A grey row from the file doesn't show its form's date (null), so any date matches it: entering the
            // form twice is worse than asking the user to add a genuine second one by hand.
            if (exam is not null && own.Any(b => b.Exams.Any(e =>
                    ListKeys.Text(e.Exam) == ListKeys.Text(exam) && (e.DateKey is null || e.DateKey == date))))
            {
                plan.Skipped.Add((record.SourceFile, ErrorMessages.AlreadyEntered));
                continue;
            }

            // Rule 1/2: a further form of a known person goes into the next free grey row of one of their blocks.
            var withRoom = own.FirstOrDefault(b => b.FreeGreyRow is not null);
            if (withRoom is not null)
            {
                int row = withRoom.FreeGreyRow!.Value;
                withRoom.UsedGreyRows.Add(row);
                withRoom.Exams.Add(new ListExam(row, exam ?? string.Empty, date.Length > 0 ? date : withRoom.DateKey));
                plan.Placements.Add(new ListPlacement(record, row, IsWhiteRow: false, exam));
                plan.Warnings.AddRange(examWarnings);
                if (exam is null)
                {
                    plan.Warnings.Add(ErrorMessages.ExamUnknown(record.SourceFile, row));
                }

                // Rule 8: a grey row shows the white row's date (formula), so a different date is only reported.
                if (date.Length > 0 && withRoom.DateKey.Length > 0 && date != withRoom.DateKey)
                {
                    plan.Warnings.Add(ErrorMessages.DateDiffers(record.SourceFile));
                }

                continue;
            }

            // New person, or all grey rows of the person are taken: first free white row.
            var free = blocks.FirstOrDefault(b => b.IsFree);
            if (free is null)
            {
                plan.Skipped.Add((record.SourceFile, ErrorMessages.ListFull)); // Rule 7
                continue;
            }

            free.PersonKey = person;
            free.DateKey = date;
            free.Exams.Add(new ListExam(free.WhiteRow, exam ?? string.Empty, date));
            plan.Placements.Add(new ListPlacement(record, free.WhiteRow, IsWhiteRow: true, exam));
            plan.Warnings.AddRange(examWarnings);
            if (exam is null)
            {
                plan.Warnings.Add(ErrorMessages.ExamUnknown(record.SourceFile, free.WhiteRow));
            }

            AddValueWarnings(record, layout, plan.Warnings);
        }

        return plan;
    }

    /// <summary>
    /// The dropdown entry for the record's form (rule 3): the entry that contains the form's match text, e.g. "G20" in
    /// "Lärm (G20)". Not in the dropdown → the form id, with a warning. Unknown form → null, with a warning.
    /// </summary>
    private static string? ExamText(PatientRecord record, IReadOnlyList<string> options, FormRegistry registry, List<string> warnings)
    {
        if (record.FormId is null)
        {
            return null; // Reported with the row once the form is placed.
        }

        string match = ListKeys.Compact(registry.ListMatchFor(record.FormId));
        var option = options.FirstOrDefault(o => ListKeys.Compact(o).Contains(match, StringComparison.Ordinal));
        if (option is not null)
        {
            return option;
        }

        warnings.Add(ErrorMessages.ExamNotInList(record.SourceFile, record.FormId));
        return record.FormId;
    }

    private static void AddValueWarnings(PatientRecord record, ListLayout layout, List<string> warnings)
    {
        if (layout.Columns.ContainsKey(ListColumn.Geschlecht) && PatientRecord.NormalizeGender(record.Geschlecht) is null)
        {
            warnings.Add(ErrorMessages.GenderUnclear(record.SourceFile));
        }

        if (record.BirthDate is null && record.BirthDateText.Length > 0 && layout.Columns.ContainsKey(ListColumn.Geburtsdatum))
        {
            warnings.Add(ErrorMessages.DateUnreadable(record.SourceFile, "Geburtsdatum"));
        }

        if (record.ExamDate is null && record.ExamDateText.Length > 0 && layout.Columns.ContainsKey(ListColumn.Untersuchungsdatum))
        {
            warnings.Add(ErrorMessages.DateUnreadable(record.SourceFile, "Untersuchungsdatum"));
        }
    }
}

/// <summary>
/// Writes a <see cref="ListPlan"/> into the list. Only the planned cells of the "Untersuchungsliste" sheet change
/// (plus the workbook's "recalculate on open" flag); VBA, buttons, drawings and all other sheets stay as they are.
/// A backup copy is made first, and the list is written as a copy that then replaces the original.
/// </summary>
public static class ListWriter
{
    public const string Participated = "teilgenommen";

    /// <summary>Throws <see cref="ListException"/> when the list is open in another program (e.g. Excel).</summary>
    public static void EnsureNotLocked(string listPath)
    {
        try
        {
            using var _ = File.Open(listPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        catch (FileNotFoundException)
        {
            throw new ListException(ErrorMessages.ListMissing);
        }
        catch (DirectoryNotFoundException)
        {
            throw new ListException(ErrorMessages.ListMissing);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ListException(ErrorMessages.ListLocked);
        }
    }

    /// <summary>Writes the plan and returns the path of the backup copy. Throws <see cref="ListException"/> on failure.</summary>
    public static string Write(ListPlan plan, DateTime now)
    {
        string list = plan.ListPath;
        EnsureNotLocked(list);

        string folder = Path.GetDirectoryName(Path.GetFullPath(list))!;
        string name = Path.GetFileNameWithoutExtension(list);
        string extension = Path.GetExtension(list);
        string backup = FileNaming.UniquePath(folder, FileNaming.Sanitize($"{name} - Backup {now:yyyyMMdd-HHmmss}"), extension);
        string temp = Path.Combine(folder, $"~{Guid.NewGuid():N}{extension}");

        try
        {
            File.Copy(list, backup);
            File.Copy(list, temp);
            using (var doc = SpreadsheetDocument.Open(temp, isEditable: true))
            {
                Apply(doc, plan);
            }

            File.Move(temp, list, overwrite: true);
            return backup;
        }
        catch (ListException)
        {
            throw;
        }
        catch (Exception)
        {
            throw new ListException(ErrorMessages.ListWriteFailed);
        }
        finally
        {
            try
            {
                File.Delete(temp);
            }
            catch (Exception)
            {
                // A left-over temporary copy is harmless.
            }
        }
    }

    /// <summary>Enters the planned values into an open (editable) list.</summary>
    internal static void Apply(SpreadsheetDocument doc, ListPlan plan)
    {
        var workbookPart = doc.WorkbookPart ?? throw new ListException(ErrorMessages.NotAList);
        var (_, worksheet) = ListLayout.FindSheet(workbookPart) ?? throw new ListException(ErrorMessages.NotAList);
        var sheetData = worksheet.GetFirstChild<SheetData>()!;
        var columns = plan.Layout.Columns;

        foreach (var p in plan.Placements)
        {
            var row = GetRow(sheetData, p.Row);
            if (p.IsWhiteRow)
            {
                var r = p.Record;
                SetText(row, columns, ListColumn.Name, r.Name);
                SetText(row, columns, ListColumn.Vorname, r.Vorname);
                SetText(row, columns, ListColumn.Geschlecht, PatientRecord.NormalizeGender(r.Geschlecht) ?? r.Geschlecht);
                SetDate(row, columns, ListColumn.Geburtsdatum, r.BirthDate, r.BirthDateText);
                SetText(row, columns, ListColumn.Taetigkeit, r.Taetigkeit);
                SetDate(row, columns, ListColumn.Untersuchungsdatum, r.ExamDate, r.ExamDateText);
                SetText(row, columns, ListColumn.Teilnahme, Participated);
            }

            SetText(row, columns, ListColumn.Untersuchung, p.Exam ?? string.Empty);
        }

        // The grey rows copy the white row by formula; make Excel recalculate them when the list is opened.
        var workbook = workbookPart.Workbook ?? throw new ListException(ErrorMessages.NotAList);
        var calc = workbook.CalculationProperties;
        if (calc is null)
        {
            calc = new CalculationProperties { CalculationId = 191029U };
            workbook.InsertAfter(calc, (OpenXmlElement?)workbook.DefinedNames ?? workbook.Sheets);
        }

        calc.FullCalculationOnLoad = true;
        workbook.Save();
        worksheet.Save();
    }

    // ------------------------------------------------------------------ cells

    private static Row GetRow(SheetData sheetData, int index)
    {
        var row = sheetData.Elements<Row>().FirstOrDefault(r => r.RowIndex?.Value == (uint)index);
        if (row is not null)
        {
            return row;
        }

        row = new Row { RowIndex = (uint)index };
        var after = sheetData.Elements<Row>().LastOrDefault(r => r.RowIndex?.Value < (uint)index);
        if (after is null)
        {
            sheetData.PrependChild(row);
        }
        else
        {
            sheetData.InsertAfter(row, after);
        }

        return row;
    }

    private static Cell? GetCell(Row row, IReadOnlyDictionary<ListColumn, string> columns, ListColumn column)
    {
        if (!columns.TryGetValue(column, out var letters))
        {
            return null; // This version of the list has no such column.
        }

        var cell = ListLayout.FindCell(row, letters);
        if (cell is not null)
        {
            // Never overwrite a formula: those cells belong to the list's own logic.
            return cell.CellFormula is null ? cell : null;
        }

        cell = new Cell { CellReference = $"{letters}{row.RowIndex!.Value}" };
        int number = ListLayout.ColumnNumber(letters);
        var after = row.Elements<Cell>().LastOrDefault(c => ListLayout.ColumnNumber(ListLayout.ColumnLetters(c.CellReference?.Value)) < number);
        if (after is null)
        {
            row.PrependChild(cell);
        }
        else
        {
            row.InsertAfter(cell, after);
        }

        return cell;
    }

    private static void SetText(Row row, IReadOnlyDictionary<ListColumn, string> columns, ListColumn column, string text)
    {
        if (GetCell(row, columns, column) is not { } cell)
        {
            return;
        }

        cell.CellValue?.Remove();
        cell.InlineString?.Remove();
        if (text.Length == 0)
        {
            cell.DataType = null;
            return;
        }

        // Inline text: only this cell changes; the shared string table of the workbook stays untouched.
        cell.DataType = CellValues.InlineString;
        cell.AppendChild(new InlineString(new Text(text) { Space = SpaceProcessingModeValues.Preserve }));
    }

    /// <summary>A real date (serial number, the cell keeps its date format); unreadable text is written as text.</summary>
    private static void SetDate(Row row, IReadOnlyDictionary<ListColumn, string> columns, ListColumn column, DateOnly? date, string text)
    {
        if (date is null)
        {
            SetText(row, columns, column, text);
            return;
        }

        if (GetCell(row, columns, column) is not { } cell)
        {
            return;
        }

        cell.InlineString?.Remove();
        cell.CellValue?.Remove();
        cell.DataType = null;
        double serial = date.Value.ToDateTime(TimeOnly.MinValue).ToOADate();
        cell.AppendChild(new CellValue(serial.ToString(CultureInfo.InvariantCulture)));
    }
}

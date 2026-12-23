using ClosedXML.Excel;

namespace AnamneseExtractor.Core;

/// <summary>Writes one form group: labels in column A, one column per file.</summary>
public static class ExcelWriter
{
    public const double MaxLabelColumnWidth = 45;
    public const double MaxDataColumnWidth = 30;
    public const double MinDataColumnWidth = 12;

    public const string FileRowLabel = "Datei";
    public const string ImageRowLabel = "Bild der Zeichnungen";

    /// <summary>Row order: first file's reading order; fields only some files have are slotted in after their predecessor.</summary>
    public static List<string> MergeLabels(IEnumerable<ExtractedForm> forms)
    {
        var order = new List<string>();
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var form in forms)
        {
            string? previous = null;
            foreach (var label in form.Fields.Select(f => f.Label))
            {
                if (known.Add(label))
                {
                    int at = previous is null ? 0 : order.FindIndex(l => string.Equals(l, previous, StringComparison.OrdinalIgnoreCase)) + 1;
                    order.Insert(at, label);
                }

                previous = label;
            }
        }

        return order;
    }

    /// <summary>Labels that appear in some but not all files (a sign of different form versions).</summary>
    public static List<string> LabelsNotInAllFiles(IReadOnlyList<ExtractedForm> forms)
    {
        var all = MergeLabels(forms);
        return all.Where(l => forms.Any(f => f.GetValue(l) is null)).ToList();
    }

    /// <summary>Excel's limit for the text in one cell.</summary>
    public const int MaxCellLength = 32767;

    /// <param name="imageNames">PNG file name per source file, for forms that have drawings.</param>
    /// <returns>Names of the source files with a value too long for an Excel cell; those values were shortened.</returns>
    public static IReadOnlyList<string> Write(string path, string sheetName, IReadOnlyList<ExtractedForm> forms, IReadOnlyDictionary<ExtractedForm, string>? imageNames = null)
    {
        var truncated = new List<string>();
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(SheetName(sheetName));

        var labels = MergeLabels(forms);
        bool withImages = imageNames is { Count: > 0 };

        int row = 1;
        ws.Cell(row, 1).Value = FileRowLabel;
        for (int c = 0; c < forms.Count; c++)
        {
            ws.Cell(row, c + 2).Value = forms[c].FileName;
        }

        ws.Row(row).Style.Font.Bold = true;

        if (withImages)
        {
            row++;
            ws.Cell(row, 1).Value = ImageRowLabel;
            for (int c = 0; c < forms.Count; c++)
            {
                if (imageNames!.TryGetValue(forms[c], out var png))
                {
                    ws.Cell(row, c + 2).Value = png;
                }
            }
        }

        foreach (var label in labels)
        {
            row++;
            ws.Cell(row, 1).Value = FitCell(label);
            for (int c = 0; c < forms.Count; c++)
            {
                // Always text: keeps entries like "08.12.2026" or "120/80" exactly as typed.
                string value = forms[c].GetValue(label) ?? string.Empty;
                if (value.Length > MaxCellLength && !truncated.Contains(forms[c].FileName))
                {
                    truncated.Add(forms[c].FileName);
                }

                ws.Cell(row, c + 2).Value = FitCell(value);
            }
        }

        var used = ws.Range(1, 1, row, forms.Count + 1);
        used.Style.Alignment.WrapText = true;
        used.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
        used.Style.NumberFormat.Format = "@";
        ws.Column(1).Style.Font.Bold = true;
        ws.SheetView.Freeze(1, 1);

        ws.Column(1).Width = ColumnWidth(ws.Column(1).CellsUsed().Select(c => c.GetString()), MinDataColumnWidth, MaxLabelColumnWidth);
        for (int c = 0; c < forms.Count; c++)
        {
            var col = ws.Column(c + 2);
            col.Width = ColumnWidth(col.CellsUsed().Select(x => x.GetString()), MinDataColumnWidth, MaxDataColumnWidth);
        }

        wb.SaveAs(path);
        return truncated;
    }

    /// <summary>Cuts text to what one cell holds, without splitting a character that needs two UTF-16 units.</summary>
    private static string FitCell(string text)
    {
        if (text.Length <= MaxCellLength)
        {
            return text;
        }

        int cut = char.IsHighSurrogate(text[MaxCellLength - 1]) ? MaxCellLength - 1 : MaxCellLength;
        return text[..cut];
    }

    private static double ColumnWidth(IEnumerable<string> texts, double min, double max)
    {
        int longest = texts.SelectMany(t => t.Split('\n')).Select(l => l.Length).DefaultIfEmpty(0).Max();
        return Math.Clamp(longest + 2, min, max);
    }

    private static string SheetName(string name)
    {
        const int MaxLength = 31;
        var invalid = new[] { '[', ']', ':', '*', '?', '/', '\\' };
        string s = new(name.Select(ch => invalid.Contains(ch) || char.IsControl(ch) ? '_' : ch).ToArray());
        s = s.Trim('\'', ' ');

        // Cut first (without splitting an emoji), then trim again: the cut may end on an apostrophe or blank.
        if (s.Length > MaxLength)
        {
            s = s[..(char.IsHighSurrogate(s[MaxLength - 1]) ? MaxLength - 1 : MaxLength)].Trim('\'', ' ');
        }

        if (s.Length == 0)
        {
            return "Ergebnisse";
        }

        // "History" is reserved by Excel.
        return s.Equals("History", StringComparison.OrdinalIgnoreCase) ? s + "_" : s;
    }
}

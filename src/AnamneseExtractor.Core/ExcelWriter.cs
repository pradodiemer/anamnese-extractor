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

    /// <param name="imageNames">PNG file name per source file, for forms that have drawings.</param>
    public static void Write(string path, string sheetName, IReadOnlyList<ExtractedForm> forms, IReadOnlyDictionary<ExtractedForm, string>? imageNames = null)
    {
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
            ws.Cell(row, 1).Value = label;
            for (int c = 0; c < forms.Count; c++)
            {
                // Always text: keeps entries like "08.12.2026" or "120/80" exactly as typed.
                ws.Cell(row, c + 2).Value = forms[c].GetValue(label) ?? string.Empty;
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
    }

    private static double ColumnWidth(IEnumerable<string> texts, double min, double max)
    {
        int longest = texts.SelectMany(t => t.Split('\n')).Select(l => l.Length).DefaultIfEmpty(0).Max();
        return Math.Clamp(longest + 2, min, max);
    }

    private static string SheetName(string name)
    {
        var invalid = new[] { '[', ']', ':', '*', '?', '/', '\\' };
        string s = new(name.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
        s = s.Trim('\'').Trim();
        if (s.Length > 31)
        {
            s = s[..31];
        }

        return s.Length == 0 ? "Ergebnisse" : s;
    }
}

using System.Globalization;
using System.Text;
using AnamneseExtractor.Core;

namespace AnamneseExtractor.Tests;

/// <summary>Builders for the failure-mode tests: hand-written PDFs and in-memory batch items.</summary>
internal static class FailureModeHelpers
{
    /// <summary>
    /// Writes a minimal PDF by hand. <paramref name="objects"/>[i] is the body of object i + 1; object 1 must be the catalog.
    /// Lets tests build files PDFsharp refuses to write (no pages, XFA-only, clashing field names).
    /// </summary>
    public static string RawPdf(string path, params string[] objects)
    {
        var sb = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();
        for (int i = 0; i < objects.Length; i++)
        {
            offsets.Add(Encoding.Latin1.GetByteCount(sb.ToString()));
            sb.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        int xref = Encoding.Latin1.GetByteCount(sb.ToString());
        sb.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (int o in offsets)
        {
            sb.Append(CultureInfo.InvariantCulture, $"{o:D10} 00000 n \n");
        }

        sb.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        File.WriteAllBytes(path, Encoding.Latin1.GetBytes(sb.ToString()));
        return path;
    }

    /// <summary>One page with the given text fields (field and widget merged), top to bottom. Names and values: ASCII only.</summary>
    public static string PdfWithTextFields(string path, params (string Name, string Value)[] fields)
    {
        // 1 catalog, 2 pages, 3 page, 4.. fields
        var refs = string.Join(" ", fields.Select((_, i) => $"{i + 4} 0 R"));
        var objects = new List<string>
        {
            $"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [{refs}] /NeedAppearances true >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Annots [{refs}] >>",
        };
        for (int i = 0; i < fields.Length; i++)
        {
            int top = 800 - i * 40;
            objects.Add(
                $"<< /Type /Annot /Subtype /Widget /FT /Tx /T ({fields[i].Name}) /V ({fields[i].Value}) " +
                $"/Rect [50 {top - 20} 250 {top}] /P 3 0 R /F 4 >>");
        }

        return RawPdf(path, [.. objects]);
    }

    public static BatchItem Item(string fileName, string? formId, params (string Label, string Value)[] fields)
    {
        var form = new ExtractedForm
        {
            FilePath = Path.Combine(Path.GetTempPath(), "anamnese-tests", "gibt-es-nicht", fileName),
            Fields = fields.Select((f, i) => new FieldValue(f.Label, f.Value, 1, 800 - i * 20, 50)).ToList(),
        };
        var id = formId is null
            ? new FormIdentification(null, IdentificationMethod.Unknown, "?TEST")
            : new FormIdentification(formId, IdentificationMethod.Filename, formId.ToUpperInvariant());
        return new BatchItem(form, id);
    }

    /// <summary>Every user-visible text a run produces (problems, warnings, exception messages).</summary>
    public static IEnumerable<string> Messages(RunResult result) =>
        result.Problems.SelectMany(p => new[] { p.File, p.Message }).Concat(result.Warnings);

    public static void AssertNoneContain(IEnumerable<string> messages, params string[] secrets)
    {
        foreach (var m in messages)
        {
            foreach (var s in secrets)
            {
                Assert.False(m.Contains(s, StringComparison.OrdinalIgnoreCase), $"Meldung enthält Formularinhalt „{s}“: {m}");
            }
        }
    }

    /// <summary>Progress sink that runs synchronously on the worker thread (unlike <see cref="Progress{T}"/>).</summary>
    public sealed class SyncProgress(Action<ProcessingProgress> onReport) : IProgress<ProcessingProgress>
    {
        public void Report(ProcessingProgress value) => onReport(value);
    }
}

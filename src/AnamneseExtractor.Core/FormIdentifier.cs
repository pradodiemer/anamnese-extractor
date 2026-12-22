using System.Text.RegularExpressions;

namespace AnamneseExtractor.Core;

public enum IdentificationMethod
{
    Filename,
    FieldSignature,
    Unknown,
}

/// <param name="FormId">"G 20", "Arbeiten im Freien", … or null when the form could not be identified.</param>
/// <param name="GroupKey">Files with the same key end up in the same Excel file.</param>
public sealed record FormIdentification(string? FormId, IdentificationMethod Method, string GroupKey)
{
    public bool IsKnown => FormId is not null;
}

/// <summary>Works out which form a file is: filename first, then its field names.</summary>
public sealed class FormIdentifier(FormRegistry registry)
{
    /// <summary>Share of a form's signature fields that must be present to count as a match.</summary>
    public const double SignatureThreshold = 0.75;

    // A "G" not preceded by a letter, then a 1–2 digit number, e.g. "G 20", "G20+", "Bogen_G37".
    private static readonly Regex GenericGNumber = new(@"(?<![A-Za-zÄÖÜäöüß])G\s*(\d{1,2})(?!\d)", RegexOptions.Compiled);

    public FormIdentification Identify(string filePath, IEnumerable<string> fieldLabels)
    {
        var labels = fieldLabels.ToList();
        string name = Path.GetFileNameWithoutExtension(filePath);

        // 1. A known form named in the filename.
        foreach (var def in registry.Forms)
        {
            if (def.FilenamePatterns.Any(p => Regex.IsMatch(name, p, RegexOptions.IgnoreCase)))
            {
                return Known(def.FormId, IdentificationMethod.Filename);
            }
        }

        // 2. A G number the registry doesn't know yet still identifies the form type.
        var m = GenericGNumber.Match(name);
        if (m.Success)
        {
            return Known($"G {int.Parse(m.Groups[1].Value)}", IdentificationMethod.Filename);
        }

        // 3. Recognise the form by its fields.
        var present = new HashSet<string>(labels.Select(Normalize));
        var best = registry.Forms
            .Where(d => d.SignatureFields.Count > 0)
            .Select(d => (def: d, score: d.SignatureFields.Count(s => present.Contains(Normalize(s))) / (double)d.SignatureFields.Count))
            .OrderByDescending(x => x.score)
            .FirstOrDefault();
        if (best.def is not null && best.score >= SignatureThreshold)
        {
            return Known(best.def.FormId, IdentificationMethod.FieldSignature);
        }

        // 4. Unknown: files with exactly the same fields are grouped together.
        string key = "?" + string.Join("|", present.Order(StringComparer.Ordinal)).GetHashCode(StringComparison.Ordinal).ToString("X8");
        return new FormIdentification(null, IdentificationMethod.Unknown, key);
    }

    private static FormIdentification Known(string formId, IdentificationMethod method) =>
        new(formId, method, formId.ToUpperInvariant());

    private static string Normalize(string s) => Regex.Replace(s.Trim(), @"\s+", " ").ToLowerInvariant();
}

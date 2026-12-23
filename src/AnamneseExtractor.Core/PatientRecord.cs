using System.Text.RegularExpressions;

namespace AnamneseExtractor.Core;

/// <summary>The values one form contributes to the Untersuchungsliste (one row).</summary>
public sealed record PatientRecord
{
    /// <summary>An Excel cell holds at most this many characters.</summary>
    public const int MaxCellLength = 32767;

    /// <summary>Source file name (no folder), used in messages instead of patient data.</summary>
    public required string SourceFile { get; init; }

    /// <summary>"G 20" etc.; null for a form that could not be identified.</summary>
    public string? FormId { get; init; }

    public string Name { get; init; } = string.Empty;
    public string Vorname { get; init; } = string.Empty;
    public string Geschlecht { get; init; } = string.Empty;
    public string Taetigkeit { get; init; } = string.Empty;

    /// <summary>The birth date as written in the form, and parsed if possible.</summary>
    public string BirthDateText { get; init; } = string.Empty;
    public DateOnly? BirthDate { get; init; }

    /// <summary>The examination date as written in the form, and parsed if possible.</summary>
    public string ExamDateText { get; init; } = string.Empty;
    public DateOnly? ExamDate { get; init; }

    public bool HasName => Name.Length > 0 || Vorname.Length > 0;

    /// <summary>Reads the list values from an extracted form. Values are trimmed and kept on one line.</summary>
    public static PatientRecord From(ExtractedForm form, string? formId, FormRegistry registry)
    {
        string Read(ListField field) =>
            registry.ListFieldsFor(formId, field)
                .Select(label => OneLine(form.GetValue(label)))
                .FirstOrDefault(v => v.Length > 0) ?? string.Empty;

        string birth = Read(ListField.Geburtsdatum);
        string exam = Read(ListField.Untersuchungsdatum);
        return new PatientRecord
        {
            SourceFile = form.FileName,
            FormId = formId,
            Name = Read(ListField.Name),
            Vorname = Read(ListField.Vorname),
            Geschlecht = Read(ListField.Geschlecht),
            Taetigkeit = Read(ListField.Taetigkeit),
            BirthDateText = birth,
            BirthDate = FileNaming.TryParseDate(birth, out var b) ? b : null,
            ExamDateText = exam,
            ExamDate = FileNaming.TryParseDate(exam, out var e) ? e : null,
        };
    }

    /// <summary>
    /// "m", "w" or "d" for the usual spellings (männlich, weiblich, divers, …); null for anything else that is not empty.
    /// Empty input gives an empty string.
    /// </summary>
    public static string? NormalizeGender(string text)
    {
        string t = text.Trim().TrimEnd('.').ToLowerInvariant();
        return t switch
        {
            "" => string.Empty,
            "m" or "männlich" or "maennlich" or "mann" or "male" => "m",
            "w" or "weiblich" or "frau" or "female" or "f" => "w",
            "d" or "divers" or "diverse" or "x" => "d",
            _ => null,
        };
    }

    /// <summary>
    /// Collapses all whitespace (also line breaks) to single spaces, drops characters Excel's XML cannot store
    /// (control characters pasted from Word, half surrogate pairs) and cuts to the Excel cell limit.
    /// </summary>
    internal static string OneLine(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var sb = new System.Text.StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                sb.Append(c).Append(value[++i]);
            }
            else if (char.IsSurrogate(c) || c is '\uFFFE' or '\uFFFF')
            {
                // Not storable; dropped.
            }
            else
            {
                sb.Append(char.IsControl(c) ? ' ' : c);
            }
        }

        string s = Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        if (s.Length > MaxCellLength)
        {
            int cut = char.IsHighSurrogate(s[MaxCellLength - 1]) ? MaxCellLength - 1 : MaxCellLength;
            s = s[..cut];
        }

        return s;
    }
}

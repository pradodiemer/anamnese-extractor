using System.Globalization;
using System.Text.RegularExpressions;

namespace AnamneseExtractor.Core;

public static class FileNaming
{
    private const int MaxBaseNameLength = 150;

    private static readonly Regex DatePattern = new(
        @"(?<dmy>\d{1,2}[./-]\d{1,2}[./-]\d{2,4})|(?<iso>\d{4}-\d{1,2}-\d{1,2})|(?<compact>(?<!\d)\d{8}(?!\d))",
        RegexOptions.Compiled);

    private static readonly string[] DmyFormats =
        ["d.M.yyyy", "d.M.yy", "d/M/yyyy", "d/M/yy", "d-M-yyyy", "d-M-yy"];

    public static string DefaultExcelBaseName(string formId, DateOnly date) =>
        Sanitize($"{date:yyyyMMdd} - Ergebnisse Anamnesebogen {formId}");

    /// <summary>"YYYYMMDD - Ergebnisse Anamnesebogen G XX - Nachname, Vorname".</summary>
    public static string ImageBaseName(string prefix, string patient) => Sanitize($"{prefix} - {patient}");

    /// <summary>"Nachname, Vorname"; whichever part exists; or the source file name when both are empty.</summary>
    public static string PatientName(ExtractedForm form)
    {
        string last = FirstValue(form, FormRegistry.LastNameFields);
        string first = FirstValue(form, FormRegistry.FirstNameFields);
        if (last.Length > 0 && first.Length > 0)
        {
            return $"{last}, {first}";
        }

        string either = last.Length > 0 ? last : first;
        return either.Length > 0 ? either : Path.GetFileNameWithoutExtension(form.FileName);
    }

    /// <summary>The examination date written in the form, if one can be read.</summary>
    public static DateOnly? ExamDate(ExtractedForm form, IEnumerable<string> dateFields)
    {
        foreach (var label in dateFields)
        {
            if (form.GetValue(label) is { Length: > 0 } text && TryParseDate(text, out var date))
            {
                return date;
            }
        }

        return null;
    }

    /// <summary>Most recent examination date of the group, or today if none could be read.</summary>
    public static DateOnly GroupDate(IEnumerable<ExtractedForm> forms, IEnumerable<string> dateFields, DateOnly today)
    {
        var fields = dateFields.ToList();
        var dates = forms.Select(f => ExamDate(f, fields)).Where(d => d is not null).Select(d => d!.Value).ToList();
        return dates.Count > 0 ? dates.Max() : today;
    }

    public static bool TryParseDate(string text, out DateOnly date)
    {
        date = default;
        var m = DatePattern.Match(text);
        if (!m.Success)
        {
            return false;
        }

        var de = CultureInfo.GetCultureInfo("de-DE");
        if (m.Groups["dmy"].Success)
        {
            if (!DateOnly.TryParseExact(m.Value, DmyFormats, de, DateTimeStyles.None, out date))
            {
                return false;
            }
        }
        else if (m.Groups["iso"].Success)
        {
            if (!DateOnly.TryParseExact(m.Value, "yyyy-M-d", de, DateTimeStyles.None, out date))
            {
                return false;
            }
        }
        else if (!DateOnly.TryParseExact(m.Value, "ddMMyyyy", de, DateTimeStyles.None, out date))
        {
            return false;
        }

        return date.Year is >= 1900 and <= 2200;
    }

    /// <summary>Makes text safe for a Windows file name.</summary>
    public static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Select(c => invalid.Contains(c) || char.IsControl(c) ? '_' : c).ToArray();
        string s = Regex.Replace(new string(chars), @"\s+", " ").Trim().TrimEnd('.', ' ');
        if (s.Length > MaxBaseNameLength)
        {
            s = s[..MaxBaseNameLength].TrimEnd('.', ' ');
        }

        return s.Length == 0 ? "Ergebnisse" : s;
    }

    /// <summary>Returns a path that doesn't exist yet: "name.ext", else "name (01).ext", "name (02).ext", …</summary>
    public static string UniquePath(string folder, string baseName, string extension, ISet<string>? reserved = null)
    {
        bool Taken(string p) => File.Exists(p) || (reserved?.Contains(p) ?? false);

        string candidate = Path.Combine(folder, baseName + extension);
        for (int n = 1; Taken(candidate); n++)
        {
            candidate = Path.Combine(folder, $"{baseName} ({n:00}){extension}");
        }

        reserved?.Add(candidate);
        return candidate;
    }

    private static string FirstValue(ExtractedForm form, IEnumerable<string> labels) =>
        labels.Select(l => form.GetValue(l)?.Trim()).FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? string.Empty;
}

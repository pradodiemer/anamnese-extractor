using System.Text.Json;
using System.Text.RegularExpressions;

namespace AnamneseExtractor.Core;

public sealed class FormDefinition
{
    public required string FormId { get; init; }
    public string DisplayName { get; init; } = string.Empty;
    public List<string> FilenamePatterns { get; init; } = [];
    public List<string> SignatureFields { get; init; } = [];

    /// <summary>Field labels holding the examination date, in order of preference.</summary>
    public List<string> DateFields { get; init; } = [];

    /// <summary>
    /// Extra field labels per list value, tried before the shared defaults, e.g. { "Taetigkeit": ["Beruf"] }.
    /// Keys are the names of <see cref="ListField"/>.
    /// </summary>
    public Dictionary<string, List<string>> ListFields { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Text that identifies this examination in the list's "durchgeführte Untersuchung" dropdown, e.g. "G20" or
    /// "Arbeiten im Freien". Compared without spaces and case. Default: the form id without spaces.
    /// </summary>
    public string? ListMatch { get; init; }
}

/// <summary>The values a form contributes to the Untersuchungsliste.</summary>
public enum ListField
{
    Name,
    Vorname,
    Geschlecht,
    Geburtsdatum,
    Taetigkeit,
    Untersuchungsdatum,
}

/// <summary>The known forms, loaded from the embedded forms.json.</summary>
public sealed class FormRegistry
{
    public static readonly string[] DefaultDateFields = ["Datum der Untersuchung", "Untersuchungsdatum", "Datum"];
    public static readonly string[] LastNameFields = ["Name", "Nachname", "Familienname"];
    public static readonly string[] FirstNameFields = ["Vorname"];
    public static readonly string[] GenderFields = ["Geschlecht"];
    public static readonly string[] BirthDateFields = ["Geburtsdatum", "Geb.-Datum", "Geboren am"];
    public static readonly string[] JobFields = ["Ausgeübte Tätigkeit", "Tätigkeit", "Ausgeübte Tätigkeit aktuell"];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public IReadOnlyList<FormDefinition> Forms { get; }

    public FormRegistry(IReadOnlyList<FormDefinition> forms)
    {
        Forms = forms;
        foreach (var f in forms)
        {
            // Fail early on a broken pattern rather than in the middle of a run.
            foreach (var p in f.FilenamePatterns)
            {
                _ = new Regex(p);
            }
        }
    }

    public static FormRegistry LoadEmbedded()
    {
        using var stream = typeof(FormRegistry).Assembly.GetManifestResourceStream("forms.json")
            ?? throw new InvalidOperationException("forms.json fehlt in der Anwendung.");
        return Load(stream);
    }

    public static FormRegistry Load(Stream json)
    {
        var forms = JsonSerializer.Deserialize<List<FormDefinition>>(json, JsonOptions)
            ?? throw new InvalidOperationException("forms.json ist leer.");
        return new FormRegistry(forms);
    }

    public FormDefinition? Find(string formId) =>
        Forms.FirstOrDefault(f => string.Equals(f.FormId, formId, StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<string> DateFieldsFor(string? formId)
    {
        var def = formId is null ? null : Find(formId);
        return def is { DateFields.Count: > 0 } ? [.. def.DateFields, .. DefaultDateFields] : DefaultDateFields;
    }

    /// <summary>Field labels to read <paramref name="field"/> from, in order of preference: form-specific first, then the defaults.</summary>
    public IReadOnlyList<string> ListFieldsFor(string? formId, ListField field)
    {
        IReadOnlyList<string> defaults = field switch
        {
            ListField.Name => LastNameFields,
            ListField.Vorname => FirstNameFields,
            ListField.Geschlecht => GenderFields,
            ListField.Geburtsdatum => BirthDateFields,
            ListField.Taetigkeit => JobFields,
            _ => DateFieldsFor(formId),
        };

        var def = formId is null ? null : Find(formId);
        return def is not null && def.ListFields.TryGetValue(field.ToString(), out var extra) && extra.Count > 0
            ? [.. extra, .. defaults]
            : defaults;
    }

    /// <summary>The text to look for in the list's examination dropdown, e.g. "G20".</summary>
    public string ListMatchFor(string formId) =>
        Find(formId)?.ListMatch is { Length: > 0 } match ? match : formId.Replace(" ", string.Empty, StringComparison.Ordinal);
}

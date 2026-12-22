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
}

/// <summary>The known forms, loaded from the embedded forms.json.</summary>
public sealed class FormRegistry
{
    public static readonly string[] DefaultDateFields = ["Datum der Untersuchung", "Untersuchungsdatum", "Datum"];
    public static readonly string[] LastNameFields = ["Name", "Nachname", "Familienname"];
    public static readonly string[] FirstNameFields = ["Vorname"];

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
}

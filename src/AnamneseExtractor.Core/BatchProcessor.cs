namespace AnamneseExtractor.Core;

/// <summary>One dropped file after it has been read and identified.</summary>
public sealed record BatchItem(ExtractedForm Form, FormIdentification? Identification)
{
    public string FilePath => Form.FilePath;
    public string FileName => Form.FileName;
}

public sealed record ProcessingProgress(int Done, int Total, string CurrentFile);

public sealed class RunResult
{
    /// <summary>The list that was filled (empty if nothing was entered).</summary>
    public string ListPath { get; init; } = string.Empty;

    /// <summary>The backup copy made before writing; null if nothing was written.</summary>
    public string? BackupPath { get; init; }

    /// <summary>File name → readable reason, for every file that was not entered.</summary>
    public List<(string File, string Message)> Problems { get; } = [];

    public List<string> Warnings { get; } = [];

    /// <summary>Forms entered into the list.</summary>
    public int EnteredCount { get; init; }

    /// <summary>New people (white rows) among them.</summary>
    public int NewPersons { get; init; }
}

public sealed class BatchProcessor(FormRegistry registry, Func<DateTime>? now = null)
{
    private readonly FormIdentifier identifier = new(registry);
    private readonly Func<DateTime> now = now ?? (() => DateTime.Now);

    public FormRegistry Registry => registry;

    /// <summary>Reads and identifies one file. Never throws: problems are recorded on the item.</summary>
    public BatchItem Analyze(string path)
    {
        try
        {
            var form = FieldExtractor.Extract(path);
            var id = form.Succeeded ? identifier.Identify(path, form.Fields.Select(f => f.Label)) : null;
            return new BatchItem(form, id);
        }
        catch (Exception)
        {
            return new BatchItem(new ExtractedForm { FilePath = path, Error = ExtractionErrorKind.Unexpected }, null);
        }
    }

    /// <summary>The list values of a readable file.</summary>
    public PatientRecord Record(BatchItem item) => PatientRecord.From(item.Form, item.Identification?.FormId, registry);

    /// <summary>
    /// Plans where each readable file goes in the list, without changing it. Unreadable files are listed as skipped.
    /// Throws <see cref="ListException"/> (German message) if the list is missing, open in Excel or not a list.
    /// </summary>
    public ListPlan Prepare(IReadOnlyList<BatchItem> items, string listPath)
    {
        if (string.IsNullOrWhiteSpace(listPath))
        {
            throw new ListException(ErrorMessages.NoList);
        }

        if (!File.Exists(listPath))
        {
            throw new ListException(ErrorMessages.ListMissing);
        }

        ListWriter.EnsureNotLocked(listPath);
        var layout = ListLayout.Read(listPath);

        var readable = items.Where(i => i.Form.Succeeded).Select(Record);
        var plan = ListPlanner.Plan(listPath, layout, readable, registry);
        plan.Skipped.InsertRange(0, items
            .Where(i => !i.Form.Succeeded)
            .Select(i => (i.FileName, ErrorMessages.For(i.Form.Error ?? ExtractionErrorKind.Unexpected))));
        return plan;
    }

    /// <summary>
    /// Enters every readable file into the list at <paramref name="listPath"/> (after a backup copy).
    /// Files that can't be entered are reported, never thrown. Throws <see cref="ListException"/> for problems with
    /// the list itself; then the list is unchanged.
    /// </summary>
    public RunResult Run(
        IReadOnlyList<BatchItem> items,
        string listPath,
        IProgress<ProcessingProgress>? progress = null,
        CancellationToken cancellation = default)
    {
        progress?.Report(new ProcessingProgress(0, 1, Path.GetFileName(listPath)));
        var plan = Prepare(items, listPath);
        cancellation.ThrowIfCancellationRequested();

        string? backup = plan.Placements.Count > 0 ? ListWriter.Write(plan, now()) : null;

        var result = new RunResult
        {
            ListPath = listPath,
            BackupPath = backup,
            EnteredCount = plan.Placements.Count,
            NewPersons = plan.NewPersons,
        };
        result.Problems.AddRange(plan.Skipped);
        result.Warnings.AddRange(plan.Warnings);
        progress?.Report(new ProcessingProgress(1, 1, string.Empty));
        return result;
    }
}

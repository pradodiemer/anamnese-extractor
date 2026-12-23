namespace AnamneseExtractor.Core;

/// <summary>One dropped file after it has been read and identified.</summary>
public sealed record BatchItem(ExtractedForm Form, FormIdentification? Identification)
{
    public string FilePath => Form.FilePath;
    public string FileName => Form.FileName;
}

/// <summary>Files that go into the same Excel file.</summary>
public sealed class FormGroup
{
    public required string Key { get; init; }

    /// <summary>"G 20" etc.; null for a form that could not be identified.</summary>
    public string? FormId { get; init; }

    public required IReadOnlyList<BatchItem> Items { get; init; }

    /// <summary>Pre-filled name, or empty for unknown forms (the user must type one).</summary>
    public required string DefaultName { get; init; }

    public bool IsKnown => FormId is not null;

    /// <summary>Text for lists and dialogs, e.g. "G 20 (3 Dateien)".</summary>
    public string Caption(int unknownIndex = 0) =>
        $"{(IsKnown ? FormId : unknownIndex > 0 ? $"Unbekanntes Formular {unknownIndex}" : "Unbekanntes Formular")} " +
        $"({Items.Count} {(Items.Count == 1 ? "Datei" : "Dateien")})";
}

public sealed record ProcessingProgress(int Done, int Total, string CurrentFile);

public sealed class RunResult
{
    public List<string> WrittenFiles { get; } = [];

    /// <summary>File name → readable reason, for every file that could not (fully) be processed.</summary>
    public List<(string File, string Message)> Problems { get; } = [];

    public List<string> Warnings { get; } = [];

    public int ProcessedCount { get; set; }
}

public sealed class BatchProcessor(FormRegistry registry, Func<DateOnly>? today = null)
{
    private readonly FormIdentifier identifier = new(registry);
    private readonly Func<DateOnly> today = today ?? (() => DateOnly.FromDateTime(DateTime.Now));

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

    /// <summary>Groups readable files by form, in the order they were added.</summary>
    public List<FormGroup> Group(IEnumerable<BatchItem> items)
    {
        return items
            .Where(i => i.Form.Succeeded && i.Identification is not null)
            .GroupBy(i => i.Identification!.GroupKey)
            .Select(g =>
            {
                var list = g.ToList();
                string? formId = list[0].Identification!.FormId;
                string name = formId is null
                    ? string.Empty
                    : FileNaming.DefaultExcelBaseName(formId, FileNaming.GroupDate(list.Select(i => i.Form), registry.DateFieldsFor(formId), today()));
                return new FormGroup { Key = g.Key, FormId = formId, Items = list, DefaultName = name };
            })
            .ToList();
    }

    /// <summary>
    /// Writes one Excel file per group (and a PNG per patient for forms with drawings).
    /// <paramref name="names"/> maps group key → chosen file name without extension.
    /// <paramref name="failedItems"/> are files that could not be read; they are only reported.
    /// </summary>
    public RunResult Run(
        IReadOnlyList<FormGroup> groups,
        IReadOnlyDictionary<string, string> names,
        string targetFolder,
        IEnumerable<BatchItem> failedItems,
        IProgress<ProcessingProgress>? progress = null,
        CancellationToken cancellation = default)
    {
        if (string.IsNullOrWhiteSpace(targetFolder))
        {
            throw new InvalidOperationException(ErrorMessages.NoTargetFolder);
        }

        if (!Directory.Exists(targetFolder))
        {
            throw new InvalidOperationException(ErrorMessages.TargetFolderMissing);
        }

        // Check every name before writing anything, so a retry doesn't write the known groups a second time as " (01)".
        if (groups.Any(g => !g.IsKnown && string.IsNullOrWhiteSpace(names.GetValueOrDefault(g.Key))))
        {
            throw new InvalidOperationException(ErrorMessages.NameMissing);
        }

        var result = new RunResult();
        foreach (var failed in failedItems)
        {
            result.Problems.Add((failed.FileName, ErrorMessages.For(failed.Form.Error ?? ExtractionErrorKind.Unexpected)));
        }

        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int total = groups.Sum(g => g.Items.Count);
        int done = 0;

        foreach (var group in groups)
        {
            cancellation.ThrowIfCancellationRequested();
            string? chosen = names.GetValueOrDefault(group.Key);
            string excelBase = FileNaming.Sanitize(string.IsNullOrWhiteSpace(chosen) ? group.DefaultName : chosen);

            var forms = group.Items.Select(i => i.Form).ToList();
            var imageNames = new Dictionary<ExtractedForm, string>();

            foreach (var item in group.Items)
            {
                cancellation.ThrowIfCancellationRequested();
                progress?.Report(new ProcessingProgress(done, total, item.FileName));

                if (item.Form.HasImages)
                {
                    string pngPath = FileNaming.UniquePath(targetFolder, ImageBaseName(group, item.Form, excelBase), ".png", reserved);
                    try
                    {
                        ImageSnapshot.Save(item.FilePath, item.Form.ImageRegions, pngPath);
                        imageNames[item.Form] = Path.GetFileName(pngPath);
                        result.WrittenFiles.Add(pngPath);
                    }
                    catch (Exception)
                    {
                        reserved.Remove(pngPath);
                        result.Problems.Add((item.FileName, ErrorMessages.ImageFailed(item.FileName)));
                    }
                }

                done++;
            }

            var mismatched = ExcelWriter.LabelsNotInAllFiles(forms);
            if (mismatched.Count > 0)
            {
                result.Warnings.Add(
                    $"{group.Caption()}: {mismatched.Count} Feld(er) kommen nicht in allen Dateien vor – " +
                    "vermutlich wurden unterschiedliche Versionen des Formulars verwendet. Bitte die leeren Zellen prüfen.");
            }

            string excelPath = FileNaming.UniquePath(targetFolder, excelBase, ".xlsx", reserved);
            try
            {
                var truncated = ExcelWriter.Write(excelPath, group.FormId ?? excelBase, forms, imageNames);
                result.WrittenFiles.Add(excelPath);
                result.ProcessedCount += forms.Count;
                result.Warnings.AddRange(truncated.Select(ErrorMessages.ValueTruncated));
            }
            catch (Exception)
            {
                reserved.Remove(excelPath);
                foreach (var item in group.Items)
                {
                    result.Problems.Add((item.FileName, ErrorMessages.ExcelFailed(Path.GetFileName(excelPath))));
                }
            }
        }

        progress?.Report(new ProcessingProgress(total, total, string.Empty));
        return result;
    }

    /// <summary>
    /// Known forms: "YYYYMMDD - Ergebnisse Anamnesebogen G XX - Nachname, Vorname" with the patient's own exam date.
    /// Unknown forms: the name the user typed, plus " - Nachname, Vorname".
    /// </summary>
    private string ImageBaseName(FormGroup group, ExtractedForm form, string excelBase)
    {
        string patient = FileNaming.PatientName(form);
        if (!group.IsKnown)
        {
            return FileNaming.ImageBaseName(excelBase, patient);
        }

        var date = FileNaming.ExamDate(form, registry.DateFieldsFor(group.FormId)) ?? today();
        return FileNaming.ImageBaseName(FileNaming.DefaultExcelBaseName(group.FormId!, date), patient);
    }
}

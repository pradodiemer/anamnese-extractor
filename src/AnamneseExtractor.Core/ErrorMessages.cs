namespace AnamneseExtractor.Core;

/// <summary>Error texts for colleagues, in German and without technical jargon.</summary>
public static class ErrorMessages
{
    private const string TypeManually = "Die Daten können nicht automatisch ausgelesen werden – bitte manuell übertragen.";

    public static string For(ExtractionErrorKind kind) => kind switch
    {
        ExtractionErrorKind.NoFormFields =>
            "Diese Datei enthält keine ausfüllbaren Formularfelder (mehr). Das passiert, wenn das Formular ausgedruckt, " +
            "eingescannt, fotografiert, über „Drucken als PDF“ gespeichert oder als „flache“ PDF gespeichert wurde. " + TypeManually,
        ExtractionErrorKind.NotPdf =>
            "Diese Datei ist keine PDF-Datei (z. B. ein Foto oder ein Word-Dokument). " + TypeManually,
        ExtractionErrorKind.Damaged =>
            "Die PDF-Datei ist beschädigt oder unvollständig und kann nicht gelesen werden. " +
            "Bitte die Datei erneut anfordern oder die Daten manuell übertragen.",
        ExtractionErrorKind.Encrypted =>
            "Die PDF-Datei ist mit einem Kennwort geschützt. Bitte eine ungeschützte Fassung anfordern oder die Daten manuell übertragen.",
        ExtractionErrorKind.Locked =>
            "Die Datei ist gerade in einem anderen Programm geöffnet oder es fehlt die Berechtigung. " +
            "Bitte das andere Programm schließen und die Auswertung erneut starten.",
        _ => "Bei dieser Datei ist ein unerwarteter Fehler aufgetreten. " + TypeManually,
    };

    public const string NoTargetFolder = "Bitte zuerst einen Zielordner auswählen, in dem die Ergebnisse gespeichert werden sollen.";
    public const string TargetFolderMissing = "Der angegebene Zielordner existiert nicht. Bitte einen vorhandenen Ordner auswählen.";
    public const string NoFiles = "Bitte zuerst die ausgefüllten Anamnesebögen (PDF) in die Liste ziehen.";
    public const string NameMissing = "Bitte für jedes Formular einen Dateinamen eingeben.";

    public static string ImageFailed(string fileName) =>
        $"{fileName}: Die Daten wurden übernommen, aber das Bild der Zeichnungen konnte nicht erstellt werden.";

    public static string ExcelFailed(string excelName) =>
        $"Die Excel-Datei „{excelName}“ konnte nicht gespeichert werden. Ist der Zielordner beschreibbar?";

    public static string ValueTruncated(string fileName) =>
        $"{fileName}: Ein Eintrag ist länger, als eine Excel-Zelle fassen kann, und wurde gekürzt übernommen. " +
        "Bitte den vollständigen Text in der PDF-Datei nachlesen.";

    /// <summary>Shown when the run stops for a reason that is not one of the documented input problems.</summary>
    public const string RunFailed = "Bei der Auswertung ist ein unerwarteter Fehler aufgetreten. Bitte die Auswertung erneut starten.";

    /// <summary>
    /// True for the documented input problems <see cref="BatchProcessor.Run"/> stops with (target folder, file names).
    /// Only these messages are fixed German texts that may be shown as is; any other exception text may be technical.
    /// </summary>
    public static bool IsInputError(Exception ex) =>
        ex is InvalidOperationException && ex.Message is NoTargetFolder or TargetFolderMissing or NameMissing;
}

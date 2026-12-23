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

    public const string NoFiles = "Bitte zuerst die ausgefüllten Anamnesebögen (PDF) in die Liste ziehen.";

    // ------------------------------------------------------------------ the Untersuchungsliste itself (the run stops)

    private const string NothingEntered = "Es wurde nichts eingetragen.";

    public const string NoList =
        "Bitte zuerst die Untersuchungsliste (Excel-Datei) auswählen, in die eingetragen werden soll.";

    public const string ListMissing =
        "Die angegebene Untersuchungsliste wurde nicht gefunden. Bitte die Excel-Datei erneut auswählen. " + NothingEntered;

    public const string ListLocked =
        "Die Untersuchungsliste ist gerade geöffnet (z. B. in Excel) oder schreibgeschützt. " +
        "Bitte die Datei in Excel schließen und erneut auf „Eintragen“ klicken. " + NothingEntered;

    public const string ListUnreadable =
        "Die ausgewählte Datei konnte nicht als Excel-Datei gelesen werden (beschädigt oder kein Excel-Format). " + NothingEntered;

    public const string NotAList =
        "Diese Excel-Datei ist keine Untersuchungsliste: Es fehlt das Blatt „Untersuchungsliste“ mit den Spalten " +
        "„Name“, „Vorname“ und „durchgeführte Untersuchung“ und den weißen und grauen Zeilen. " + NothingEntered;

    public const string ListWriteFailed =
        "Die Untersuchungsliste konnte nicht gespeichert werden (z. B. kein Schreibrecht im Ordner oder Datenträger voll). " +
        "Die Liste ist unverändert. " + NothingEntered;

    // ------------------------------------------------------------------ per form: not entered

    public const string NoName =
        "Im Bogen fehlen Name und Vorname. Der Bogen wurde nicht eingetragen – bitte von Hand eintragen.";

    public const string AlreadyEntered =
        "Dieser Bogen steht bereits in der Liste (gleiche Person, gleiche Untersuchung, gleiches Datum) " +
        "und wurde nicht noch einmal eingetragen. Falls es wirklich ein zweiter Bogen ist, bitte von Hand eintragen.";

    public const string ListFull =
        "Die Untersuchungsliste hat keine freie Zeile mehr. Der Bogen wurde nicht eingetragen – " +
        "bitte eine weitere Liste verwenden oder von Hand eintragen.";

    // ------------------------------------------------------------------ per form: entered, but please check

    public static string ExamNotInList(string fileName, string formId) =>
        $"{fileName}: „{formId}“ steht nicht in der Auswahlliste der Spalte „durchgeführte Untersuchung“. " +
        "Der Text wurde trotzdem eingetragen.";

    public static string ExamUnknown(string fileName, int row) =>
        $"{fileName}: Das Formular wurde nicht erkannt. Bitte in Zeile {row} die „durchgeführte Untersuchung“ von Hand auswählen.";

    public static string DateUnreadable(string fileName, string what) =>
        $"{fileName}: Das {what} konnte nicht als Datum gelesen werden und wurde als Text übernommen. Bitte prüfen.";

    public static string GenderUnclear(string fileName) =>
        $"{fileName}: Die Angabe zum Geschlecht ist nicht m, w oder d und wurde unverändert übernommen. Bitte prüfen.";

    public static string DateDiffers(string fileName) =>
        $"{fileName}: Das Untersuchungsdatum weicht vom Datum in der weißen Zeile dieser Person ab. " +
        "In der grauen Zeile wird das Datum der weißen Zeile angezeigt – bitte prüfen.";

    /// <summary>Shown when the run stops for a reason that is not one of the documented problems.</summary>
    public const string RunFailed = "Beim Eintragen ist ein unerwarteter Fehler aufgetreten. Bitte erneut versuchen.";

    /// <summary>
    /// True for the documented problems with the list (<see cref="ListException"/>): fixed German texts that may be
    /// shown as is. Any other exception text may be technical.
    /// </summary>
    public static bool IsInputError(Exception ex) => ex is ListException;
}

namespace AnamneseExtractor;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ShowCrash(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => ShowCrash(e.ExceptionObject as Exception);

        Application.Run(new MainForm());
    }

    private static void ShowCrash(Exception? ex)
    {
        // No patient data here: only the type of error, for whoever maintains the tool.
        MessageBox.Show(
            "Es ist ein unerwarteter Fehler aufgetreten. Bitte das Programm neu starten.\n\n" +
            $"Technische Angabe für den Support: {ex?.GetType().Name}",
            "Anamnese-Auswertung",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }
}

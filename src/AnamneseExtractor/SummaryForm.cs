using System.Diagnostics;
using System.Text;
using AnamneseExtractor.Core;

namespace AnamneseExtractor;

/// <summary>Shown after a run: what was written, and every file that could not be processed, with the reason.</summary>
internal sealed class SummaryForm : Form
{
    public SummaryForm(RunResult result, int totalFiles, string targetFolder)
    {
        Text = "Auswertung abgeschlossen";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(720, 520);
        MinimumSize = new Size(480, 320);
        Font = new Font("Segoe UI", 9.5f);
        ShowInTaskbar = false;
        MinimizeBox = false;

        bool hasProblems = result.Problems.Count > 0;

        var headline = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 48,
            Padding = new Padding(12, 12, 12, 0),
            Font = new Font(Font.FontFamily, 11f, FontStyle.Bold),
            ForeColor = hasProblems ? Color.DarkOrange : Color.DarkGreen,
            Text = hasProblems
                ? $"{result.ProcessedCount} von {totalFiles} Dateien wurden ausgewertet. {Plural(result.Problems.Select(p => p.File).Distinct().Count(), "Datei braucht", "Dateien brauchen")} Aufmerksamkeit."
                : $"Alle {result.ProcessedCount} Dateien wurden ausgewertet.",
        };

        var details = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = SystemColors.Window,
            Text = BuildDetails(result),
        };

        var openFolder = new Button { Text = "Ordner öffnen", AutoSize = true, Padding = new Padding(8, 2, 8, 2) };
        openFolder.Click += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{targetFolder}\"") { UseShellExecute = true });
            }
            catch (Exception)
            {
                MessageBox.Show(this, "Der Ordner konnte nicht geöffnet werden.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };

        var close = new Button { Text = "Schließen", AutoSize = true, Padding = new Padding(8, 2, 8, 2), DialogResult = DialogResult.OK };
        AcceptButton = close;
        CancelButton = close;
        Shown += (_, _) =>
        {
            // Otherwise the text box gets focus and shows all text selected.
            details.SelectionLength = 0;
            close.Focus();
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Padding = new Padding(8),
        };
        buttons.Controls.Add(close);
        buttons.Controls.Add(openFolder);

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 0) };
        body.Controls.Add(details);

        Controls.Add(body);
        Controls.Add(buttons);
        Controls.Add(headline);
    }

    private static string BuildDetails(RunResult result)
    {
        var sb = new StringBuilder();
        if (result.Problems.Count > 0)
        {
            sb.AppendLine("Diese Dateien konnten nicht (vollständig) verarbeitet werden:");
            sb.AppendLine();
            foreach (var (file, message) in result.Problems)
            {
                sb.AppendLine($"• {file}");
                sb.AppendLine($"   {message}");
                sb.AppendLine();
            }
        }

        if (result.Warnings.Count > 0)
        {
            sb.AppendLine("Hinweise:");
            foreach (var w in result.Warnings)
            {
                sb.AppendLine($"• {w}");
            }

            sb.AppendLine();
        }

        if (result.WrittenFiles.Count > 0)
        {
            sb.AppendLine("Gespeicherte Dateien:");
            foreach (var f in result.WrittenFiles)
            {
                sb.AppendLine($"• {Path.GetFileName(f)}");
            }
        }

        return sb.ToString().Replace("\n", "\r\n").Replace("\r\r\n", "\r\n");
    }

    private static string Plural(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";
}

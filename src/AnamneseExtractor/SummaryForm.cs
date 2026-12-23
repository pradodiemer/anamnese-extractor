using System.Diagnostics;
using System.Text;
using AnamneseExtractor.Core;

namespace AnamneseExtractor;

/// <summary>Shown after a run: what was entered, what was not (with the reason), and what to check.</summary>
internal sealed class SummaryForm : Form
{
    public SummaryForm(RunResult result, int totalFiles)
    {
        Text = "Eintragen abgeschlossen";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(720, 520);
        MinimumSize = new Size(480, 320);
        Font = new Font("Segoe UI", 9.5f);
        ShowInTaskbar = false;
        MinimizeBox = false;

        int notEntered = result.Problems.Select(p => p.File).Distinct().Count();
        bool attention = notEntered > 0 || result.Warnings.Count > 0;

        var headline = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 48,
            Padding = new Padding(12, 12, 12, 0),
            Font = new Font(Font.FontFamily, 11f, FontStyle.Bold),
            ForeColor = attention ? Color.DarkOrange : Color.DarkGreen,
            Text = notEntered > 0
                ? $"{result.EnteredCount} von {totalFiles} Bögen wurden eingetragen. {Plural(notEntered, "Bogen wurde", "Bögen wurden")} nicht eingetragen."
                : result.Warnings.Count > 0
                    ? $"Alle {result.EnteredCount} Bögen wurden eingetragen. Bitte die Hinweise prüfen."
                    : $"Alle {result.EnteredCount} Bögen wurden eingetragen.",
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

        var openList = new Button { Text = "Liste öffnen", AutoSize = true, Padding = new Padding(8, 2, 8, 2), Enabled = File.Exists(result.ListPath) };
        openList.Click += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo(result.ListPath) { UseShellExecute = true });
            }
            catch (Exception)
            {
                MessageBox.Show(this, "Die Liste konnte nicht geöffnet werden.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
        buttons.Controls.Add(openList);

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
            sb.AppendLine("Nicht eingetragen – bitte von Hand übertragen oder prüfen:");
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
            sb.AppendLine("Eingetragen, aber bitte prüfen:");
            foreach (var w in result.Warnings)
            {
                sb.AppendLine($"• {w}");
            }

            sb.AppendLine();
        }

        if (result.EnteredCount > 0)
        {
            sb.AppendLine($"Eingetragen in: {Path.GetFileName(result.ListPath)}");
            sb.AppendLine($"   {result.NewPersons} in weißen Zeilen, {result.EnteredCount - result.NewPersons} in grauen Zeilen.");
            sb.AppendLine("   Danach in Excel wie gewohnt „Sortieren und Daten übernehmen“ verwenden.");
        }
        else
        {
            sb.AppendLine("Die Liste wurde nicht verändert.");
        }

        if (result.BackupPath is not null)
        {
            sb.AppendLine();
            sb.AppendLine($"Backup der Liste vor dem Eintragen: {Path.GetFileName(result.BackupPath)}");
        }

        return sb.ToString().Replace("\n", "\r\n").Replace("\r\r\n", "\r\n");
    }

    private static string Plural(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";
}

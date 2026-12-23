using AnamneseExtractor.Core;

namespace AnamneseExtractor;

internal sealed class MainForm : Form
{
    private static readonly string[] ListExtensions = [".xlsm", ".xlsx"];

    private readonly BatchProcessor processor = new(FormRegistry.LoadEmbedded());
    private readonly AppSettings settings = AppSettings.Load();

    /// <summary>Files in the order they were added. Value is null while the file is still being read.</summary>
    private readonly List<(string Path, BatchItem? Item)> files = [];

    private bool running;

    private readonly TextBox listBox = new()
    {
        Dock = DockStyle.Fill,
        AllowDrop = true,
        PlaceholderText = "Excel-Datei der Untersuchungsliste auswählen oder hierher ziehen",
    };
    private readonly ListView fileList = new()
    {
        Dock = DockStyle.Fill,
        View = View.Details,
        FullRowSelect = true,
        HideSelection = false,
        AllowDrop = true,
        ShowItemToolTips = true,
    };
    private readonly Label dropHint = new()
    {
        Text = "PDF-Dateien hierher ziehen\n(oder „Dateien hinzufügen…“ klicken)",
        TextAlign = ContentAlignment.MiddleCenter,
        ForeColor = SystemColors.GrayText,
        BackColor = SystemColors.Window,
        Dock = DockStyle.Fill,
        AllowDrop = true,
    };
    private readonly ProgressBar progressBar = new() { Dock = DockStyle.Fill, Height = 22 };
    private readonly Label progressLabel = new() { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Button runButton = new()
    {
        Text = "Eintragen",
        AutoSize = true,
        Padding = new Padding(16, 4, 16, 4),
        Anchor = AnchorStyles.Right,
    };
    private readonly Button addButton = new() { Text = "Dateien hinzufügen…", AutoSize = true };
    private readonly Button removeButton = new() { Text = "Entfernen", AutoSize = true };
    private readonly Button clearButton = new() { Text = "Liste leeren", AutoSize = true };
    private readonly Button browseButton = new() { Text = "Durchsuchen…", AutoSize = true };
    private readonly ToolTip toolTip = new();

    public MainForm()
    {
        Text = "Anamnese-Auswertung";
        Font = new Font("Segoe UI", 9.5f);
        AutoScaleMode = AutoScaleMode.Font;
        Size = new Size(860, 640);
        MinimumSize = new Size(640, 460);
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;

        BuildLayout();
        WireEvents();

        listBox.Text = settings.LastListFile ?? string.Empty;
        RefreshAll();
    }

    // ------------------------------------------------------------------ layout

    private void BuildLayout()
    {
        fileList.Columns.Add("Datei", 340);
        fileList.Columns.Add("Formular", 130);
        fileList.Columns.Add("Status", 330);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            Padding = new Padding(12),
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // list file
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // file list caption
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // file list
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // list buttons
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // progress
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // run button

        // 1. The Untersuchungsliste to fill
        var listRow = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 3, AutoSize = true };
        listRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        listRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        listRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        listRow.Controls.Add(new Label { Text = "Untersuchungsliste:", AutoSize = true, Anchor = AnchorStyles.Left, Font = new Font(Font, FontStyle.Bold) }, 0, 0);
        listRow.Controls.Add(listBox, 1, 0);
        listRow.Controls.Add(browseButton, 2, 0);
        root.Controls.Add(listRow, 0, 0);
        toolTip.SetToolTip(listBox, "Die Excel-Datei (.xlsm), in die die Bögen eingetragen werden. Vorher wird automatisch ein Backup angelegt.");

        // 2./3. File list with an empty-state hint on top
        root.Controls.Add(new Label
        {
            Text = "Ausgefüllte Anamnesebögen:",
            AutoSize = true,
            Font = new Font(Font, FontStyle.Bold),
            Margin = new Padding(3, 12, 3, 3),
        }, 0, 1);
        var listHost = new Panel { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None };
        listHost.Controls.Add(dropHint);
        listHost.Controls.Add(fileList);
        root.Controls.Add(listHost, 0, 2);

        // 4. List buttons
        var listButtons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = false };
        listButtons.Controls.AddRange([addButton, removeButton, clearButton]);
        root.Controls.Add(listButtons, 0, 3);

        // 5. Progress
        var progressRow = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true, Margin = new Padding(3, 10, 3, 3) };
        progressRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260));
        progressRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        progressRow.Controls.Add(progressBar, 0, 0);
        progressRow.Controls.Add(progressLabel, 1, 0);
        root.Controls.Add(progressRow, 0, 4);

        // 6. Run
        runButton.Font = new Font(Font.FontFamily, 10.5f, FontStyle.Bold);
        root.Controls.Add(runButton, 0, 5);

        Controls.Add(root);
        AcceptButton = runButton;
    }

    private void WireEvents()
    {
        browseButton.Click += (_, _) => BrowseList();
        addButton.Click += (_, _) => PickFiles();
        removeButton.Click += (_, _) => RemoveSelected();
        clearButton.Click += (_, _) =>
        {
            files.Clear();
            RefreshAll();
        };
        runButton.Click += async (_, _) => await RunAsync();
        listBox.TextChanged += (_, _) => UpdateButtons();

        fileList.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete)
            {
                RemoveSelected();
            }
        };
        fileList.SelectedIndexChanged += (_, _) => UpdateButtons();

        foreach (Control target in new Control[] { this, fileList, dropHint, listBox })
        {
            target.DragEnter += OnDragEnter;
            target.DragDrop += OnDragDrop;
        }
    }

    // ------------------------------------------------------------------ adding files

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        e.Effect = !running && e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void OnDragDrop(object? sender, DragEventArgs e)
    {
        if (!running && e.Data?.GetData(DataFormats.FileDrop) is string[] paths)
        {
            AddPaths(paths);
        }
    }

    private static bool IsListFile(string path) =>
        ListExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase) && File.Exists(path);

    private void PickFiles()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Ausgefüllte Anamnesebögen auswählen",
            Filter = "PDF-Dateien (*.pdf)|*.pdf|Alle Dateien (*.*)|*.*",
            Multiselect = true,
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            AddPaths(dialog.FileNames);
        }
    }

    private void AddPaths(IEnumerable<string> paths)
    {
        var newFiles = new List<string>();
        foreach (var p in paths)
        {
            // An Excel file dropped anywhere is the list to fill, not a form.
            if (IsListFile(p))
            {
                listBox.Text = p;
                continue;
            }

            // A dropped folder adds the PDFs directly inside it.
            List<string> candidates;
            try
            {
                candidates = Directory.Exists(p)
                    ? Directory.EnumerateFiles(p, "*.pdf").Order(StringComparer.CurrentCultureIgnoreCase).ToList()
                    : File.Exists(p) ? [p] : [];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                // No permission, drive disconnected, …: skip this folder, keep the others.
                Error($"Der Ordner „{Path.GetFileName(Path.TrimEndingDirectorySeparator(p))}“ konnte nicht gelesen werden " +
                      "(fehlende Berechtigung oder Laufwerk nicht erreichbar). Die übrigen Dateien werden übernommen.");
                continue;
            }

            foreach (var file in candidates)
            {
                if (!files.Any(f => string.Equals(f.Path, file, StringComparison.OrdinalIgnoreCase)))
                {
                    files.Add((file, null));
                    newFiles.Add(file);
                }
            }
        }

        RefreshAll();
        foreach (var file in newFiles)
        {
            _ = AnalyzeAsync(file);
        }
    }

    private async Task AnalyzeAsync(string path)
    {
        BatchItem item;
        try
        {
            item = await Task.Run(() => processor.Analyze(path));
        }
        catch (Exception)
        {
            // Analyze reports problems on the item; this is only a safety net so the row can't stay at "wird gelesen …".
            item = new BatchItem(new ExtractedForm { FilePath = path, Error = ExtractionErrorKind.Unexpected }, null);
        }

        int index = files.FindIndex(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase));
        if (index >= 0)
        {
            files[index] = (path, item);
            RefreshAll();
        }
    }

    private void RemoveSelected()
    {
        if (running)
        {
            return;
        }

        var selected = fileList.SelectedItems.Cast<ListViewItem>().Select(i => (string)i.Tag!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        files.RemoveAll(f => selected.Contains(f.Path));
        RefreshAll();
    }

    private void BrowseList()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Untersuchungsliste auswählen",
            Filter = "Untersuchungslisten (*.xlsm;*.xlsx)|*.xlsm;*.xlsx|Alle Dateien (*.*)|*.*",
            Multiselect = false,
        };
        string current = listBox.Text.Trim();
        if (File.Exists(current))
        {
            dialog.InitialDirectory = Path.GetDirectoryName(current);
            dialog.FileName = Path.GetFileName(current);
        }

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            listBox.Text = dialog.FileName;
        }
    }

    // ------------------------------------------------------------------ refresh

    private void RefreshAll()
    {
        RefreshList();
        UpdateButtons();
    }

    private void RefreshList()
    {
        var selected = fileList.SelectedItems.Cast<ListViewItem>().Select(i => (string)i.Tag!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        fileList.BeginUpdate();
        fileList.Items.Clear();
        foreach (var (path, item) in files)
        {
            var (form, status, tip, color) = Describe(item);
            var row = new ListViewItem([Path.GetFileName(path), form, status])
            {
                Tag = path,
                ToolTipText = tip,
                ForeColor = color,
                Selected = selected.Contains(path),
            };
            fileList.Items.Add(row);
        }

        fileList.EndUpdate();
        dropHint.Visible = files.Count == 0;
        if (dropHint.Visible)
        {
            dropHint.BringToFront();
        }
    }

    private static (string Form, string Status, string Tip, Color Color) Describe(BatchItem? item)
    {
        if (item is null)
        {
            return ("…", "wird gelesen …", string.Empty, SystemColors.GrayText);
        }

        if (!item.Form.Succeeded)
        {
            string message = ErrorMessages.For(item.Form.Error!.Value);
            return ("–", "⚠ nicht lesbar (Details: Maus darüber)", message, Color.Firebrick);
        }

        var id = item.Identification!;
        return id.Method switch
        {
            IdentificationMethod.Filename => (id.FormId!, "erkannt am Dateinamen", string.Empty, SystemColors.WindowText),
            IdentificationMethod.FieldSignature => (id.FormId!, "erkannt an den Formularfeldern", string.Empty, SystemColors.WindowText),
            _ => ("? unbekannt", "Formular unbekannt – Untersuchung später in der Liste wählen",
                  "Das Formular wurde nicht erkannt. Name und Daten werden eingetragen; die „durchgeführte Untersuchung“ bitte in der Liste von Hand auswählen.",
                  Color.DarkGoldenrod),
        };
    }

    private void UpdateButtons()
    {
        bool analyzing = files.Any(f => f.Item is null);
        bool hasList = listBox.Text.Trim().Length > 0;
        runButton.Enabled = !running && !analyzing && files.Count > 0 && hasList;
        addButton.Enabled = !running;
        removeButton.Enabled = !running && fileList.SelectedItems.Count > 0;
        clearButton.Enabled = !running && files.Count > 0;
        browseButton.Enabled = !running;
        listBox.Enabled = !running;

        string reason = running ? string.Empty
            : !hasList ? "Bitte zuerst die Untersuchungsliste auswählen."
            : files.Count == 0 ? "Noch keine Bögen in der Liste."
            : analyzing ? "Dateien werden noch gelesen …"
            : string.Empty;
        toolTip.SetToolTip(runButton, reason);
        if (!running)
        {
            progressLabel.Text = reason;
        }
    }

    // ------------------------------------------------------------------ run

    private async Task RunAsync()
    {
        string list = listBox.Text.Trim().Trim('"');
        if (files.Count == 0)
        {
            Error(ErrorMessages.NoFiles);
            return;
        }

        var items = files.Where(f => f.Item is not null).Select(f => f.Item!).ToList();
        int total = files.Count;

        running = true;
        UpdateButtons();
        progressBar.Style = ProgressBarStyle.Marquee;
        progressLabel.Text = "Liste wird gelesen …";

        try
        {
            // First a preview: what goes where. Nothing is written yet.
            var plan = await Task.Run(() => processor.Prepare(items, list));
            progressBar.Style = ProgressBarStyle.Blocks;
            if (!Confirm(plan, total))
            {
                progressLabel.Text = "Abgebrochen – die Liste wurde nicht verändert.";
                return;
            }

            settings.LastListFile = list;
            settings.Save();

            progressBar.Style = ProgressBarStyle.Marquee;
            progressLabel.Text = $"Eintragen in {Path.GetFileName(list)} …";
            var result = await Task.Run(() => processor.Run(items, list));
            progressLabel.Text = "Fertig.";
            using var summary = new SummaryForm(result, total);
            summary.ShowDialog(this);
        }
        catch (Exception ex) when (ex is ListException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            // Only the documented German texts are shown; other messages may be technical or quote file contents.
            progressLabel.Text = string.Empty;
            Error(ErrorMessages.IsInputError(ex) ? ex.Message : ErrorMessages.RunFailed);
        }
        finally
        {
            running = false;
            progressBar.Style = ProgressBarStyle.Blocks;
            progressBar.Value = 0;
            UpdateButtons();
        }
    }

    /// <summary>Shows what will be entered and asks before anything is written.</summary>
    private bool Confirm(ListPlan plan, int total)
    {
        int entries = plan.Placements.Count;
        if (entries == 0)
        {
            using var summary = new SummaryForm(
                new RunResult { ListPath = plan.ListPath }.WithMessages(plan),
                total);
            summary.ShowDialog(this);
            return false;
        }

        int persons = plan.NewPersons;
        int grey = entries - persons;
        string text =
            $"{Plural(entries, "Bogen wird", "Bögen werden")} in „{Path.GetFileName(plan.ListPath)}“ eingetragen:\n" +
            $"• {persons} in weißen Zeilen (neue Personen)\n" +
            $"• {grey} in grauen Zeilen (weitere Untersuchungen bereits eingetragener Personen)\n";
        if (plan.Skipped.Count > 0)
        {
            text += $"\n{Plural(plan.Skipped.Count, "Bogen wird", "Bögen werden")} nicht eingetragen (Gründe in der Zusammenfassung).\n";
        }

        if (plan.Warnings.Count > 0)
        {
            text += $"{Plural(plan.Warnings.Count, "Hinweis", "Hinweise")} zum Prüfen folgen in der Zusammenfassung.\n";
        }

        text += "\nVor dem Eintragen wird automatisch ein Backup der Liste angelegt.";

        var proceed = new TaskDialogButton("Eintragen");
        var cancel = new TaskDialogButton("Abbrechen");
        var page = new TaskDialogPage
        {
            Caption = Text,
            Heading = "In die Untersuchungsliste eintragen?",
            Text = text,
            Icon = TaskDialogIcon.Information,
            Buttons = { proceed, cancel },
            DefaultButton = proceed,
        };
        return TaskDialog.ShowDialog(this, page) == proceed;
    }

    private static string Plural(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";

    private void Error(string message) =>
        MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
}

internal static class RunResultExtensions
{
    /// <summary>A result for a plan that enters nothing: shows the reasons without touching the list.</summary>
    public static RunResult WithMessages(this RunResult result, ListPlan plan)
    {
        result.Problems.AddRange(plan.Skipped);
        result.Warnings.AddRange(plan.Warnings);
        return result;
    }
}

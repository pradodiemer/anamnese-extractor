using AnamneseExtractor.Core;

namespace AnamneseExtractor;

internal sealed class MainForm : Form
{
    private static readonly Color MissingNameColor = Color.FromArgb(255, 244, 200);

    private readonly BatchProcessor processor = new(FormRegistry.LoadEmbedded());
    private readonly AppSettings settings = AppSettings.Load();

    /// <summary>Files in the order they were added. Value is null while the file is still being read.</summary>
    private readonly List<(string Path, BatchItem? Item)> files = [];

    /// <summary>Names the user typed, per group key. Groups without an entry use their automatic name.</summary>
    private readonly Dictionary<string, string> typedNames = [];

    private List<FormGroup> groups = [];
    private bool running;

    private readonly TextBox folderBox = new() { Dock = DockStyle.Fill };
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
    private readonly TableLayoutPanel namesPanel = new()
    {
        Dock = DockStyle.Fill,
        ColumnCount = 3,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
    };
    private readonly ProgressBar progressBar = new() { Dock = DockStyle.Fill, Height = 22 };
    private readonly Label progressLabel = new() { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Button runButton = new()
    {
        Text = "Auswerten",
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
        Size = new Size(860, 700);
        MinimumSize = new Size(640, 520);
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;

        BuildLayout();
        WireEvents();

        folderBox.Text = settings.LastTargetFolder ?? string.Empty;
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
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // target folder
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // list caption
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // file list
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // list buttons
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // names
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // progress
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // run button

        // 1. Target folder
        var folderRow = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 3, AutoSize = true };
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        folderRow.Controls.Add(new Label { Text = "Zielordner:", AutoSize = true, Anchor = AnchorStyles.Left, Font = new Font(Font, FontStyle.Bold) }, 0, 0);
        folderRow.Controls.Add(folderBox, 1, 0);
        folderRow.Controls.Add(browseButton, 2, 0);
        root.Controls.Add(folderRow, 0, 0);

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

        // 5. File names
        var namesBox = new GroupBox
        {
            Text = "Name der Excel-Datei(en)",
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(8),
            Margin = new Padding(3, 10, 3, 3),
        };
        namesPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        namesPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        namesPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        namesBox.Controls.Add(namesPanel);
        root.Controls.Add(namesBox, 0, 4);

        // 6. Progress
        var progressRow = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true, Margin = new Padding(3, 10, 3, 3) };
        progressRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260));
        progressRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        progressRow.Controls.Add(progressBar, 0, 0);
        progressRow.Controls.Add(progressLabel, 1, 0);
        root.Controls.Add(progressRow, 0, 5);

        // 7. Run
        runButton.Font = new Font(Font.FontFamily, 10.5f, FontStyle.Bold);
        root.Controls.Add(runButton, 0, 6);

        Controls.Add(root);
        AcceptButton = runButton;
    }

    private void WireEvents()
    {
        browseButton.Click += (_, _) => BrowseFolder();
        addButton.Click += (_, _) => PickFiles();
        removeButton.Click += (_, _) => RemoveSelected();
        clearButton.Click += (_, _) =>
        {
            files.Clear();
            typedNames.Clear();
            RefreshAll();
        };
        runButton.Click += async (_, _) => await RunAsync();
        folderBox.TextChanged += (_, _) => UpdateButtons();

        fileList.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete)
            {
                RemoveSelected();
            }
        };
        fileList.SelectedIndexChanged += (_, _) => UpdateButtons();

        foreach (Control target in new Control[] { this, fileList, dropHint })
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

    private void BrowseFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Ordner, in dem die Excel-Dateien und Bilder gespeichert werden",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true,
        };
        if (Directory.Exists(folderBox.Text))
        {
            dialog.InitialDirectory = folderBox.Text;
        }

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            folderBox.Text = dialog.SelectedPath;
        }
    }

    // ------------------------------------------------------------------ refresh

    private void RefreshAll()
    {
        RefreshList();
        groups = processor.Group(files.Where(f => f.Item is not null).Select(f => f.Item!));
        RebuildNames();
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
        string drawings = item.Form.HasImages ? " · mit Zeichnungen" : string.Empty;
        return id.Method switch
        {
            IdentificationMethod.Filename => (id.FormId!, "erkannt am Dateinamen" + drawings, string.Empty, SystemColors.WindowText),
            IdentificationMethod.FieldSignature => (id.FormId!, "erkannt an den Formularfeldern" + drawings, string.Empty, SystemColors.WindowText),
            _ => ("? unbekannt", "Formular unbekannt – Dateiname nötig", "Das Formular wurde nicht erkannt. Bitte unten einen Namen für die Excel-Datei eingeben.", Color.DarkGoldenrod),
        };
    }

    private void RebuildNames()
    {
        namesPanel.SuspendLayout();
        namesPanel.Controls.Clear();
        namesPanel.RowStyles.Clear();
        namesPanel.RowCount = Math.Max(groups.Count, 1);

        if (groups.Count == 0)
        {
            namesPanel.Controls.Add(new Label
            {
                Text = "Wird automatisch vorgeschlagen, sobald Dateien in der Liste sind.",
                AutoSize = true,
                ForeColor = SystemColors.GrayText,
                Margin = new Padding(3, 6, 3, 6),
            }, 0, 0);
            namesPanel.SetColumnSpan(namesPanel.Controls[0], 3);
        }

        int unknownIndex = 0;
        int unknownCount = groups.Count(g => !g.IsKnown);
        for (int i = 0; i < groups.Count; i++)
        {
            var group = groups[i];
            string caption = group.IsKnown ? group.Caption() : group.Caption(unknownCount > 1 ? ++unknownIndex : 0);
            var box = new TextBox
            {
                Dock = DockStyle.Fill,
                Text = typedNames.TryGetValue(group.Key, out var typed) ? typed : group.DefaultName,
                PlaceholderText = group.IsKnown ? string.Empty : "Bitte Dateinamen eingeben",
                Tag = group,
            };
            ColorNameBox(box);
            box.TextChanged += (_, _) =>
            {
                var g = (FormGroup)box.Tag!;
                if (box.Text == g.DefaultName)
                {
                    typedNames.Remove(g.Key);
                }
                else
                {
                    typedNames[g.Key] = box.Text;
                }

                ColorNameBox(box);
                UpdateButtons();
            };
            if (!group.IsKnown)
            {
                toolTip.SetToolTip(box, "Das Formular wurde nicht erkannt. Bitte einen Namen für die Excel-Datei eingeben.");
            }

            namesPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            namesPanel.Controls.Add(new Label { Text = caption + ":", AutoSize = true, Anchor = AnchorStyles.Left }, 0, i);
            namesPanel.Controls.Add(box, 1, i);
            namesPanel.Controls.Add(new Label { Text = ".xlsx", AutoSize = true, Anchor = AnchorStyles.Left }, 2, i);
        }

        namesPanel.ResumeLayout();
    }

    private static void ColorNameBox(TextBox box) =>
        box.BackColor = string.IsNullOrWhiteSpace(box.Text) ? MissingNameColor : SystemColors.Window;

    private bool AllNamesPresent() =>
        groups.All(g => !string.IsNullOrWhiteSpace(typedNames.TryGetValue(g.Key, out var t) ? t : g.DefaultName));

    private void UpdateButtons()
    {
        bool analyzing = files.Any(f => f.Item is null);
        runButton.Enabled = !running && !analyzing && files.Count > 0 && AllNamesPresent();
        addButton.Enabled = !running;
        removeButton.Enabled = !running && fileList.SelectedItems.Count > 0;
        clearButton.Enabled = !running && files.Count > 0;
        browseButton.Enabled = !running;
        folderBox.Enabled = !running;
        namesPanel.Enabled = !running;

        string reason = running ? string.Empty
            : files.Count == 0 ? "Noch keine Dateien in der Liste."
            : analyzing ? "Dateien werden noch gelesen …"
            : !AllNamesPresent() ? "Bitte für jedes Formular einen Dateinamen eingeben."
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
        string folder = folderBox.Text.Trim();
        if (folder.Length == 0)
        {
            Error(ErrorMessages.NoTargetFolder);
            return;
        }

        if (!Directory.Exists(folder))
        {
            Error(ErrorMessages.TargetFolderMissing);
            return;
        }

        if (files.Count == 0)
        {
            Error(ErrorMessages.NoFiles);
            return;
        }

        if (!AllNamesPresent())
        {
            Error(ErrorMessages.NameMissing);
            return;
        }

        if (groups.Count > 1 && !ConfirmSeveralForms())
        {
            return;
        }

        settings.LastTargetFolder = folder;
        settings.Save();

        var failed = files.Where(f => f.Item is { Form.Succeeded: false }).Select(f => f.Item!).ToList();
        var names = groups.ToDictionary(g => g.Key, g => typedNames.TryGetValue(g.Key, out var t) ? t : g.DefaultName);
        var runGroups = groups;
        int total = files.Count;

        running = true;
        UpdateButtons();
        progressBar.Value = 0;
        var progress = new Progress<ProcessingProgress>(p =>
        {
            progressBar.Maximum = Math.Max(p.Total, 1);
            progressBar.Value = Math.Min(p.Done, progressBar.Maximum);
            progressLabel.Text = p.Done >= p.Total ? "Speichern …" : $"Datei {p.Done + 1} von {p.Total}: {p.CurrentFile}";
        });

        try
        {
            var result = await Task.Run(() => processor.Run(runGroups, names, folder, failed, progress));
            progressLabel.Text = "Fertig.";
            using var summary = new SummaryForm(result, total, folder);
            summary.ShowDialog(this);
        }
        catch (InvalidOperationException ex)
        {
            // Only the documented German texts are shown; other messages may be technical or quote file contents.
            Error(ErrorMessages.IsInputError(ex) ? ex.Message : ErrorMessages.RunFailed);
        }
        finally
        {
            running = false;
            progressBar.Value = 0;
            UpdateButtons();
        }
    }

    private bool ConfirmSeveralForms()
    {
        // Custom buttons: the text of the built-in Cancel button can't be changed.
        var proceed = new TaskDialogButton("Fortfahren");
        var cancel = new TaskDialogButton("Abbrechen");
        var page = new TaskDialogPage
        {
            Caption = Text,
            Heading = "Es wurden verschiedene Formulare erkannt",
            Text = string.Join("\n", groups.Select((g, i) => "• " + g.Caption(g.IsKnown ? 0 : i + 1))) +
                   "\n\nBei „Fortfahren“ wird für jedes Formular eine eigene Excel-Datei erstellt.",
            Icon = TaskDialogIcon.Warning,
            Buttons = { proceed, cancel },
            DefaultButton = proceed,
        };
        return TaskDialog.ShowDialog(this, page) == proceed;
    }

    private void Error(string message) =>
        MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
}

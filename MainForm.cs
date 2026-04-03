using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace Vault3ToMarkdown;

internal sealed class MainForm : Form
{
    private readonly TextBox _inputPathTextBox = new() { Dock = DockStyle.Fill };
    private readonly TextBox _outputPathTextBox = new() { Dock = DockStyle.Fill };
    private readonly TextBox _passwordTextBox = new() { Dock = DockStyle.Fill, UseSystemPasswordChar = true };
    private readonly TextBox _logTextBox = new()
    {
        Dock = DockStyle.Fill,
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Both,
        WordWrap = false,
        Font = new Font("Consolas", 10f)
    };

    private readonly Button _runButton = new() { Text = "Konvertieren / Convert", AutoSize = true };
    private readonly Button _openOutputButton = new() { Text = "Zielordner oeffnen / Open output folder", AutoSize = true, Enabled = false };
    private readonly Button _clearLogButton = new() { Text = "Log loeschen / Clear log", AutoSize = true };

    private readonly CheckBox _forceUnencryptedCheckBox = new()
    {
        Text = "Als unverschluesselt behandeln (Passwort ignorieren) / Treat as unencrypted (ignore password)",
        AutoSize = true
    };

    private readonly CheckBox _clearOutputCheckBox = new()
    {
        Text = "Zielordner vor Export leeren / Clear output before export",
        AutoSize = true
    };

    private readonly CheckBox _includeRootCheckBox = new()
    {
        Text = "Root-Knoten ebenfalls exportieren / Export root node",
        AutoSize = true
    };

    private readonly CheckBox _prefixSiblingNamesCheckBox = new()
    {
        Text = "Dateinamen mit 000_ Praefix exportieren / Export with 000_ prefix",
        AutoSize = true
    };

    private readonly CheckBox _leafFoldersCheckBox = new()
    {
        Text = "Blattknoten als Ordner + Datei exportieren (alt) / Export leaf nodes as folder + file (legacy)",
        AutoSize = true
    };

    private readonly CheckBox _includeMetadataCheckBox = new()
    {
        Text = "YAML-Frontmatter schreiben (created/updated + Vault-Metadaten) / Write YAML front matter (created/updated + Vault metadata)",
        Checked = true,
        AutoSize = true
    };

    private readonly CheckBox _copyImagesCheckBox = new()
    {
        Text = "Bilder kopieren und verlinken / Copy and link images",
        Checked = true,
        AutoSize = true
    };

    private readonly CheckBox _showPasswordCheckBox = new()
    {
        Text = "Passwort anzeigen / Show password",
        AutoSize = true
    };

    private readonly Label _statusLabel = new()
    {
        Text = "Bereit / Ready",
        AutoSize = true,
        ForeColor = Color.DarkBlue,
        Font = new Font("Segoe UI", 10f, FontStyle.Bold)
    };

    private bool _isRunning;

    public MainForm()
    {
        Text = "Vault3 -> Markdown Converter";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(980, 680);
        Width = 1100;
        Height = 760;

        BuildLayout();
        WireEvents();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 8,
            Padding = new Padding(12)
        };

        root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        AddPathRow(root, 0, "Vault-Datei (.vl3) / Vault file (.vl3)", _inputPathTextBox, "Auswaehlen... / Browse...", BrowseInputFile);
        AddPathRow(root, 1, "Zielordner / Output folder", _outputPathTextBox, "Ordner... / Folder...", BrowseOutputFolder);
        AddPasswordRow(root, 2);
        AddOptionsRow(root, 3);
        AddActionRow(root, 4);
        AddStatusRow(root, 5);
        AddLogHeader(root, 6);

        root.Controls.Add(_logTextBox, 0, 7);
        root.SetColumnSpan(_logTextBox, 3);

        Controls.Add(root);
    }

    private static void AddPathRow(
        TableLayoutPanel root,
        int row,
        string label,
        TextBox textBox,
        string buttonText,
        EventHandler clickHandler)
    {
        var labelControl = new Label
        {
            Text = label,
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 8, 8, 8)
        };

        var button = new Button
        {
            Text = buttonText,
            AutoSize = true,
            Margin = new Padding(8, 4, 0, 4)
        };
        button.Click += clickHandler;

        textBox.Margin = new Padding(0, 4, 0, 4);

        root.Controls.Add(labelControl, 0, row);
        root.Controls.Add(textBox, 1, row);
        root.Controls.Add(button, 2, row);
    }

    private void AddPasswordRow(TableLayoutPanel root, int row)
    {
        var label = new Label
        {
            Text = "Passwort (optional) / Password (optional)",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 8, 8, 8)
        };

        var rightPanel = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            Dock = DockStyle.Fill,
            WrapContents = false,
            Margin = new Padding(8, 0, 0, 0)
        };
        rightPanel.Controls.Add(_showPasswordCheckBox);

        root.Controls.Add(label, 0, row);
        root.Controls.Add(_passwordTextBox, 1, row);
        root.Controls.Add(rightPanel, 2, row);
    }

    private void AddOptionsRow(TableLayoutPanel root, int row)
    {
        var optionsPanel = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 6, 0, 6)
        };

        optionsPanel.Controls.Add(_forceUnencryptedCheckBox);
        optionsPanel.Controls.Add(_clearOutputCheckBox);
        optionsPanel.Controls.Add(_includeRootCheckBox);
        optionsPanel.Controls.Add(_prefixSiblingNamesCheckBox);
        optionsPanel.Controls.Add(_leafFoldersCheckBox);
        optionsPanel.Controls.Add(_includeMetadataCheckBox);
        optionsPanel.Controls.Add(_copyImagesCheckBox);

        root.Controls.Add(optionsPanel, 0, row);
        root.SetColumnSpan(optionsPanel, 3);
    }

    private void AddActionRow(TableLayoutPanel root, int row)
    {
        var panel = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 6, 0, 6)
        };

        panel.Controls.Add(_runButton);
        panel.Controls.Add(_openOutputButton);
        panel.Controls.Add(_clearLogButton);

        root.Controls.Add(panel, 0, row);
        root.SetColumnSpan(panel, 3);
    }

    private void AddStatusRow(TableLayoutPanel root, int row)
    {
        var panel = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 6, 0, 6)
        };

        panel.Controls.Add(new Label
        {
            Text = "Status / Status:",
            AutoSize = true,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Margin = new Padding(0, 3, 8, 3)
        });
        panel.Controls.Add(_statusLabel);

        root.Controls.Add(panel, 0, row);
        root.SetColumnSpan(panel, 3);
    }

    private static void AddLogHeader(TableLayoutPanel root, int row)
    {
        var label = new Label
        {
            Text = "Logausgabe / Log output",
            AutoSize = true,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Margin = new Padding(0, 6, 0, 4)
        };

        root.Controls.Add(label, 0, row);
        root.SetColumnSpan(label, 3);
    }

    private void WireEvents()
    {
        _showPasswordCheckBox.CheckedChanged += (_, _) =>
            _passwordTextBox.UseSystemPasswordChar = !_showPasswordCheckBox.Checked;

        _runButton.Click += async (_, _) => await RunConversionAsync();
        _openOutputButton.Click += (_, _) => OpenOutputFolder();
        _clearLogButton.Click += (_, _) => _logTextBox.Clear();
    }

    private void BrowseInputFile(object? sender, EventArgs e)
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Vault-Datei auswaehlen / Select vault file",
            Filter = "Vault3 files (*.vl3)|*.vl3|SQLite files (*.db;*.sqlite;*.vl3)|*.db;*.sqlite;*.vl3|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        _inputPathTextBox.Text = dialog.FileName;

        if (string.IsNullOrWhiteSpace(_outputPathTextBox.Text))
        {
            var dir = Path.GetDirectoryName(dialog.FileName) ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var baseName = Path.GetFileNameWithoutExtension(dialog.FileName);
            _outputPathTextBox.Text = Path.Combine(dir, baseName + "_md");
        }

        AppendLog($"Input gesetzt / Input set: {dialog.FileName}");
    }

    private void BrowseOutputFolder(object? sender, EventArgs e)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Zielordner fuer den Markdown-Export waehlen / Select output folder for Markdown export",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };

        if (Directory.Exists(_outputPathTextBox.Text))
        {
            dialog.SelectedPath = _outputPathTextBox.Text;
        }

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        _outputPathTextBox.Text = dialog.SelectedPath;
        AppendLog($"Zielordner gesetzt / Output folder set: {dialog.SelectedPath}");
    }

    private async Task RunConversionAsync()
    {
        if (_isRunning)
        {
            return;
        }

        var inputPath = _inputPathTextBox.Text.Trim();
        var outputPath = _outputPathTextBox.Text.Trim();

        if (!File.Exists(inputPath))
        {
            MessageBox.Show(this, "Bitte eine gueltige Vault-Datei waehlen. / Please select a valid vault file.", "Eingabe fehlt / Missing input", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (string.IsNullOrWhiteSpace(outputPath))
        {
            MessageBox.Show(this, "Bitte einen Zielordner angeben. / Please provide an output folder.", "Eingabe fehlt / Missing input", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var password = string.IsNullOrWhiteSpace(_passwordTextBox.Text)
            ? null
            : _passwordTextBox.Text;

        var options = new ConverterOptions
        {
            ForceUnencrypted = _forceUnencryptedCheckBox.Checked,
            ClearOutputDirectory = _clearOutputCheckBox.Checked,
            IncludeRootNode = _includeRootCheckBox.Checked,
            PrefixSiblingNames = _prefixSiblingNamesCheckBox.Checked,
            LeafNodesAsFilesInParent = !_leafFoldersCheckBox.Checked,
            IncludeMetadata = _includeMetadataCheckBox.Checked,
            CopyImages = _copyImagesCheckBox.Checked,
            Log = AppendLog
        };

        _isRunning = true;
        SetInteractiveState(isEnabled: false);
        SetStatus("Konvertierung laeuft... / Converting...", Color.DarkBlue);
        AppendLog("Konvertierung gestartet. / Conversion started.");

        try
        {
            await Task.Run(() =>
            {
                var converter = new Vault3Converter();
                converter.Convert(inputPath, outputPath, password, options);
            });

            SetStatus("Fertig / Done", Color.DarkGreen);
            AppendLog("Export abgeschlossen. / Export finished.");
            _openOutputButton.Enabled = Directory.Exists(outputPath);
        }
        catch (Exception ex)
        {
            SetStatus("Fehler / Error", Color.DarkRed);
            AppendLog("Fehler / Error: " + ex.Message);
            AppendLog(ex.ToString());
            MessageBox.Show(this, ex.Message, "Konvertierung fehlgeschlagen / Conversion failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _isRunning = false;
            SetInteractiveState(isEnabled: true);
            _openOutputButton.Enabled = Directory.Exists(_outputPathTextBox.Text);
        }
    }

    private void SetInteractiveState(bool isEnabled)
    {
        _inputPathTextBox.Enabled = isEnabled;
        _outputPathTextBox.Enabled = isEnabled;
        _passwordTextBox.Enabled = isEnabled;

        _forceUnencryptedCheckBox.Enabled = isEnabled;
        _clearOutputCheckBox.Enabled = isEnabled;
        _includeRootCheckBox.Enabled = isEnabled;
        _prefixSiblingNamesCheckBox.Enabled = isEnabled;
        _leafFoldersCheckBox.Enabled = isEnabled;
        _includeMetadataCheckBox.Enabled = isEnabled;
        _copyImagesCheckBox.Enabled = isEnabled;
        _showPasswordCheckBox.Enabled = isEnabled;

        _runButton.Enabled = isEnabled;
        _clearLogButton.Enabled = isEnabled;
    }

    private void SetStatus(string text, Color color)
    {
        _statusLabel.Text = text;
        _statusLabel.ForeColor = color;
    }

    private void OpenOutputFolder()
    {
        var outputPath = _outputPathTextBox.Text.Trim();

        if (!Directory.Exists(outputPath))
        {
            MessageBox.Show(this, "Der Zielordner existiert noch nicht. / Output folder does not exist yet.", "Ordner fehlt / Folder missing", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = outputPath,
            UseShellExecute = true
        });
    }

    private void AppendLog(string message)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(new Action<string>(AppendLog), message);
            return;
        }

        var line = $"[{DateTime.Now:HH:mm:ss}] {message}";
        _logTextBox.AppendText(line + Environment.NewLine);
    }
}


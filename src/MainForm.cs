using System.Diagnostics;

namespace UnzipAnyway;

public sealed class MainForm : Form
{
    private readonly Label _drop;
    private readonly TextBox _log;
    private readonly CheckBox _openAfter;

    // このセッションで正しかったパスワード。同じパスワードの zip を続けて展開するときに再入力を省く（メモリ上のみ）
    private readonly List<string> _sessionPasswords = new();

    public MainForm(string[] initialFiles)
    {
        Text = "UnzipAnyway - zip 展開ツール";
        Width = 760;
        Height = 480;
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;
        Font = new Font("Yu Gothic UI", 10f);
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);

        _drop = new Label
        {
            Dock = DockStyle.Top,
            Height = 110,
            Text = "ここに zip ファイルをドラッグ＆ドロップ\n（クリックでファイルを選択）",
            TextAlign = ContentAlignment.MiddleCenter,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Color.FromArgb(240, 246, 255),
            Font = new Font("Yu Gothic UI", 13f),
            Cursor = Cursors.Hand,
        };
        _drop.Click += (_, _) => PickFiles();

        _openAfter = new CheckBox
        {
            Dock = DockStyle.Top,
            Height = 32,
            Text = "展開後にフォルダを開く",
            Checked = true,
            Padding = new Padding(6, 0, 0, 0),
        };

        _log = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            Font = new Font("BIZ UDGothic", 9.5f),
        };

        Controls.Add(_log);
        Controls.Add(_openAfter);
        Controls.Add(_drop);

        DragEnter += (_, e) =>
        {
            if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true) e.Effect = DragDropEffects.Copy;
        };
        DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] files) Run(files);
        };

        if (initialFiles.Length > 0) Shown += (_, _) => Run(initialFiles);
    }

    private void PickFiles()
    {
        using var dlg = new OpenFileDialog { Filter = "zip ファイル (*.zip)|*.zip|すべてのファイル (*.*)|*.*", Multiselect = true };
        if (dlg.ShowDialog(this) == DialogResult.OK) Run(dlg.FileNames);
    }

    private async void Run(string[] files)
    {
        _drop.Enabled = false;
        AllowDrop = false;
        try
        {
            foreach (var file in files)
            {
                Log($"■ {file}");
                try
                {
                    string? used = null;
                    var result = await Task.Run(() => Extractor.Extract(
                        file,
                        m => BeginInvoke(() => Log(m)),
                        _sessionPasswords.ToArray(),
                        retry => Invoke(() => AskPassword(file, retry)),
                        out used));
                    if (used != null && !_sessionPasswords.Contains(used)) _sessionPasswords.Insert(0, used);
                    Log($"完了: {result.Files} ファイルを展開しました" +
                        (result.Warnings.Count > 0 ? $"（警告 {result.Warnings.Count} 件）" : ""));
                    if (_openAfter.Checked)
                        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{result.Destination}\"") { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    Log($"エラー: {ex.Message}");
                }
                Log("");
            }
        }
        finally
        {
            _drop.Enabled = true;
            AllowDrop = true;
        }
    }

    private string? AskPassword(string zipPath, bool retry)
    {
        using var dlg = new PasswordDialog(Path.GetFileName(zipPath), retry);
        return dlg.ShowDialog(this) == DialogResult.OK ? dlg.Password : null;
    }

    private void Log(string message) => _log.AppendText(message + Environment.NewLine);
}

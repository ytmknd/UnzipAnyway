namespace UnzipAnyway;

public sealed class PasswordDialog : Form
{
    private readonly TextBox _password;

    public string Password => _password.Text;

    public PasswordDialog(string zipName, bool retry)
    {
        Text = "パスワードの入力";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Yu Gothic UI", 10f);

        var layout = new TableLayoutPanel
        {
            AutoSize = true,
            ColumnCount = 1,
            Padding = new Padding(14),
            Dock = DockStyle.Fill,
        };

        var message = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(460, 0),
            Text = (retry ? "パスワードが違います。もう一度入力してください。\n\n" : "") +
                   $"「{zipName}」はパスワードで保護されています。",
            ForeColor = retry ? Color.Firebrick : SystemColors.ControlText,
            Margin = new Padding(0, 0, 0, 8),
        };

        _password = new TextBox { Width = 460, UseSystemPasswordChar = true };

        var show = new CheckBox { Text = "パスワードを表示する", AutoSize = true, Margin = new Padding(0, 6, 0, 10) };
        show.CheckedChanged += (_, _) => _password.UseSystemPasswordChar = !show.Checked;

        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Width = 90 };
        var cancel = new Button { Text = "キャンセル", DialogResult = DialogResult.Cancel, Width = 90 };
        var buttons = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);

        layout.Controls.Add(message);
        layout.Controls.Add(_password);
        layout.Controls.Add(show);
        layout.Controls.Add(buttons);
        Controls.Add(layout);

        AcceptButton = ok;
        CancelButton = cancel;
        Shown += (_, _) => _password.Focus();
    }
}

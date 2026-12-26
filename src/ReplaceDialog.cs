// src/ReplaceDialog.cs
using System.Drawing;

namespace UaSwitch;

/// <summary>Вікно «Додати в автозаміну»: помилка → правильний текст. Відкривається з меню іконки.</summary>
internal sealed class ReplaceDialog : Form
{
    private readonly TextBox _wrong = new() { Width = 300 }, _right = new() { Width = 300 };

    public string Wrong => _wrong.Text.Trim();
    public string Right => _right.Text.Trim();

    public ReplaceDialog(string wrong)
    {
        Text = "UaSwitch — додати в автозаміну";
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        _wrong.Text = wrong;
        var ok = new Button { Text = "Додати", Size = new Size(110, 32), DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Скасувати", Size = new Size(110, 32), DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 12, 0, 0) };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);

        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true };
        flow.Controls.Add(new Label { Text = "Помилка (одне слово, без пробілів):", AutoSize = true, Margin = new Padding(3, 0, 3, 3) });
        flow.Controls.Add(_wrong);
        flow.Controls.Add(new Label { Text = "Правильно:", AutoSize = true, Margin = new Padding(3, 10, 3, 3) });
        flow.Controls.Add(_right);
        flow.Controls.Add(buttons);
        Controls.Add(flow);
        AcceptButton = ok;
        CancelButton = cancel;

        void Validate() => ok.Enabled = Wrong.Length > 0 && Right.Length > 0 && !Wrong.Any(char.IsWhiteSpace) && Wrong != Right;
        _wrong.TextChanged += (_, _) => Validate();
        _right.TextChanged += (_, _) => Validate();
        Validate();
        Shown += (_, _) => { Activate(); (Wrong.Length > 0 ? _right : _wrong).Focus(); };
        Theme.Apply(this);
    }
}

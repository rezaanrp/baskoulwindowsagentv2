namespace SqlMultiDbRunner;

internal static class Theme
{
    public static readonly Color Background = Color.FromArgb(244, 247, 251);
    public static readonly Color Surface = Color.White;
    public static readonly Color Ink = Color.FromArgb(26, 39, 57);
    public static readonly Color Muted = Color.FromArgb(104, 119, 139);
    public static readonly Color Border = Color.FromArgb(221, 229, 237);
    public static readonly Color Accent = Color.FromArgb(12, 124, 126);
    public static readonly Color AccentSoft = Color.FromArgb(230, 247, 245);
    public static readonly Color Error = Color.FromArgb(181, 57, 66);

    public static Button Button(string text, bool primary = false)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new Size(108, 36),
            Padding = new Padding(12, 0, 12, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Accent : Surface,
            ForeColor = primary ? Color.White : Ink,
            Font = new Font("Segoe UI", 9, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(4)
        };
        button.FlatAppearance.BorderColor = primary ? Accent : Border;
        button.FlatAppearance.BorderSize = 1;
        return button;
    }

    public static Label Label(string text, bool title = false)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,
            ForeColor = title ? Ink : Muted,
            Font = title ? new Font("Segoe UI", 11, FontStyle.Bold) : new Font("Segoe UI", 9),
            TextAlign = ContentAlignment.MiddleRight
        };
    }

    public static TextBox Input(bool password = false)
    {
        return new TextBox
        {
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 10),
            RightToLeft = RightToLeft.No,
            UseSystemPasswordChar = password,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 7)
        };
    }
}

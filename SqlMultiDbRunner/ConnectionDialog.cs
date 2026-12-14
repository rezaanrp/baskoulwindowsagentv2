using Microsoft.Data.SqlClient;

namespace SqlMultiDbRunner;

internal sealed class ConnectionDialog : Form
{
    private readonly TextBox server = Theme.Input();
    private readonly TextBox instance = Theme.Input();
    private readonly TextBox initialDatabase = Theme.Input();
    private readonly ComboBox authentication = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Font = new Font("Segoe UI", 10), Margin = new Padding(0, 4, 0, 7) };
    private readonly TextBox user = Theme.Input();
    private readonly TextBox password = Theme.Input(password: true);
    private readonly CheckBox encrypt = new() { Text = "رمزنگاری ارتباط (Encrypt)", Checked = true, AutoSize = true, ForeColor = Theme.Ink };
    private readonly CheckBox trustCertificate = new() { Text = "پذیرش گواهی سرور (TrustServerCertificate)", Checked = true, AutoSize = true, ForeColor = Theme.Ink };
    private readonly CheckBox remember = new() { Text = "ذخیرهٔ مشخصات اتصال و رمز برای دفعات بعد", Checked = true, AutoSize = true, ForeColor = Theme.Ink };
    private readonly Label error = new() { AutoSize = true, ForeColor = Theme.Error, MaximumSize = new Size(410, 0) };

    public string ConnectionString { get; private set; } = "";
    public string ServerDisplay { get; private set; } = "";
    public bool RememberConnection => remember.Checked;

    public ConnectionDialog(string? previousConnectionString)
    {
        Text = "اتصال به SQL Server";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(495, 640);
        BackColor = Theme.Background;
        Font = new Font("Segoe UI", 9);
        RightToLeft = RightToLeft.Yes;

        var card = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Surface,
            Padding = new Padding(24, 18, 24, 18),
            ColumnCount = 1,
            RowCount = 16
        };
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 47));
        for (int i = 0; i < 6; i++)
        {
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        }
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(card);

        var heading = Theme.Label("مشخصات اتصال را وارد کنید", title: true);
        heading.Font = new Font("Segoe UI", 15, FontStyle.Bold);
        card.Controls.Add(heading, 0, 0);
        AddField(card, 1, "آدرس یا نام سرور", server);
        AddField(card, 3, "نام instance (اختیاری)", instance);
        AddField(card, 5, "دیتابیس اولیه (اختیاری، مانند Central_Master)", initialDatabase);
        authentication.Items.AddRange(["ورود SQL Server", "ورود Windows"]);
        authentication.SelectedIndex = 0;
        AddField(card, 7, "نوع ورود", authentication);
        AddField(card, 9, "نام کاربری", user);
        AddField(card, 11, "رمز عبور", password);
        var options = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        options.Controls.Add(encrypt);
        options.Controls.Add(trustCertificate);
        card.Controls.Add(options, 0, 13);
        card.Controls.Add(remember, 0, 14);
        var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.Controls.Add(error, 0, 0);
        var buttons = new FlowLayoutPanel { Size = new Size(238, 44), FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        var connect = Theme.Button("اتصال", true);
        var cancel = Theme.Button("انصراف");
        connect.Click += (_, _) => Accept();
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        buttons.Controls.Add(connect);
        buttons.Controls.Add(cancel);
        bottom.Controls.Add(buttons, 1, 0);
        card.Controls.Add(bottom, 0, 15);
        AcceptButton = connect;
        CancelButton = cancel;

        authentication.SelectedIndexChanged += (_, _) =>
        {
            var sqlLogin = authentication.SelectedIndex == 0;
            user.Enabled = sqlLogin;
            password.Enabled = sqlLogin;
        };

        if (!string.IsNullOrWhiteSpace(previousConnectionString))
        {
            var builder = new SqlConnectionStringBuilder(previousConnectionString);
            var dataSource = builder.DataSource;
            var slash = dataSource.IndexOf('\\');
            server.Text = slash >= 0 ? dataSource[..slash] : dataSource;
            instance.Text = slash >= 0 ? dataSource[(slash + 1)..] : "";
            initialDatabase.Text = builder.InitialCatalog;
            authentication.SelectedIndex = builder.IntegratedSecurity ? 1 : 0;
            user.Text = builder.UserID;
            password.Text = builder.Password;
            encrypt.Checked = builder.Encrypt != SqlConnectionEncryptOption.Optional;
            trustCertificate.Checked = builder.TrustServerCertificate;
        }
    }

    private static void AddField(TableLayoutPanel panel, int labelRow, string label, Control input)
    {
        panel.Controls.Add(Theme.Label(label), 0, labelRow);
        panel.Controls.Add(input, 0, labelRow + 1);
    }

    private void Accept()
    {
        error.Text = "";
        var host = server.Text.Trim();
        var instanceName = instance.Text.Trim();
        if (host.Length == 0) { error.Text = "آدرس سرور را وارد کنید."; server.Focus(); return; }
        if (host.Contains('\\') && instanceName.Length > 0) { error.Text = "نام instance را فقط در یکی از دو کادر وارد کنید."; return; }
        if (authentication.SelectedIndex == 0 && user.Text.Trim().Length == 0) { error.Text = "نام کاربری SQL Server را وارد کنید."; user.Focus(); return; }
        try
        {
            var dataSource = instanceName.Length == 0 ? host : host + "\\" + instanceName;
            var builder = new SqlConnectionStringBuilder
            {
                DataSource = dataSource,
                InitialCatalog = initialDatabase.Text.Trim(),
                IntegratedSecurity = authentication.SelectedIndex == 1,
                Encrypt = encrypt.Checked ? SqlConnectionEncryptOption.Mandatory : SqlConnectionEncryptOption.Optional,
                TrustServerCertificate = trustCertificate.Checked,
                ConnectTimeout = 15,
                ApplicationName = "SqlMultiDbRunner"
            };
            if (!builder.IntegratedSecurity)
            {
                builder.UserID = user.Text.Trim();
                builder.Password = password.Text;
            }
            ConnectionString = builder.ConnectionString;
            ServerDisplay = dataSource;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex) { error.Text = ex.Message; }
    }
}

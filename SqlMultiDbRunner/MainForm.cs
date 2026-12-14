using System.Data;
using Microsoft.Data.SqlClient;

namespace SqlMultiDbRunner;

internal sealed class MainForm : Form
{
    private const int MaxDisplayedRows = 2000;
    private readonly CheckedListBox databases = new()
    {
        Dock = DockStyle.Fill,
        CheckOnClick = true,
        BorderStyle = BorderStyle.None,
        BackColor = Theme.Surface,
        ForeColor = Theme.Ink,
        Font = new Font("Segoe UI", 10),
        IntegralHeight = false
    };
    private readonly TextBox query = new()
    {
        Dock = DockStyle.Fill,
        Multiline = true,
        AcceptsTab = true,
        ScrollBars = ScrollBars.Both,
        WordWrap = false,
        BorderStyle = BorderStyle.None,
        BackColor = Theme.Surface,
        ForeColor = Theme.Ink,
        Font = new Font("Consolas", 11),
        RightToLeft = RightToLeft.No
    };
    private readonly TabControl results = new() { Dock = DockStyle.Fill };
    private readonly Button connectButton = Theme.Button("اتصال به سرور", true);
    private readonly Button runButton = Theme.Button("اجرای کوئری", true);
    private readonly Button cancelButton = Theme.Button("لغو");
    private readonly Label connectionLabel = Theme.Label("هنوز به سروری متصل نشده‌اید.");
    private readonly Label databaseCount = Theme.Label("دیتابیس‌ها");
    private readonly CheckBox misGroup = new() { Text = "انتخاب دیتابیس‌های MIS_", AutoSize = true, ForeColor = Theme.Ink, Font = new Font("Segoe UI", 9) };
    private readonly CheckBox centralGroup = new() { Text = "انتخاب دیتابیس‌های Central_", AutoSize = true, ForeColor = Theme.Ink, Font = new Font("Segoe UI", 9) };
    private readonly Label status = Theme.Label("برای شروع، مشخصات اتصال را وارد کنید.");
    private readonly ProgressBar progress = new() { Dock = DockStyle.Fill, Minimum = 0, Maximum = 1, Value = 0, Style = ProgressBarStyle.Continuous, Margin = new Padding(5, 7, 5, 7) };
    private readonly Label progressLabel = Theme.Label("۰ از ۰");
    private readonly NumericUpDown timeoutBox = new() { Minimum = 1, Maximum = 3600, Value = 120, Width = 68, Font = new Font("Segoe UI", 9) };
    private CancellationTokenSource? operation;
    private string? connectionString;
    private bool updatingGroupChecks;
    private Control? databasePanel;

    public MainForm()
    {
        Text = "SqlMultiDbRunner | اجرای کوئری روی چند دیتابیس";
        Width = 1300;
        Height = 850;
        MinimumSize = new Size(900, 610);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Background;
        Font = new Font("Segoe UI", 9);
        RightToLeft = RightToLeft.Yes;
        runButton.Enabled = false;
        cancelButton.Enabled = false;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 3, RightToLeft = RightToLeft.No };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
        Controls.Add(root);

        var header = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Theme.Ink, Padding = new Padding(20, 12, 20, 12), ColumnCount = 2, RowCount = 1, RightToLeft = RightToLeft.Yes };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var heading = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        heading.RowStyles.Add(new RowStyle(SizeType.Absolute, 33));
        heading.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        heading.Controls.Add(new Label { Text = "اجرای کوئری روی چند دیتابیس", ForeColor = Color.White, Font = new Font("Segoe UI", 16, FontStyle.Bold), AutoSize = true }, 0, 0);
        connectionLabel.ForeColor = Color.FromArgb(193, 207, 221);
        connectionLabel.AutoEllipsis = true;
        connectionLabel.Dock = DockStyle.Fill;
        heading.Controls.Add(connectionLabel, 0, 1);
        header.Controls.Add(heading, 0, 0);
        header.Controls.Add(connectButton, 1, 0);
        root.Controls.Add(header, 0, 0);

        var mainLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, RightToLeft = RightToLeft.No };
        mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 255));
        mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.Controls.Add(mainLayout, 0, 1);
        var dbCard = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(12), ColumnCount = 1, RowCount = 4, RightToLeft = RightToLeft.Yes };
        databasePanel = dbCard;
        dbCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
        dbCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 65));
        dbCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        dbCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        databaseCount.Font = new Font("Segoe UI", 11, FontStyle.Bold);
        databaseCount.ForeColor = Theme.Ink;
        databaseCount.Dock = DockStyle.Fill;
        dbCard.Controls.Add(databaseCount, 0, 0);
        var groups = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        groups.Controls.Add(misGroup);
        groups.Controls.Add(centralGroup);
        dbCard.Controls.Add(groups, 0, 1);
        dbCard.Controls.Add(databases, 0, 2);
        var selectRow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        var allButton = Theme.Button("انتخاب همه");
        var noneButton = Theme.Button("حذف انتخاب");
        allButton.AutoSize = false;
        noneButton.AutoSize = false;
        allButton.MinimumSize = Size.Empty;
        noneButton.MinimumSize = Size.Empty;
        allButton.Size = new Size(98, 34);
        noneButton.Size = new Size(98, 34);
        allButton.Click += (_, _) => SetAllChecked(true);
        noneButton.Click += (_, _) => SetAllChecked(false);
        selectRow.Controls.Add(allButton);
        selectRow.Controls.Add(noneButton);
        dbCard.Controls.Add(selectRow, 0, 3);
        var dbHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 12, 6, 0) };
        dbHost.Controls.Add(dbCard);
        mainLayout.Controls.Add(dbHost, 0, 0);

        var rightSplit = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 295, BackColor = Theme.Background, RightToLeft = RightToLeft.No };
        var contentHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(6, 12, 0, 0) };
        contentHost.Controls.Add(rightSplit);
        mainLayout.Controls.Add(contentHost, 1, 0);

        var editorCard = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(16, 12, 16, 10), ColumnCount = 1, RowCount = 3, RightToLeft = RightToLeft.Yes };
        editorCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        editorCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        editorCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        editorCard.Controls.Add(Theme.Label("متن کوئری T-SQL", title: true), 0, 0);
        editorCard.Controls.Add(query, 0, 1);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        actions.Controls.Add(runButton);
        actions.Controls.Add(cancelButton);
        var timeoutLabel = Theme.Label("مهلت هر دیتابیس (ثانیه):");
        timeoutLabel.Margin = new Padding(14, 11, 3, 0);
        actions.Controls.Add(timeoutLabel);
        timeoutBox.Margin = new Padding(3, 8, 0, 0);
        actions.Controls.Add(timeoutBox);
        editorCard.Controls.Add(actions, 0, 2);
        rightSplit.Panel1.Controls.Add(editorCard);

        var resultCard = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(16, 10, 16, 10), ColumnCount = 1, RowCount = 2, RightToLeft = RightToLeft.Yes };
        resultCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        resultCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        resultCard.Controls.Add(Theme.Label("نتایج هر دیتابیس", title: true), 0, 0);
        resultCard.Controls.Add(results, 0, 1);
        rightSplit.Panel2.Padding = new Padding(0, 10, 0, 0);
        rightSplit.Panel2.Controls.Add(resultCard);

        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 0), ColumnCount = 3, RowCount = 1 };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 235));
        status.Dock = DockStyle.Fill;
        status.TextAlign = ContentAlignment.MiddleRight;
        progressLabel.Dock = DockStyle.Fill;
        progressLabel.TextAlign = ContentAlignment.MiddleCenter;
        footer.Controls.Add(status, 0, 0);
        footer.Controls.Add(progressLabel, 1, 0);
        footer.Controls.Add(progress, 2, 0);
        root.Controls.Add(footer, 0, 2);

        connectButton.Click += async (_, _) => await ConnectAsync();
        runButton.Click += async (_, _) => await RunAsync();
        cancelButton.Click += (_, _) => operation?.Cancel();
        databases.ItemCheck += (_, e) =>
        {
            if (e.NewValue == CheckState.Checked && databases.Items[e.Index] is DatabaseItem item && item.Result == "موفق")
            {
                item.Result = null;
                databases.Invalidate();
            }
            BeginInvoke((Action)(() => { UpdateRunButton(); SyncGroupChecks(); }));
        };
        misGroup.CheckedChanged += (_, _) => { if (!updatingGroupChecks) SetPrefixChecked("MIS_", misGroup.Checked); };
        centralGroup.CheckedChanged += (_, _) => { if (!updatingGroupChecks) SetPrefixChecked("Central_", centralGroup.Checked); };
    }

    private void UpdateRunButton() => runButton.Enabled = operation is null && connectionString is not null && databases.CheckedItems.Count > 0;

    private void SetAllChecked(bool value)
    {
        for (int i = 0; i < databases.Items.Count; i++) databases.SetItemChecked(i, value);
        SyncGroupChecks();
    }

    private void SetPrefixChecked(string prefix, bool value)
    {
        for (int i = 0; i < databases.Items.Count; i++)
            if (databases.Items[i] is DatabaseItem item && item.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                databases.SetItemChecked(i, value);
        UpdateRunButton();
    }

    private void SyncGroupChecks()
    {
        updatingGroupChecks = true;
        try
        {
            misGroup.Checked = IsPrefixFullyChecked("MIS_");
            centralGroup.Checked = IsPrefixFullyChecked("Central_");
        }
        finally { updatingGroupChecks = false; }
    }

    private bool IsPrefixFullyChecked(string prefix)
    {
        var found = false;
        for (int i = 0; i < databases.Items.Count; i++)
        {
            if (databases.Items[i] is not DatabaseItem item || !item.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            found = true;
            if (!databases.GetItemChecked(i)) return false;
        }
        return found;
    }

    private async Task ConnectAsync()
    {
        if (operation is not null) return;
        string? previous = connectionString;
        if (previous is null)
        {
            try { previous = ConnectionSettingsStore.Load(); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "اطلاعات اتصال ذخیره‌شده خوانده نشد: " + ex.Message, "خطای تنظیمات", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        using var dialog = new ConnectionDialog(previous);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        operation = new CancellationTokenSource();
        var token = operation.Token;
        connectButton.Enabled = false;
        runButton.Enabled = false;
        cancelButton.Enabled = true;
        databases.Items.Clear();
        connectionString = null;
        databaseCount.Text = "دیتابیس‌ها";
        connectionLabel.Text = "در حال اتصال به " + dialog.ServerDisplay + " ...";
        status.Text = "در حال دریافت دیتابیس‌های قابل دسترس...";
        try
        {
            var names = new List<string>();
            await using var connection = new SqlConnection(dialog.ConnectionString);
            await connection.OpenAsync(token);
            await using var command = new SqlCommand("SELECT name FROM sys.databases WHERE state = 0 AND HAS_DBACCESS(name) = 1 ORDER BY name", connection) { CommandTimeout = (int)timeoutBox.Value };
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) names.Add(reader.GetString(0));
            foreach (var name in names) databases.Items.Add(new DatabaseItem(name), false);
            SyncGroupChecks();
            connectionString = dialog.ConnectionString;
            connectionLabel.Text = "متصل به " + dialog.ServerDisplay;
            databaseCount.Text = $"دیتابیس‌ها ({names.Count})";
            status.Text = $"اتصال برقرار شد. {names.Count} دیتابیس قابل دسترس پیدا شد.";
            try
            {
                if (dialog.RememberConnection) ConnectionSettingsStore.Save(dialog.ConnectionString);
                else ConnectionSettingsStore.Delete();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "اتصال برقرار شد، اما تنظیمات ذخیره نشد: " + ex.Message, "خطای ذخیره‌سازی", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        catch (OperationCanceledException)
        {
            connectionLabel.Text = "اتصال لغو شد.";
            status.Text = "دریافت لیست لغو شد.";
        }
        catch (SqlException ex) when (ex.Number is 18456 or 4060)
        {
            connectionLabel.Text = "اتصال برقرار نشد.";
            status.Text = "ورود SQL Server رد شد. نام کاربری، رمز و دیتابیس اولیه را بررسی کنید.";
            MessageBox.Show(this, "ورود به SQL Server رد شد. مشخصات کاربر و دیتابیس اولیه را با اتصال موفق در SSMS مقایسه کنید.\n\n" + ex.Message, "خطای ورود", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception ex)
        {
            connectionLabel.Text = "اتصال برقرار نشد.";
            status.Text = "اتصال ناموفق بود. مشخصات سرور و دسترسی را بررسی کنید.";
            MessageBox.Show(this, ex.Message, "خطای اتصال", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            operation.Dispose();
            operation = null;
            connectButton.Enabled = true;
            cancelButton.Enabled = false;
            UpdateRunButton();
        }
    }

    private async Task RunAsync()
    {
        if (operation is not null || connectionString is null) return;
        var selected = databases.CheckedItems.Cast<DatabaseItem>().ToArray();
        var sql = query.Text;
        if (selected.Length == 0 || string.IsNullOrWhiteSpace(sql))
        {
            MessageBox.Show(this, "حداقل یک دیتابیس و یک کوئری انتخاب کنید.", "ورودی ناقص", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        operation = new CancellationTokenSource();
        var token = operation.Token;
        connectButton.Enabled = false;
        runButton.Enabled = false;
        cancelButton.Enabled = true;
        databasePanel!.Enabled = false;
        results.TabPages.Clear();
        progress.Maximum = selected.Length;
        progress.Value = 0;
        progressLabel.Text = $"۰ از {selected.Length}";
        foreach (var item in selected) item.Result = null;
        databases.Refresh();
        var succeeded = 0;
        var failed = 0;
        try
        {
            foreach (var item in selected)
            {
                token.ThrowIfCancellationRequested();
                var name = item.Name;
                status.Text = $"در حال اجرا: {name} ({succeeded + failed + 1}/{selected.Length})";
                var page = new TabPage(name) { BackColor = Theme.Surface };
                results.TabPages.Add(page);
                results.SelectedTab = page;
                try
                {
                    var builder = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = name };
                    await using var connection = new SqlConnection(builder.ConnectionString);
                    await connection.OpenAsync(token);
                    await using var command = new SqlCommand(sql, connection) { CommandTimeout = (int)timeoutBox.Value };
                    await using var reader = await command.ExecuteReaderAsync(token);
                    var sets = new List<DataTable>();
                    var truncated = new List<bool>();
                    do
                    {
                        if (reader.FieldCount == 0) continue;
                        var table = new DataTable();
                        for (int c = 0; c < reader.FieldCount; c++)
                        {
                            var columnName = reader.GetName(c);
                            if (string.IsNullOrEmpty(columnName)) columnName = $"Column {c + 1}";
                            var uniqueName = columnName;
                            for (int suffix = 2; table.Columns.Contains(uniqueName); suffix++) uniqueName = $"{columnName} ({suffix})";
                            table.Columns.Add(uniqueName, typeof(object));
                        }
                        var count = 0;
                        var overflow = false;
                        while (await reader.ReadAsync(token))
                        {
                            if (count++ >= MaxDisplayedRows) { overflow = true; continue; }
                            var values = new object[reader.FieldCount];
                            reader.GetValues(values);
                            table.Rows.Add(values);
                        }
                        sets.Add(table);
                        truncated.Add(overflow);
                    } while (await reader.NextResultAsync(token));
                    ShowResult(page, sets, truncated, reader.RecordsAffected);
                    succeeded++;
                    item.Result = "موفق";
                    page.Text = name + " - موفق";
                    databases.SetItemChecked(databases.Items.IndexOf(item), false);
                    databases.Refresh();
                }
                catch (OperationCanceledException)
                {
                    ShowMessage(page, "اجرای این دیتابیس لغو شد.");
                    throw;
                }
                catch (Exception ex)
                {
                    if (token.IsCancellationRequested)
                    {
                        ShowMessage(page, "اجرای این دیتابیس لغو شد.");
                        throw new OperationCanceledException(token);
                    }
                    failed++;
                    item.Result = "خطا";
                    page.Text = name + " - خطا";
                    databases.Refresh();
                    ShowMessage(page, "خطا در " + name + Environment.NewLine + ex.Message);
                }
                progress.Value = succeeded + failed;
                progressLabel.Text = $"{progress.Value} از {selected.Length}";
            }
            status.Text = $"پایان اجرا: {succeeded} موفق، {failed} خطا از {selected.Length} دیتابیس.";
        }
        catch (OperationCanceledException)
        {
            status.Text = $"لغو شد. {succeeded} موفق، {failed} خطا؛ دیتابیس‌های باقی‌مانده اجرا نشدند.";
        }
        finally
        {
            operation.Dispose();
            operation = null;
            connectButton.Enabled = true;
            cancelButton.Enabled = false;
            databasePanel!.Enabled = true;
            UpdateRunButton();
            SyncGroupChecks();
        }
    }

    private sealed class DatabaseItem(string name)
    {
        public string Name { get; } = name;
        public string? Result { get; set; }
        public override string ToString() => Result is null ? Name : $"{Name}   •   {Result}";
    }

    private static void ShowResult(TabPage page, List<DataTable> sets, List<bool> truncated, int affected)
    {
        if (sets.Count == 0)
        {
            ShowMessage(page, $"کوئری با موفقیت اجرا شد. تعداد ردیف‌های تحت تأثیر: {affected}.");
            return;
        }
        var tabs = new TabControl { Dock = DockStyle.Fill };
        for (int i = 0; i < sets.Count; i++)
        {
            var resultPage = new TabPage($"نتیجه {i + 1} ({sets[i].Rows.Count} ردیف{(truncated[i] ? "+" : "")})") { BackColor = Theme.Surface };
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
                BackgroundColor = Theme.Surface,
                BorderStyle = BorderStyle.None,
                GridColor = Theme.Border,
                RowHeadersVisible = false,
                EnableHeadersVisualStyles = false,
                ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Theme.AccentSoft, ForeColor = Theme.Ink, Font = new Font("Segoe UI", 9, FontStyle.Bold) },
                DefaultCellStyle = new DataGridViewCellStyle { BackColor = Theme.Surface, ForeColor = Theme.Ink, SelectionBackColor = Theme.AccentSoft, SelectionForeColor = Theme.Ink },
                DataSource = sets[i]
            };
            resultPage.Controls.Add(grid);
            tabs.TabPages.Add(resultPage);
        }
        page.Controls.Add(tabs);
    }

    private static void ShowMessage(TabPage page, string message)
    {
        page.Controls.Clear();
        page.Controls.Add(new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, Text = message, Font = new Font("Segoe UI", 10), BorderStyle = BorderStyle.None, BackColor = Theme.Surface, ForeColor = message.StartsWith("خطا") ? Theme.Error : Theme.Ink });
    }
}

namespace PublishAssistant;

internal sealed class MainForm : Form
{
    private static readonly Color Navy = Color.FromArgb(25, 39, 57);
    private static readonly Color Teal = Color.FromArgb(9, 122, 126);
    private static readonly Color Background = Color.FromArgb(244, 247, 251);
    private static readonly Color Muted = Color.FromArgb(89, 105, 123);
    private readonly PublishProfile profile = PublishProfile.Load();
    private readonly DeploymentEngine engine = new();
    private readonly TextBox packageBox = Input();
    private readonly TextBox targetBox = Input();
    private readonly TextBox protectedBox = Input();
    private readonly Label impactLabel = new() { AutoSize = false, Dock = DockStyle.Fill, ForeColor = Color.FromArgb(143, 75, 21), TextAlign = ContentAlignment.MiddleRight };
    private readonly Label summaryLabel = new() { AutoSize = false, Dock = DockStyle.Fill, ForeColor = Navy, TextAlign = ContentAlignment.MiddleRight };
    private readonly Label statusLabel = new() { AutoSize = false, Dock = DockStyle.Fill, ForeColor = Muted, TextAlign = ContentAlignment.MiddleRight };
    private readonly ProgressBar progressBar = new() { Dock = DockStyle.Fill, Maximum = 1, Style = ProgressBarStyle.Continuous };
    private readonly ListView fileList = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, VirtualMode = true };
    private readonly TextBox logBox = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 9) };
    private readonly Button previewButton = StyledButton("پیش‌نمایش", true);
    private readonly Button deployButton = StyledButton("شروع پابلیش", true);
    private readonly Button rollbackButton = StyledButton("بازگردانی آخرین پابلیش");
    private readonly Button cancelButton = StyledButton("لغو عملیات");
    private DeploymentPlan? currentPlan;
    private CancellationTokenSource? operation;

    public MainForm()
    {
        Text = "PublishAssistant | پابلیش وب‌سایت";
        Width = 1210;
        Height = 790;
        MinimumSize = new Size(850, 620);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Background;
        Font = new Font("Segoe UI", 9);
        RightToLeft = RightToLeft.Yes;
        AllowDrop = true;
        targetBox.Text = profile.TargetPath;
        protectedBox.Text = string.Join("; ", profile.ProtectedPaths);
        deployButton.Enabled = false;
        cancelButton.Enabled = false;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 4, RightToLeft = RightToLeft.No };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 74));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 231));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        Controls.Add(root);

        var header = new Panel { Dock = DockStyle.Fill, BackColor = Navy, Padding = new Padding(22, 9, 22, 8) };
        header.Controls.Add(new Label { Text = "پابلیش وب‌سایت", Dock = DockStyle.Top, Height = 32, ForeColor = Color.White, Font = new Font("Segoe UI", 17, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight });
        header.Controls.Add(new Label { Text = "ZIP را بکشید و رها کنید؛ مقصد را بررسی کنید؛ سپس پیش‌نمایش بگیرید.", Dock = DockStyle.Bottom, Height = 22, ForeColor = Color.FromArgb(190, 206, 218), TextAlign = ContentAlignment.MiddleRight });
        root.Controls.Add(header, 0, 0);

        var formCard = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(16, 9, 16, 8), ColumnCount = 3, RowCount = 5, RightToLeft = RightToLeft.Yes };
        formCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 115));
        formCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        formCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 128));
        formCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        formCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        formCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        formCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
        formCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(formCard, 0, 1);

        formCard.Controls.Add(FieldLabel("فایل ZIP"), 0, 0);
        formCard.Controls.Add(packageBox, 1, 0);
        var browseZip = StyledButton("انتخاب ZIP");
        browseZip.Click += (_, _) => BrowseZip();
        formCard.Controls.Add(browseZip, 2, 0);

        formCard.Controls.Add(FieldLabel("پوشهٔ مقصد"), 0, 1);
        formCard.Controls.Add(targetBox, 1, 1);
        var browseTarget = StyledButton("انتخاب پوشه");
        browseTarget.Click += (_, _) => BrowseTarget();
        formCard.Controls.Add(browseTarget, 2, 1);

        formCard.Controls.Add(FieldLabel("مسیرهای محفوظ"), 0, 2);
        formCard.Controls.Add(protectedBox, 1, 2);
        var protectedHelp = new Label { Text = "جداشده با ;", Dock = DockStyle.Fill, ForeColor = Muted, TextAlign = ContentAlignment.MiddleCenter };
        formCard.Controls.Add(protectedHelp, 2, 2);
        impactLabel.Font = new Font("Segoe UI", 9, FontStyle.Bold);
        formCard.Controls.Add(impactLabel, 0, 3);
        formCard.SetColumnSpan(impactLabel, 3);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
        actions.Controls.Add(previewButton);
        actions.Controls.Add(deployButton);
        actions.Controls.Add(rollbackButton);
        actions.Controls.Add(cancelButton);
        formCard.Controls.Add(actions, 0, 4);
        formCard.SetColumnSpan(actions, 3);

        var lower = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(0, 12, 0, 0) };
        lower.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
        lower.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        summaryLabel.Text = "هنوز پیش‌نمایشی ساخته نشده است.";
        lower.Controls.Add(summaryLabel, 0, 0);
        var tabs = new TabControl { Dock = DockStyle.Fill };
        var filesPage = new TabPage("فایل‌های ZIP");
        var logPage = new TabPage("گزارش عملیات");
        fileList.Columns.Add("عمل", 120);
        fileList.Columns.Add("مسیر نسبی", 680);
        fileList.Columns.Add("حجم", 120);
        fileList.RetrieveVirtualItem += (_, e) =>
        {
            var item = currentPlan!.Files[e.ItemIndex];
            e.Item = new ListViewItem([item.WillOverwrite ? "جایگزینی" : "جدید", item.RelativePath, FormatSize(item.NewLength)]);
        };
        filesPage.Controls.Add(fileList);
        logPage.Controls.Add(logBox);
        tabs.TabPages.Add(filesPage);
        tabs.TabPages.Add(logPage);
        lower.Controls.Add(tabs, 0, 1);
        root.Controls.Add(lower, 0, 2);

        var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RightToLeft = RightToLeft.No };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 285));
        statusLabel.Text = "آماده";
        footer.Controls.Add(statusLabel, 0, 0);
        footer.Controls.Add(progressBar, 1, 0);
        root.Controls.Add(footer, 0, 3);

        packageBox.TextChanged += (_, _) => ClearPlan();
        targetBox.TextChanged += (_, _) => { ClearPlan(); UpdateImpact(); };
        protectedBox.TextChanged += (_, _) => ClearPlan();
        previewButton.Click += async (_, _) => await PreviewAsync();
        deployButton.Click += async (_, _) => await DeployAsync();
        rollbackButton.Click += async (_, _) => await RollbackAsync();
        cancelButton.Click += (_, _) => operation?.Cancel();
        DragEnter += FileDragEnter;
        DragDrop += FileDragDrop;
        packageBox.AllowDrop = true;
        packageBox.DragEnter += FileDragEnter;
        packageBox.DragDrop += FileDragDrop;
        UpdateImpact();
    }

    private static TextBox Input() => new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 10), RightToLeft = RightToLeft.No, Margin = new Padding(5, 7, 5, 5) };
    private static Label FieldLabel(string text) => new() { Text = text, Dock = DockStyle.Fill, ForeColor = Navy, Font = new Font("Segoe UI", 9, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight };

    private static Button StyledButton(string text, bool primary = false)
    {
        var button = new Button { Text = text, AutoSize = true, MinimumSize = new Size(105, 34), FlatStyle = FlatStyle.Flat, BackColor = primary ? Teal : Color.White, ForeColor = primary ? Color.White : Navy, Font = new Font("Segoe UI", 9, FontStyle.Bold), Margin = new Padding(4) };
        button.FlatAppearance.BorderColor = primary ? Teal : Color.FromArgb(216, 225, 233);
        return button;
    }

    private void FileDragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is string[] files && files.Length == 1 && files[0].EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            e.Effect = DragDropEffects.Copy;
    }

    private void FileDragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is string[] files && files.Length == 1 && files[0].EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            packageBox.Text = files[0];
    }

    private void BrowseZip()
    {
        using var dialog = new OpenFileDialog { Filter = "ZIP archive (*.zip)|*.zip", Title = "فایل پابلیش را انتخاب کنید" };
        if (dialog.ShowDialog(this) == DialogResult.OK) packageBox.Text = dialog.FileName;
    }

    private void BrowseTarget()
    {
        using var dialog = new FolderBrowserDialog { Description = "پوشهٔ فیزیکی سایت را انتخاب کنید" };
        if (dialog.ShowDialog(this) == DialogResult.OK) targetBox.Text = dialog.SelectedPath;
    }

    private void ClearPlan()
    {
        currentPlan = null;
        deployButton.Enabled = false;
        fileList.VirtualListSize = 0;
        summaryLabel.Text = "پس از انتخاب ZIP و مقصد، پیش‌نمایش را بزنید.";
    }

    private void UpdateImpact()
    {
        var configuredTarget = Path.TrimEndingDirectorySeparator(profile.TargetPath);
        var chosenTarget = targetBox.Text.Trim().TrimEnd('\\', '/');
        impactLabel.Text = string.Equals(configuredTarget, chosenTarget, StringComparison.OrdinalIgnoreCase)
            ? $"گزارش سرور: این پوشه بین {profile.ExpectedSharedApplications} Application مشترک است؛ پابلیش روی همهٔ آن‌ها اثر می‌گذارد."
            : "مسیر مقصد را با پوشهٔ فیزیکی IIS تطبیق دهید. فایل‌های موجود خارج از ZIP حذف نمی‌شوند.";
    }

    private string[] ExtraProtectedPaths() => protectedBox.Text.Split([';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private async Task PreviewAsync()
    {
        if (operation is not null) return;
        SetBusy(true);
        operation = new CancellationTokenSource();
        try
        {
            statusLabel.Text = "در حال بررسی ZIP و مقصد...";
            var package = packageBox.Text;
            var target = targetBox.Text;
            var protectedPaths = ExtraProtectedPaths();
            var plan = await Task.Run(() => engine.CreatePlan(package, target, protectedPaths));
            currentPlan = plan;
            fileList.VirtualListSize = plan.Files.Count;
            fileList.Invalidate();
            summaryLabel.Text = $"{plan.Files.Count:N0} فایل: {plan.OverwriteCount:N0} جایگزینی، {plan.NewCount:N0} جدید، {plan.ProtectedFileCount:N0} محفوظ | حجم ZIP برای کپی: {FormatSize(plan.NewBytes)} | پشتیبان تقریبی: {FormatSize(plan.BackupBytes)}";
            statusLabel.Text = "پیش‌نمایش آماده است. جزئیات را بررسی کنید.";
            Log($"پیش‌نمایش: SHA-256={plan.PackageSha256}");
            Log(summaryLabel.Text);
        }
        catch (Exception ex) { ShowError(ex); }
        finally { operation.Dispose(); operation = null; SetBusy(false); }
    }

    private async Task DeployAsync()
    {
        if (operation is not null || currentPlan is null) return;
        var plan = currentPlan;
        if (string.Equals(plan.TargetPath, Path.GetFullPath(profile.TargetPath), StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(Environment.MachineName, profile.Computer, StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, $"این مقصد برای سرور {profile.Computer} ثبت شده است. برنامه اکنون روی {Environment.MachineName} اجرا می‌شود.", "سرور مقصد متفاوت است", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        var impact = string.Equals(plan.TargetPath, Path.GetFullPath(profile.TargetPath), StringComparison.OrdinalIgnoreCase)
            ? $"این مسیر بین {profile.ExpectedSharedApplications} Application مشترک است.\n"
            : "";
        var answer = MessageBox.Show(this,
            impact + $"{plan.OverwriteCount:N0} فایل جایگزین و {plan.NewCount:N0} فایل اضافه می‌شود.\nسایت حین کپی موقتاً آفلاین خواهد شد و نسخهٔ پشتیبان ساخته می‌شود.\n\nپابلیش انجام شود؟",
            "تأیید پابلیش", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes) return;
        SetBusy(true);
        operation = new CancellationTokenSource();
        var progress = new Progress<DeploymentUpdate>(ShowProgress);
        try
        {
            Log("شروع پابلیش: " + plan.TargetPath);
            var outcome = await Task.Run(() => engine.DeployAsync(plan, progress, operation.Token));
            statusLabel.Text = "پابلیش با موفقیت انجام شد.";
            Log(outcome.Message);
            MessageBox.Show(this, outcome.Message, "پابلیش موفق", MessageBoxButtons.OK, MessageBoxIcon.Information);
            ClearPlan();
        }
        catch (OperationCanceledException)
        {
            statusLabel.Text = "عملیات لغو شد؛ تغییرات انجام‌شده بازگردانده شدند.";
            Log(statusLabel.Text);
        }
        catch (Exception ex) { ShowError(ex); }
        finally { operation.Dispose(); operation = null; SetBusy(false); }
    }

    private async Task RollbackAsync()
    {
        if (operation is not null || string.IsNullOrWhiteSpace(targetBox.Text)) return;
        if (string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(targetBox.Text.Trim())), Path.GetFullPath(profile.TargetPath), StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(Environment.MachineName, profile.Computer, StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, $"این مقصد برای سرور {profile.Computer} ثبت شده است. برنامه اکنون روی {Environment.MachineName} اجرا می‌شود.", "سرور مقصد متفاوت است", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        if (MessageBox.Show(this, "آخرین پابلیش این مقصد از پشتیبان بازگردانده شود؟ سایت هنگام بازگردانی موقتاً آفلاین خواهد شد.", "تأیید بازگردانی", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        SetBusy(true);
        operation = new CancellationTokenSource();
        var progress = new Progress<DeploymentUpdate>(ShowProgress);
        try
        {
            var outcome = await Task.Run(() => engine.RollbackLatest(targetBox.Text, progress));
            statusLabel.Text = outcome.Message;
            Log(outcome.Message + " " + outcome.BackupDirectory);
            MessageBox.Show(this, outcome.Message, "بازگردانی کامل شد", MessageBoxButtons.OK, MessageBoxIcon.Information);
            ClearPlan();
        }
        catch (Exception ex) { ShowError(ex); }
        finally { operation.Dispose(); operation = null; SetBusy(false); }
    }

    private void ShowProgress(DeploymentUpdate update)
    {
        progressBar.Maximum = Math.Max(1, update.Total);
        progressBar.Value = Math.Clamp(update.Completed, 0, progressBar.Maximum);
        statusLabel.Text = $"{update.Stage}: {update.Completed}/{update.Total} — {update.Message}";
        if (update.Completed == update.Total || update.Completed % 100 == 0) Log(statusLabel.Text);
    }

    private void SetBusy(bool busy)
    {
        previewButton.Enabled = !busy;
        deployButton.Enabled = !busy && currentPlan is not null;
        rollbackButton.Enabled = !busy;
        cancelButton.Enabled = busy;
        packageBox.Enabled = !busy;
        targetBox.Enabled = !busy;
        protectedBox.Enabled = !busy;
        UseWaitCursor = busy;
        if (busy) { progressBar.Value = 0; progressBar.Maximum = 1; }
    }

    private void ShowError(Exception ex)
    {
        statusLabel.Text = "خطا: " + ex.Message;
        Log(statusLabel.Text);
        MessageBox.Show(this, ex.Message, "خطای عملیات", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    private void Log(string text) => logBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {text}{Environment.NewLine}");
    private static string FormatSize(long value) => value >= 1024L * 1024 * 1024 ? $"{value / (1024d * 1024 * 1024):N2} GB" : $"{value / (1024d * 1024):N1} MB";
}

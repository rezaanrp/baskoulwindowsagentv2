using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PublishAssistant;

public sealed record DeploymentFile(string RelativePath, long NewLength, bool WillOverwrite, long PreviousLength);

public sealed record DeploymentPlan(
    string PackagePath,
    string TargetPath,
    string PackageSha256,
    IReadOnlyList<string> ProtectedPaths,
    IReadOnlyList<DeploymentFile> Files,
    int ProtectedFileCount)
{
    public int OverwriteCount => Files.Count(f => f.WillOverwrite);
    public int NewCount => Files.Count - OverwriteCount;
    public long NewBytes => Files.Sum(f => f.NewLength);
    public long BackupBytes => Files.Where(f => f.WillOverwrite).Sum(f => f.PreviousLength);
}

public sealed record DeploymentUpdate(string Stage, int Completed, int Total, string Message);
public sealed record DeploymentOutcome(string BackupDirectory, string Message);

public sealed class DeploymentEngine
{
    private const string MarkerName = "app_offline.htm";
    private const string ManifestName = "manifest.json";
    private static readonly string[] AlwaysProtected = ["Web.Config", "App_Data", "Upload", "Errors", "PrintControl", "SubDomainCo.xml", MarkerName];
    private static readonly Regex ReservedName = new("^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\\..*)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public DeploymentPlan CreatePlan(string packagePath, string targetPath, IEnumerable<string>? additionalProtectedPaths = null)
    {
        packagePath = Path.GetFullPath(packagePath.Trim());
        targetPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(targetPath.Trim()));
        if (!File.Exists(packagePath)) throw new FileNotFoundException("فایل ZIP پیدا نشد.", packagePath);
        if (!Directory.Exists(targetPath)) throw new DirectoryNotFoundException("پوشهٔ مقصد پیدا نشد: " + targetPath);
        if (string.Equals(targetPath, Path.GetPathRoot(targetPath), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("ریشهٔ درایو نمی‌تواند مقصد پابلیش باشد.");
        if (!File.Exists(Path.Combine(targetPath, "Web.Config")))
            throw new InvalidOperationException("Web.Config در ریشهٔ مقصد پیدا نشد؛ مسیر سایت را بررسی کنید.");
        EnsureNoReparsePoints(targetPath, "");

        var protectedPaths = AlwaysProtected.Concat(additionalProtectedPaths ?? [])
            .Select(p => p.Replace('\\', '/').Trim('/').Trim())
            .Where(p => p.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var files = new List<DeploymentFile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var skipped = 0;
        using var archive = ZipFile.OpenRead(packagePath);
        foreach (var entry in archive.Entries)
        {
            var raw = entry.FullName.Replace('\\', '/');
            if (raw.EndsWith('/')) { ValidateRelativePath(raw.TrimEnd('/')); continue; }
            var relative = ValidateRelativePath(raw);
            if (!seen.Add(relative)) throw new InvalidDataException("مسیر تکراری در ZIP: " + relative);
            if (IsProtected(relative, protectedPaths)) { skipped++; continue; }
            var destination = ResolveInside(targetPath, relative);
            EnsureNoReparsePoints(targetPath, relative);
            if (Directory.Exists(destination)) throw new InvalidDataException("مسیر فایل ZIP در مقصد یک پوشه است: " + relative);
            var existing = File.Exists(destination);
            files.Add(new DeploymentFile(relative, entry.Length, existing, existing ? new FileInfo(destination).Length : 0));
        }
        if (files.Count == 0) throw new InvalidDataException("ZIP هیچ فایل قابل پابلیشی ندارد.");
        using var stream = File.OpenRead(packagePath);
        var hash = Convert.ToHexString(SHA256.HashData(stream));
        return new DeploymentPlan(packagePath, targetPath, hash, protectedPaths, files, skipped);
    }

    public async Task<DeploymentOutcome> DeployAsync(DeploymentPlan approvedPlan, IProgress<DeploymentUpdate>? progress, CancellationToken cancellationToken)
    {
        var plan = CreatePlan(approvedPlan.PackagePath, approvedPlan.TargetPath, approvedPlan.ProtectedPaths);
        if (plan.PackageSha256 != approvedPlan.PackageSha256 ||
            !plan.Files.SequenceEqual(approvedPlan.Files) ||
            !plan.ProtectedPaths.SequenceEqual(approvedPlan.ProtectedPaths, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("ZIP یا فایل‌های مقصد بعد از پیش‌نمایش تغییر کرده‌اند. پیش‌نمایش را دوباره بگیرید.");

        var offlinePath = Path.Combine(plan.TargetPath, MarkerName);
        if (File.Exists(offlinePath)) throw new InvalidOperationException("app_offline.htm از قبل در مقصد وجود دارد. ابتدا وضعیت پابلیش قبلی را بررسی کنید.");
        CheckDiskSpace(plan);
        var backupDirectory = CreateBackupDirectory(plan.TargetPath);
        Directory.CreateDirectory(backupDirectory);
        var manifest = new BackupManifest
        {
            TargetPath = plan.TargetPath,
            PackagePath = plan.PackagePath,
            PackageSha256 = plan.PackageSha256,
            CreatedAt = DateTimeOffset.Now,
            State = "Preparing",
            Overwritten = plan.Files.Where(f => f.WillOverwrite).Select(f => f.RelativePath).ToArray(),
            Added = plan.Files.Where(f => !f.WillOverwrite).Select(f => f.RelativePath).ToArray()
        };
        WriteManifest(backupDirectory, manifest);
        var offlineOwned = false;
        var restored = false;
        try
        {
            File.WriteAllText(offlinePath, OfflineHtml(Path.GetFileName(backupDirectory)), Encoding.UTF8);
            offlineOwned = true;
            progress?.Report(new DeploymentUpdate("آماده‌سازی", 0, plan.Files.Count, "سایت موقتاً آفلاین شد؛ در حال آماده‌سازی نسخهٔ پشتیبان..."));
            await Task.Delay(3000, cancellationToken);

            for (var i = 0; i < manifest.Overwritten.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relative = manifest.Overwritten[i];
                var source = ResolveInside(plan.TargetPath, relative);
                var backup = ResolveInside(backupDirectory, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                CopyWithRetry(source, backup);
                progress?.Report(new DeploymentUpdate("پشتیبان‌گیری", i + 1, manifest.Overwritten.Length, relative));
            }
            manifest.State = "Ready";
            WriteManifest(backupDirectory, manifest);

            manifest.State = "Deploying";
            WriteManifest(backupDirectory, manifest);
            using var archive = ZipFile.OpenRead(plan.PackagePath);
            var entries = archive.Entries
                .Where(e => !e.FullName.Replace('\\', '/').EndsWith('/'))
                .ToDictionary(e => e.FullName.Replace('\\', '/'), StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < plan.Files.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var file = plan.Files[i];
                var destination = ResolveInside(plan.TargetPath, file.RelativePath);
                EnsureNoReparsePoints(plan.TargetPath, file.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                var temporary = destination + ".publishassistant-" + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    await using (var input = entries[file.RelativePath].Open())
                    await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1024 * 1024, useAsync: true))
                        await input.CopyToAsync(output, cancellationToken);
                    MoveWithRetry(temporary, destination);
                }
                finally { if (File.Exists(temporary)) File.Delete(temporary); }
                progress?.Report(new DeploymentUpdate("پابلیش", i + 1, plan.Files.Count, file.RelativePath));
            }
            manifest.State = "Completed";
            WriteManifest(backupDirectory, manifest);
            File.Delete(offlinePath);
            offlineOwned = false;
            return new DeploymentOutcome(backupDirectory, $"پابلیش {plan.Files.Count} فایل کامل شد. پشتیبان: {backupDirectory}");
        }
        catch (Exception original)
        {
            if (manifest.State is "Deploying" or "Completed")
            {
                try
                {
                    RestoreFiles(manifest, backupDirectory, progress);
                    manifest.State = "RolledBack";
                    WriteManifest(backupDirectory, manifest);
                    restored = true;
                }
                catch (Exception rollbackError)
                {
                    manifest.State = "RollbackFailed";
                    WriteManifest(backupDirectory, manifest);
                    throw new InvalidOperationException("پابلیش ناموفق بود و بازگردانی نیز کامل نشد. سایت آفلاین مانده است. پشتیبان: " + backupDirectory, rollbackError);
                }
            }
            else
            {
                manifest.State = "FailedBeforeCopy";
                WriteManifest(backupDirectory, manifest);
                restored = true;
            }
            if (original is OperationCanceledException) throw;
            throw new InvalidOperationException("پابلیش ناموفق بود و فایل‌ها از پشتیبان بازگردانده شدند. علت: " + original.Message, original);
        }
        finally
        {
            if (offlineOwned && restored && File.Exists(offlinePath)) File.Delete(offlinePath);
        }
    }

    public DeploymentOutcome RollbackLatest(string targetPath, IProgress<DeploymentUpdate>? progress = null)
    {
        targetPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(targetPath.Trim()));
        var backupRoot = BackupRoot(targetPath);
        if (!Directory.Exists(backupRoot)) throw new DirectoryNotFoundException("نسخهٔ پشتیبان برای این مقصد پیدا نشد.");
        var candidate = Directory.GetDirectories(backupRoot)
            .OrderByDescending(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .Select(path => (Path: path, Manifest: ReadManifest(path)))
            .FirstOrDefault(item => item.Manifest is { State: "Completed" or "Deploying" or "RollbackFailed" or "Preparing" or "Ready" });
        if (candidate.Manifest is null) throw new InvalidOperationException("نسخهٔ پشتیبان قابل بازگردانی پیدا نشد.");
        var manifest = candidate.Manifest;
        if (!string.Equals(manifest.TargetPath, targetPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("مسیر مقصد با نسخهٔ پشتیبان هم‌خوان نیست.");
        var offlinePath = Path.Combine(targetPath, MarkerName);
        if (File.Exists(offlinePath))
        {
            if (!File.ReadAllText(offlinePath).Contains("PublishAssistant backup=" + Path.GetFileName(candidate.Path) + " -->", StringComparison.Ordinal))
                throw new InvalidOperationException("app_offline.htm متعلق به این ابزار نیست؛ بازگردانی متوقف شد.");
        }
        else
        {
            File.WriteAllText(offlinePath, OfflineHtml(Path.GetFileName(candidate.Path)), Encoding.UTF8);
        }
        try
        {
            Thread.Sleep(3000);
            if (manifest.State is not ("Preparing" or "Ready"))
                RestoreFiles(manifest, candidate.Path, progress);
            manifest.State = "RolledBack";
            WriteManifest(candidate.Path, manifest);
            File.Delete(offlinePath);
            return new DeploymentOutcome(candidate.Path, "فایل‌های پابلیش قبلی از نسخهٔ پشتیبان بازگردانده شدند.");
        }
        catch
        {
            // Keep app_offline.htm in place if a restore failed midway.
            throw;
        }
    }

    private static void RestoreFiles(BackupManifest manifest, string backupDirectory, IProgress<DeploymentUpdate>? progress)
    {
        var total = manifest.Added.Length + manifest.Overwritten.Length;
        var current = 0;
        foreach (var relative in manifest.Added.Reverse())
        {
            var target = ResolveInside(manifest.TargetPath, ValidateRelativePath(relative));
            EnsureNoReparsePoints(manifest.TargetPath, relative);
            if (File.Exists(target)) File.Delete(target);
            progress?.Report(new DeploymentUpdate("بازگردانی", ++current, total, relative));
        }
        foreach (var relative in manifest.Overwritten)
        {
            var source = ResolveInside(backupDirectory, ValidateRelativePath(relative));
            if (!File.Exists(source)) throw new FileNotFoundException("فایل پشتیبان وجود ندارد: " + relative, source);
            var target = ResolveInside(manifest.TargetPath, relative);
            EnsureNoReparsePoints(manifest.TargetPath, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var temporary = target + ".publishassistant-restore-" + Guid.NewGuid().ToString("N") + ".tmp";
            try { File.Copy(source, temporary); MoveWithRetry(temporary, target); }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            progress?.Report(new DeploymentUpdate("بازگردانی", ++current, total, relative));
        }
    }

    private static string ValidateRelativePath(string path)
    {
        path = path.Replace('\\', '/');
        if (path.Length == 0 || path.StartsWith('/') || Path.IsPathRooted(path)) throw new InvalidDataException("مسیر نامعتبر در ZIP: " + path);
        var segments = path.Split('/');
        foreach (var segment in segments)
        {
            if (segment.Length == 0 || segment is "." or ".." || segment.EndsWith(' ') || segment.EndsWith('.') ||
                segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || ReservedName.IsMatch(segment))
                throw new InvalidDataException("مسیر نامعتبر در ZIP: " + path);
        }
        return string.Join('/', segments);
    }

    private static string ResolveInside(string root, string relative)
    {
        var result = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!result.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("مسیر خارج از مقصد است: " + relative);
        return result;
    }

    private static bool IsProtected(string relative, IReadOnlyList<string> protectedPaths) =>
        protectedPaths.Any(p => relative.Equals(p, StringComparison.OrdinalIgnoreCase) || relative.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase));

    private static void EnsureNoReparsePoints(string root, string relative)
    {
        var current = root;
        if (File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidOperationException("مسیر مقصد لینک یا Junction است: " + current);
        if (relative.Length == 0) return;
        foreach (var segment in relative.Split('/'))
        {
            current = Path.Combine(current, segment);
            if ((Directory.Exists(current) || File.Exists(current)) && File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidOperationException("لینک یا Junction در مسیر مقصد پیدا شد: " + current);
        }
    }

    private static void CheckDiskSpace(DeploymentPlan plan)
    {
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(plan.TargetPath)!);
            var largest = plan.Files.Max(f => f.NewLength);
            var growth = plan.Files.Sum(f => Math.Max(0, f.NewLength - f.PreviousLength));
            var required = checked(plan.BackupBytes + growth + largest + 512L * 1024 * 1024);
            if (drive.AvailableFreeSpace < required)
                throw new IOException($"فضای خالی کافی نیست. حداقل {required / (1024 * 1024):N0} مگابایت لازم است.");
        }
        catch (ArgumentException) { /* UNC path: free space is checked by the filesystem during copy. */ }
    }

    private static string BackupRoot(string targetPath) =>
        Path.Combine(Directory.GetParent(targetPath)!.FullName, "PublishAssistantBackups", Path.GetFileName(targetPath));

    private static string CreateBackupDirectory(string targetPath) =>
        Path.Combine(BackupRoot(targetPath), DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..8]);

    private static void CopyWithRetry(string source, string destination)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { File.Copy(source, destination, overwrite: true); return; }
            catch (IOException) when (attempt < 8) { Thread.Sleep(500); }
        }
    }

    private static void MoveWithRetry(string source, string destination)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { File.Move(source, destination, overwrite: true); return; }
            catch (IOException) when (attempt < 8) { Thread.Sleep(500); }
        }
    }

    private static string OfflineHtml(string backupId) =>
        "<!doctype html><html lang=\"fa\"><meta charset=\"utf-8\"><title>Maintenance</title><body>سایت در حال به‌روزرسانی است.</body></html><!-- PublishAssistant backup=" + backupId + " -->";

    private static void WriteManifest(string directory, BackupManifest manifest)
    {
        var path = Path.Combine(directory, ManifestName);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(manifest, JsonOptions), Encoding.UTF8);
        File.Move(temporary, path, overwrite: true);
    }

    private static BackupManifest? ReadManifest(string directory)
    {
        var path = Path.Combine(directory, ManifestName);
        if (!File.Exists(path)) return null;
        return JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(path));
    }

    private sealed class BackupManifest
    {
        public string TargetPath { get; set; } = "";
        public string PackagePath { get; set; } = "";
        public string PackageSha256 { get; set; } = "";
        public DateTimeOffset CreatedAt { get; set; }
        public string State { get; set; } = "";
        public string[] Overwritten { get; set; } = [];
        public string[] Added { get; set; } = [];
    }
}

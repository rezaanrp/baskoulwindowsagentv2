using System.IO.Compression;
using PublishAssistant;

var scratch = Path.Combine(Path.GetTempPath(), "PublishAssistantChecks-" + Guid.NewGuid().ToString("N"));
var target = Path.Combine(scratch, "site");
Directory.CreateDirectory(target);
try
{
    Write("Web.Config", "server config");
    Write("App_Data/keep.txt", "server data");
    Write("Upload/keep.txt", "server upload");
    Write("Errors/keep.txt", "server errors");
    Write("PrintControl/keep.txt", "server print");
    Write("SubDomainCo.xml", "server xml");
    Write("bin/a.dll", "old dll");
    var package = Path.Combine(scratch, "package.zip");
    using (var zip = ZipFile.Open(package, ZipArchiveMode.Create))
    {
        Add(zip, "Web.Config", "package config");
        Add(zip, "App_Data/keep.txt", "package data");
        Add(zip, "Upload/keep.txt", "package upload");
        Add(zip, "Errors/keep.txt", "package errors");
        Add(zip, "PrintControl/keep.txt", "package print");
        Add(zip, "SubDomainCo.xml", "package xml");
        Add(zip, "bin/a.dll", "new dll");
        Add(zip, "new.aspx", "new page");
    }
    var engine = new DeploymentEngine();
    var plan = engine.CreatePlan(package, target, ["Errors", "PrintControl", "SubDomainCo.xml"]);
    Assert(plan.Files.Count == 2 && plan.OverwriteCount == 1 && plan.NewCount == 1 && plan.ProtectedFileCount == 6, "plan counts");
    var result = await engine.DeployAsync(plan, null, CancellationToken.None);
    Assert(File.Exists(Path.Combine(result.BackupDirectory, "manifest.json")), "manifest exists");
    Assert(Read("bin/a.dll") == "new dll" && Read("new.aspx") == "new page", "deployed files");
    Assert(Read("Web.Config") == "server config" && Read("App_Data/keep.txt") == "server data" && Read("Upload/keep.txt") == "server upload", "core protected paths");
    Assert(Read("Errors/keep.txt") == "server errors" && Read("PrintControl/keep.txt") == "server print" && Read("SubDomainCo.xml") == "server xml", "extra protected paths");
    Assert(!File.Exists(Path.Combine(target, "app_offline.htm")), "site online");
    engine.RollbackLatest(target);
    Assert(Read("bin/a.dll") == "old dll" && !File.Exists(Path.Combine(target, "new.aspx")), "rollback files");
    Assert(!File.Exists(Path.Combine(target, "app_offline.htm")), "site online after rollback");

    var malicious = Path.Combine(scratch, "malicious.zip");
    using (var zip = ZipFile.Open(malicious, ZipArchiveMode.Create)) Add(zip, "../escape.txt", "bad");
    try { engine.CreatePlan(malicious, target); throw new Exception("zip-slip accepted"); }
    catch (InvalidDataException) { }

    if (args.Length > 0)
    {
        var actual = engine.CreatePlan(args[0], target);
        Console.WriteLine($"Actual package preview: {actual.Files.Count:N0} files, {actual.ProtectedFileCount:N0} protected, SHA-256 {actual.PackageSha256}");
    }
    Console.WriteLine("PASS: plan, protected paths, deployment, backup, rollback, unsafe ZIP rejection");
}
finally { Directory.Delete(scratch, recursive: true); }

void Write(string relative, string content)
{
    var path = Path.Combine(target, relative);
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    File.WriteAllText(path, content);
}
string Read(string relative) => File.ReadAllText(Path.Combine(target, relative));
static void Add(ZipArchive zip, string name, string content)
{
    using var writer = new StreamWriter(zip.CreateEntry(name).Open());
    writer.Write(content);
}
static void Assert(bool condition, string name)
{
    if (!condition) throw new Exception("FAIL: " + name);
}

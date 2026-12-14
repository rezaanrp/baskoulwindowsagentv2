using System.Security.Cryptography;
using System.Text;

namespace SqlMultiDbRunner;

internal static class ConnectionSettingsStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SqlMultiDbRunner", "connection.dat");

    public static bool Exists => File.Exists(FilePath);

    public static string? Load()
    {
        if (!Exists) return null;
        var encrypted = File.ReadAllBytes(FilePath);
        var plain = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
        return Encoding.UTF8.GetString(plain);
    }

    public static void Save(string connectionString)
    {
        var directory = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(directory);
        var plain = Encoding.UTF8.GetBytes(connectionString);
        var encrypted = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);
        var temporary = FilePath + ".tmp";
        File.WriteAllBytes(temporary, encrypted);
        File.Move(temporary, FilePath, true);
    }

    public static void Delete()
    {
        if (Exists) File.Delete(FilePath);
    }
}

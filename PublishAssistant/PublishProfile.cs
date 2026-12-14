using System.Reflection;
using System.Text.Json;

namespace PublishAssistant;

internal sealed class PublishProfile
{
    public string Computer { get; set; } = "";
    public string TargetPath { get; set; } = "";
    public int ExpectedSharedApplications { get; set; }
    public string[] ProtectedPaths { get; set; } = [];

    public static PublishProfile Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("PublishAssistant.publish-profile.json")
            ?? throw new InvalidOperationException("Embedded publish profile was not found.");
        return JsonSerializer.Deserialize<PublishProfile>(stream)
            ?? throw new InvalidOperationException("Embedded publish profile is invalid.");
    }
}

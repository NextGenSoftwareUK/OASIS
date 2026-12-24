using System.Text.RegularExpressions;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// Core's DeleteHolonAsync deletes whatever id it is given. Request handling code deletes with
/// DeleteHolonForCallerAsync, which checks the owner. A new direct call fails here until it is listed with its reason.
/// </summary>
public class DeleteByIdCallSitesTests
{
    private static readonly Dictionary<string, int> Reviewed = new()
    {
        ["ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Controllers/DataController.Delete.cs"] = 1,      // owner or Wizard checked above it
        ["ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Controllers/DataController.ProviderKey.cs"] = 1, // owner or Wizard checked above it
        ["ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Controllers/KeysController.cs"] = 1,             // key's avatar or Wizard checked above it
        ["ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/GrpcServices/DataGrpcService.cs"] = 1,           // this gRPC surface is Wizard only
        ["ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/GraphQL/Mutation.cs"] = 1,                       // this GraphQL surface is Wizard only
        ["ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Helpers/HolonWriteEndpoint.cs"] = 1,             // the Wizard branch
        ["ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/Messaging/HolonPushSubscriptionStore.cs"] = 1, // owner checked above it
        ["ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/Sandbox/SandboxCleanupHostedService.cs"] = 1,  // the node's own expiry job
    };

    private static readonly string[] RequestFacing =
    {
        "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI", "STAR ODK/NextGenSoftware.OASIS.STAR.WebAPI",
        "WEB6/NextGenSoftware.OASIS.MCP.Tools", "WEB6/NextGenSoftware.OASIS.Web6.Core", "WEB6/NextGenSoftware.OASIS.Web6.WebAPI",
        "WEB7", "WEB8", "WEB9", "WEB10"
    };

    private static readonly Regex DirectDelete = new(@"\.\s*DeleteHolon(Async)?(<\w+>)?\s*\(", RegexOptions.Compiled);

    [Fact]
    public void EveryUncheckedDeleteCallInRequestHandlingCodeIsReviewed()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "ONODE", "TestProjects"))) root = root.Parent;
        Assert.NotNull(root);

        var found = new Dictionary<string, int>();
        foreach (var folder in RequestFacing)
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root!.FullName, folder), "*.cs", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(root.FullName, file).Replace('\\', '/');
                if (relative.Contains("/obj/") || relative.Contains("/bin/") || relative.Contains("Test")) continue;
                var count = System.IO.File.ReadLines(file).Where(line => !line.TrimStart().StartsWith("//")).Sum(line => DirectDelete.Matches(line).Count);
                if (count > 0) found[relative] = count;
            }

        Assert.Equal(Reviewed.OrderBy(p => p.Key, StringComparer.Ordinal), found.OrderBy(p => p.Key, StringComparer.Ordinal));
    }
}

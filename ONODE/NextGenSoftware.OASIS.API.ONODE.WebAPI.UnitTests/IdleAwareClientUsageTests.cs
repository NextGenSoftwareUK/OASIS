using System.Text.RegularExpressions;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>A Mongo or Redis client made directly keeps heartbeats running, so the service never sleeps.</summary>
public sealed class IdleAwareClientUsageTests
{
    private static readonly Regex DirectClient = new(@"new\s+MongoClient\s*\(|ConnectionMultiplexer\.Connect(Async)?\s*\(");

    // One-shot command that exits when it is done, so it cannot keep a service awake.
    private static readonly string[] Allowed = { "ReplicaBaselineRepairCommand.cs" };

    [Fact]
    public void HostAndSocialSources_UseTheIdleAwareFactories()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !System.IO.File.Exists(Path.Combine(root.FullName, "The OASIS.sln"))) root = root.Parent;
        Assert.NotNull(root);

        var folders = new[] { "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI", "Providers/Network", "Providers/Social" };
        var offenders = new List<string>();
        foreach (var folder in folders)
        {
            var path = Path.Combine(root!.FullName, folder);
            Assert.True(Directory.Exists(path), path);
            offenders.AddRange(Directory.EnumerateFiles(path, "*.cs", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(root.FullName, file).Replace('\\', '/'))
                .Where(file => !file.Contains("Test") && !file.Contains("/bin/") && !file.Contains("/obj/")
                    && !Allowed.Contains(Path.GetFileName(file))
                    && DirectClient.IsMatch(System.IO.File.ReadAllText(Path.Combine(root.FullName, file)))));
        }
        Assert.Empty(offenders);
    }
}

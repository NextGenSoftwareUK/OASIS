using System.Text.RegularExpressions;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// Stored sign-in, refresh and MFA addresses are the client address the forwarded-headers middleware settled on, never the
/// raw X-Forwarded-For header (everything before its last entry is whatever the client sent).
/// </summary>
public sealed class ClientAddressTests
{
    [Fact]
    public void No_WebAPI_code_reads_the_X_Forwarded_For_header_itself()
    {
        var root = WebApiSourceRoot();
        var offenders = new[] { "Controllers", "Services", "Middleware", "Helpers", "Hubs" }
            .Select(folder => Path.Combine(root, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            .SelectMany(file => System.IO.File.ReadAllLines(file).Select((line, index) => (file, line, index)))
            .Where(x => !x.line.TrimStart().StartsWith("//", StringComparison.Ordinal)
                        && Regex.IsMatch(x.line, "\"X-Forwarded-For\"", RegexOptions.IgnoreCase))
            .Select(x => $"{Path.GetFileName(x.file)}:{x.index + 1}")
            .ToList();
        Assert.True(offenders.Count == 0, "Read the client address through ClientAddress.Of: " + string.Join(", ", offenders));
    }

    [Fact]
    public void No_host_reads_the_connections_remote_address_or_the_forwarded_header_itself()
    {
        var root = RepositoryRoot();
        var hosts = new[]
        {
            "ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI", "WEB6/NextGenSoftware.OASIS.Web6.WebAPI", "WEB7/NextGenSoftware.OASIS.Web7.WebAPI",
            "WEB8/NextGenSoftware.OASIS.Web8.WebAPI", "WEB9/NextGenSoftware.OASIS.Web9.WebAPI", "WEB10/NextGenSoftware.OASIS.Web10.WebAPI",
            "STAR ODK/NextGenSoftware.OASIS.STAR.WebAPI"
        };
        var offenders = hosts.Select(host => Path.Combine(root, host)).Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            .Where(file => Path.GetFileName(file) != "ClientAddress.cs") // the one place that reads the connection address
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .SelectMany(file => System.IO.File.ReadAllLines(file).Select((line, index) => (file, line, index)))
            .Where(x => !x.line.TrimStart().StartsWith("//", StringComparison.Ordinal)
                        && (x.line.Contains("RemoteIpAddress", StringComparison.Ordinal) || x.line.Contains("X-Forwarded-For", StringComparison.OrdinalIgnoreCase)))
            .Select(x => $"{Path.GetFileName(x.file)}:{x.index + 1}")
            .ToList();
        Assert.True(offenders.Count == 0, "Read the client address through ClientAddress.Of: " + string.Join(", ", offenders));
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "WEB7")) && Directory.Exists(Path.Combine(dir.FullName, "ONODE")))
                return dir.FullName;
        throw new DirectoryNotFoundException("Repository root not found above the test output.");
    }

    private static string WebApiSourceRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "NextGenSoftware.OASIS.API.ONODE.WebAPI");
            if (Directory.Exists(Path.Combine(candidate, "Controllers")))
                return candidate;
        }
        throw new DirectoryNotFoundException("WebAPI source folder not found above the test output.");
    }
}

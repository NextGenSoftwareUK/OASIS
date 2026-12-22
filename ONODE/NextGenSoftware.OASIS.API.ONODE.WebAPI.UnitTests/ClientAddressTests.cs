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

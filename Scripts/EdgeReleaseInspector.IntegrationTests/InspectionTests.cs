using System.Text.Json;
using EdgeReleaseInspector.TestHarness;
using Xunit;

namespace EdgeReleaseInspector.IntegrationTests;

public sealed class InspectionTests : IDisposable
{
    private readonly ReleaseArtifacts _release = new();
    public void Dispose() => _release.Dispose();

    [Fact]
    public async Task CompleteReleaseIsCertified()
    {
        var (code, error) = await _release.InspectAsync();

        Assert.True(code == 0, error);
        using var report = JsonDocument.Parse(File.ReadAllText(Path.Combine(_release.Output, "acceptance-report.json")));
        Assert.Equal("SqliteMvp", report.RootElement.GetProperty("profile").GetString());
        Assert.Equal(19, report.RootElement.GetProperty("testResults").GetArrayLength());
        Assert.Equal(ReleaseArtifacts.Packages.Length, report.RootElement.GetProperty("releasePackages").GetArrayLength());
        Assert.Contains("acceptance-report.json", File.ReadAllText(Path.Combine(_release.Output, "SHA256SUMS.txt")));
    }

    [Fact]
    public Task AFailedTestBlocksTheRelease() => Rejected(
        () => _release.WriteReport("dna.trx", 12, 1), "only completed, passing tests");

    [Fact]
    public Task TooFewTestsBlockTheRelease() => Rejected(
        () => _release.WriteReport("core-hyperdrive.trx", 299, 0), "at least 300");

    [Fact]
    public Task AServerLibraryInTheEdgeClosureBlocksTheRelease() => Rejected(
        () => _release.WriteEdgeDependencies("NBitcoin/7.0.0"), "full/server-only libraries");

    [Fact]
    public Task AMissingPackageBlocksTheRelease() => Rejected(
        () => File.Delete(Path.Combine(_release.Output, "NextGenSoftware.OASIS.ONET.1.0.0.nupkg")), "missing required NuGet packages");

    [Fact]
    public Task AnUnvalidatedUnityPackageBlocksTheRelease() => Rejected(
        () => File.WriteAllText(Path.Combine(_release.Output, "unity-edge-validation.log"), "failed"), "does not certify");

    private async Task Rejected(Action damage, string expected)
    {
        damage();
        var (code, error) = await _release.InspectAsync();
        Assert.NotEqual(0, code);
        Assert.Contains(expected, error);
        Assert.False(File.Exists(Path.Combine(_release.Output, "acceptance-report.json")));
    }
}

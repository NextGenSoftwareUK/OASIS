using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>
/// WEB4 POST api/nft/export-web4-nft, export-web4-nft-to-file, export-web4-geo-nft and import-web4-nft-from-file pass a
/// caller's path to these NFTManager methods. A process that never chose local mode (WEB4 does not) refuses every such
/// path, so the routes cannot overwrite or read the host's files.
/// </summary>
[Collection("OASIS singletons")]
public sealed class Web4NftFileRouteTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "web4-nft-files-" + Guid.NewGuid().ToString("N"));
    private readonly NFTManager _manager = new((IOASISStorageProvider)null!, Guid.NewGuid(), new OASISDNA());

    public Web4NftFileRouteTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private string HostFile(string name)
    {
        string path = Path.Combine(_root, name);
        File.WriteAllText(path, "#!/bin/sh\nexec dotnet app.dll");
        return path;
    }

    [Fact]
    public async Task ExportingAnNFTNeverOverwritesAFileOnTheHost()
    {
        string hostFile = HostFile("entrypoint.sh");

        var result = await _manager.ExportWeb4NFTAsync(new Web4NFT { Id = Guid.NewGuid(), Title = "nft" }, hostFile);

        Assert.True(result.IsError, "the NFT was written to a path the caller chose");
        Assert.Equal("#!/bin/sh\nexec dotnet app.dll", File.ReadAllText(hostFile));
    }

    [Fact]
    public async Task ExportingAGeoNFTNeverWritesANewFileOnTheHost()
    {
        string target = Path.Combine(_root, "OASIS_DNA.json");

        var result = await _manager.ExportWeb4GeoNFTAsync(new Web4OASISGeoSpatialNFT { Id = Guid.NewGuid(), Title = "geo" }, target);

        Assert.True(result.IsError, "the geo NFT was written to a path the caller chose");
        Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task ImportingFromAFileOnTheHostIsRefused()
    {
        string hostFile = HostFile("OASIS_DNA.json");

        var result = await _manager.ImportWeb4NFTAsync(Guid.NewGuid(), hostFile);

        Assert.True(result.IsError);
        Assert.DoesNotContain("exec dotnet", result.Message ?? "");
    }
}

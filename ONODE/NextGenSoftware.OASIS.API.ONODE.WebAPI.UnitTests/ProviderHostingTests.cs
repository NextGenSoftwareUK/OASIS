using NextGenSoftware.OASIS.API.DNA;
using Newtonsoft.Json;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public class ProviderHostingTests
{
    private static OASISDNA Dna(string mode, string host = "{}")
    {
        var template = """
            {"OASIS":{"ONODE":{"HostProfile":HOST},"StorageProviders":{"IPFSOASIS":{"ConnectionMode":"MODE","LocalAddress":"http://10.0.0.2:5001"}}}}
            """;
        return JsonConvert.DeserializeObject<OASISDNA>(template.Replace("HOST", host).Replace("MODE", mode));
    }

    [Fact]
    public void DefaultsKeepEveryProviderAvailable()
    {
        Assert.Equal(ProviderConnectionMode.External, ProviderHosting.ModeOf(new OASISDNA { OASIS = { HyperDriveMode = NextGenSoftware.OASIS.API.DNA.HyperDriveModes.Legacy } }, "IPFSOASIS"));
        Assert.True(ProviderHosting.CanHost(new OASISDNA { OASIS = { HyperDriveMode = NextGenSoftware.OASIS.API.DNA.HyperDriveModes.Legacy } }, "IPFSOASIS", out _));
        Assert.True(ProviderHosting.CanHost(Dna("Sidecar"), "IPFSOASIS", out _));
    }

    [Theory]
    [InlineData("Disabled", "{}", false)]
    [InlineData("Sidecar", """{"CanRunSidecars":false}""", false)]
    [InlineData("Sidecar", """{"AllowedSidecars":["GUNOASIS"]}""", false)]
    [InlineData("Sidecar", """{"AllowedSidecars":["IPFSOASIS"]}""", true)]
    [InlineData("External", """{"CanRunSidecars":false}""", true)]
    public void HostProfileDecidesAvailability(string mode, string host, bool available)
        => Assert.Equal(available, ProviderHosting.CanHost(Dna(mode, host), "IPFSOASIS", out _));

    [Fact]
    public void LocalModeUsesTheLocalAddressAndWritesTheModeByName()
    {
        Assert.Equal("http://10.0.0.2:5001", ProviderHosting.LocalAddressOf(Dna("Local"), "IPFSOASIS"));
        Assert.Null(ProviderHosting.LocalAddressOf(Dna("External"), "IPFSOASIS"));
        Assert.Equal("\"Disabled\"", JsonConvert.SerializeObject(ProviderConnectionMode.Disabled));
    }
}

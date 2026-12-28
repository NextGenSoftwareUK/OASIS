using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Managers;
using Newtonsoft.Json;
using Xunit;

namespace NextGenSoftware.OASIS.OASISBootLoader.UnitTests;

public class DefaultHyperDrivePolicyTests
{
    [Fact]
    public void Typed_defaults_are_a_valid_V2_policy_on_SQLite_alone()
    {
        var defaults = new OASISHyperDriveConfig();

        var applied = new ProviderManager(null, null).ApplyHyperDriveConfiguration(defaults);

        Assert.False(applied.IsError, applied.Message);
        Assert.False(defaults.AutoReplicationEnabled);
        Assert.Equal(new[] { "SQLLiteDBOASIS" }, defaults.AutoFailoverProviders);
        Assert.Equal(new[] { "SQLLiteDBOASIS" }, defaults.LoadBalancingProviders);
    }

    [Fact]
    public void Lists_in_a_DNA_file_replace_the_typed_defaults()
    {
        var loaded = JsonConvert.DeserializeObject<OASISHyperDriveConfig>(
            "{\"AutoFailoverProviders\":[\"MongoDBOASIS\"],\"LoadBalancingProviders\":[]}")!;

        Assert.Equal(new[] { "MongoDBOASIS" }, loaded.AutoFailoverProviders);
        Assert.Empty(loaded.LoadBalancingProviders);
    }
}

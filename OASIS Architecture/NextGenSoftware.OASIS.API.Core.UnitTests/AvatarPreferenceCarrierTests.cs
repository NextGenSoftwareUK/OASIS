using System;
using System.Collections.Generic;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>Saved preferences come back from a provider in its JSON carrier, not as the dictionaries that were saved.</summary>
public sealed class AvatarPreferenceCarrierTests
{
    public static IEnumerable<object[]> Carriers()
    {
        var saved = new Dictionary<string, object>
        {
            [AvatarHyperDriveSettings.Category] = new Dictionary<string, object>
            {
                [AvatarHyperDriveSettings.AutoFailoverEnabled] = false,
                [AvatarHyperDriveSettings.AutoFailoverProviders] = new[] { nameof(ProviderType.MongoDBOASIS) }
            },
            ["holonStoragePolicies"] = new Dictionary<string, object>
            {
                ["avatar"] = HolonStoragePolicyCodec.Serialize(new HolonStoragePolicy(HolonStorageMode.Materialized, HolonReadCacheMode.None, 0, 0, true))
            }
        };
        yield return new object[] { saved };
        yield return new object[] { Newtonsoft.Json.Linq.JObject.FromObject(saved) };
        yield return new object[] { System.Text.Json.JsonSerializer.SerializeToElement(saved) };
    }

    [Theory]
    [MemberData(nameof(Carriers))]
    public void SavedPreferencesAreReadFromEveryCarrier(object preferences)
    {
        var avatar = new Avatar { Id = Guid.NewGuid(), MetaData = new Dictionary<string, object> { ["preferences"] = preferences } };

        var routing = AvatarHyperDriveSettings.FromAvatar(avatar);
        Assert.False(routing.IsError, routing.Message);
        Assert.NotNull(routing.Result);

        var policy = SettingsManager.ReadHolonStoragePolicy(avatar);
        Assert.False(policy.IsError, policy.Message);
        Assert.Equal(HolonStorageMode.Materialized, policy.Result.EffectivePolicy.Mode);
    }
}

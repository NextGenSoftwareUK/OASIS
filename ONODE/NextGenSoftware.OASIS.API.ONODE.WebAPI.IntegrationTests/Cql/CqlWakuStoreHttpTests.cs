using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.WakuOASIS;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests;

// The Waku Store case of the reviewed public-source/Mongo HTTP fixture. It was lost when the shared
// test class was split into one class per provider (7 November 2026); qualify-waku-store-native.yml runs it.
public sealed class CqlWakuStoreHttpTests
{
    [Fact, Trait("Engine", "ReviewedPublicMongo")]
    public Task WakuStoreNativeHttp() => ReviewedPublicMongoHttpFixture.VerifyHttpAsync(
        ProviderType.WakuOASIS, owner =>
        {
            var hashes = Environment.GetEnvironmentVariable("COSMIC_WAKU_STORE_HASHES")!.Split(',');
            var descriptor = JsonSerializer.Serialize(new { sourceOwner = owner, messageHashes = hashes });
            return (WakuStoreQueryConfiguration.CreateSource(descriptor),
                hashes.Select(hash => WakuStoreQuerySource.LogicalId(owner, hash)).ToArray());
        });
}

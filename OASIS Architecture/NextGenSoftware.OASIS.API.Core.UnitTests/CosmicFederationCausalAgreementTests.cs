using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

[CollectionDefinition("HolonSealingPolicy", DisableParallelization = true)]
public sealed class HolonSealingPolicyCollection { }

/// <summary>X05: agreement across providers is proven by node-keyed version seals, never by priority or Version.</summary>
[Collection("HolonSealingPolicy")]
public sealed class CosmicFederationCausalAgreementTests : IDisposable
{
    private static readonly ProviderType[] Providers =
        { ProviderType.MongoDBOASIS, ProviderType.SQLLiteDBOASIS, ProviderType.Neo4jOASIS };
    private static readonly HolonSealKey Key = new("k1", "agreement-test-secret");
    private readonly IHolonSealPolicy previous = HolonSealing.Policy;

    private sealed class Policy : IHolonSealPolicy
    {
        public bool IsAvailable => true;
        public bool ShouldSeal(Guid ownerAvatarId, string appId) => true;
        public HolonSealKey SigningKey => Key;
        public HolonSealKey FindKey(string keyId) => keyId == Key.KeyId ? Key : null;
    }

    public CosmicFederationCausalAgreementTests() => HolonSealing.Policy = new Policy();
    public void Dispose() => HolonSealing.Policy = previous;

    private static CosmicQueryFieldCapability Field(string name, Type type) => new(name, type,
        new[] { CosmicQueryComparisonOperator.Equal }, Array.Empty<CosmicQueryStringOperator>(), supportsOrdering: true);
    private static readonly CosmicQueryCapabilities Capabilities = new(
        CosmicQueryFeatures.Metadata | CosmicQueryFeatures.Ordering | CosmicQueryFeatures.Paging,
        new[] { Field("Name", typeof(string)), Field("Id", typeof(Guid)) },
        Array.Empty<CosmicQueryMetadataCapability>());

    private sealed class Adapter(ProviderType provider, params IHolon[] rows) : ICosmicQueryStorageProvider
    {
        public ProviderType QueryProviderType => provider;
        public CosmicQueryCapabilities QueryCapabilities => Capabilities;
        public Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
            int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon
            => Task.FromResult(new OASISResult<IReadOnlyList<IHolon>>(rows));
    }

    private sealed record Version(Guid VersionId, string Seal, Guid PreviousVersionId, string PreviousSeal);

    private static Version First(string content)
        => new(Guid.NewGuid(), HolonSealing.ComputeSeal(Key, null, content), Guid.Empty, null);
    private static Version Next(Version parent, string content)
        => new(Guid.NewGuid(), HolonSealing.ComputeSeal(Key, parent.Seal, content), parent.VersionId, parent.Seal);

    private static Holon Copy(Guid id, Version version, string name, int versionNumber = 1, string keyId = "k1") => new()
    {
        Id = id, Name = name, Version = versionNumber, VersionId = version.VersionId, VersionSeal = version.Seal,
        PreviousVersionId = version.PreviousVersionId, PreviousVersionSeal = version.PreviousSeal, VersionSealKeyId = keyId
    };

    private static async Task<OASISResult<CosmicFederationResult>> Run(IHolon[] perProvider,
        Func<IReadOnlyList<CosmicFederationCopy>, CosmicFederationCopy>? resolver = null)
    {
        var options = CosmicFederationOptions.Create(identityMode: CosmicFederationIdentityMode.RequireAgreement,
            conflictResolver: resolver);
        Assert.False(options.IsError, options.Message);
        var plan = CosmicFederationPlanner.Plan(CosmicQuery<Holon>.Create(CosmicQueryScope.AllEligible), options.Result,
            Providers[0], Providers.Select(provider => new CosmicQueryTarget(provider, Capabilities)).ToArray());
        Assert.False(plan.IsError, plan.Message);
        var adapters = Providers.Select((provider, index) => new Adapter(provider, perProvider[index])).ToArray();
        return await CosmicFederationExecutor.ExecuteAsync(plan.Result, adapters);
    }

    [Fact]
    public async Task IdenticalSealedVersionsAgree()
    {
        var id = Guid.NewGuid(); var v = First("a");
        var result = await Run(Providers.Select(_ => (IHolon)Copy(id, v, "same")).ToArray());
        Assert.False(result.IsError, result.Message);
        var row = Assert.Single(result.Result.Rows);
        Assert.True(row.CausalAgreementEstablished);
        Assert.False(row.ConflictResolvedByCaller);
        Assert.Equal(3, row.Copies.Count);
    }

    [Fact]
    public async Task SealedDescendantWinsEvenWhenItsProviderAndVersionNumberSayOtherwise()
    {
        var id = Guid.NewGuid(); var v1 = First("a"); var v2 = Next(v1, "b");
        // The newest content sits on the last provider and carries a misleading low Version number.
        var result = await Run(new IHolon[] { Copy(id, v1, "old", 9), Copy(id, v1, "old", 9), Copy(id, v2, "new", 1) });
        Assert.False(result.IsError, result.Message);
        var row = Assert.Single(result.Result.Rows);
        Assert.True(row.CausalAgreementEstablished);
        Assert.Equal("new", row.Selected.Row.Name);
        Assert.Equal(ProviderType.Neo4jOASIS, row.Selected.Provider);
    }

    [Fact]
    public async Task ForkedVersionsAreRefusedWithoutAResolver()
    {
        var id = Guid.NewGuid(); var v1 = First("a");
        var result = await Run(new IHolon[] { Copy(id, v1, "base"), Copy(id, Next(v1, "left"), "left"), Copy(id, Next(v1, "right"), "right") });
        Assert.True(result.IsError);
        Assert.Equal("CQL_FEDERATION_CAUSAL_CONFLICT", result.ErrorCode);
    }

    [Fact]
    public async Task AuthoritativeResolverChoosesAmongForkedCopies()
    {
        var id = Guid.NewGuid(); var v1 = First("a");
        var result = await Run(new IHolon[] { Copy(id, v1, "base"), Copy(id, Next(v1, "left"), "left"), Copy(id, Next(v1, "right"), "right") },
            copies => copies.Single(copy => copy.Row.Name == "right"));
        Assert.False(result.IsError, result.Message);
        var row = Assert.Single(result.Result.Rows);
        Assert.False(row.CausalAgreementEstablished);
        Assert.True(row.ConflictResolvedByCaller);
        Assert.Equal("right", row.Selected.Row.Name);
    }

    [Fact]
    public async Task ResolverRefusalKeepsTheConflict()
    {
        var id = Guid.NewGuid(); var v1 = First("a");
        var copies = new IHolon[] { Copy(id, Next(v1, "l"), "l"), Copy(id, Next(v1, "r"), "r"), Copy(id, Next(v1, "m"), "m") };
        var refused = await Run(copies, _ => null);
        Assert.Equal("CQL_FEDERATION_CAUSAL_CONFLICT", refused.ErrorCode);
    }

    [Fact]
    public async Task SameVersionIdWithDifferentSealsIsAConflict()
    {
        var id = Guid.NewGuid(); var v1 = First("a");
        var tampered = v1 with { Seal = HolonSealing.ComputeSeal(Key, null, "tampered") };
        var result = await Run(new IHolon[] { Copy(id, v1, "a"), Copy(id, v1, "a"), Copy(id, tampered, "a") });
        Assert.Equal("CQL_FEDERATION_CAUSAL_CONFLICT", result.ErrorCode);
    }

    [Theory]
    [InlineData("")] [InlineData("unknown-key")]
    public async Task UnsealedOrUnknownKeyCopiesCannotProveAgreement(string keyId)
    {
        var id = Guid.NewGuid(); var v = First("a");
        var result = await Run(new IHolon[] { Copy(id, v, "a"), Copy(id, v, "a"), Copy(id, v, "a", keyId: keyId) });
        Assert.Equal("CQL_FEDERATION_AGREEMENT_UNPROVEN", result.ErrorCode);
    }

    [Fact]
    public async Task AgreementNeedsSealingConfigured()
    {
        HolonSealing.Policy = null;
        var options = CosmicFederationOptions.Create(identityMode: CosmicFederationIdentityMode.RequireAgreement).Result;
        var plan = CosmicFederationPlanner.Plan(CosmicQuery<Holon>.Create(), options, Providers[0],
            new[] { new CosmicQueryTarget(Providers[0], Capabilities) });
        Assert.Equal("CQL_FEDERATION_CAPABILITY_UNSUPPORTED", plan.ErrorCode);
        await Task.CompletedTask;
    }

    [Fact]
    public void ResolverIsOnlyAcceptedForAgreementMode()
        => Assert.True(CosmicFederationOptions.Create(conflictResolver: copies => copies[0]).IsError);
}

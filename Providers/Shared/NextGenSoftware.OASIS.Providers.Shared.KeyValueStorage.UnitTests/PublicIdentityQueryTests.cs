using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.UnitTests;

[TestClass]
public sealed class PublicIdentityQueryTests
{
    private sealed class QueryProvider : KeyValueStorageProviderBase, ICosmicQueryStorageProvider
    {
        public QueryProvider() : base(new InMemoryBackend())
            => ProviderType = new EnumValue<API.Core.Enums.ProviderType>(API.Core.Enums.ProviderType.GUNOASIS);

        public API.Core.Enums.ProviderType QueryProviderType => ProviderType.Value;
        public CosmicQueryCapabilities QueryCapabilities => BoundedIdentityCqlCompiler.Capabilities;

        public Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
            int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon
            => ExecutePublicIdentityQueryAsync(plan, maximumResults, cancellationToken);
    }

    private static async Task<(QueryProvider Provider, Guid Owner, Guid Id)> SavedAsync(bool isPublic)
    {
        var provider = new QueryProvider();
        Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
        var owner = Guid.NewGuid();
        var holon = new Holon { Id = Guid.NewGuid(), Name = "identity", IsPublic = isPublic, CreatedByAvatarId = owner };
        var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
        Assert.IsFalse(saved.IsError, saved.Message);
        return (provider, owner, holon.Id);
    }

    private static Task<OASISResult<IReadOnlyList<IHolon>>> QueryAsync(QueryProvider provider, Guid owner, params Guid[] ids)
    {
        var access = CosmicQueryReadAccess.AuthoritativeRecords(owner, provider.QueryProviderType, ids);
        var query = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(provider.QueryProviderType).Result)
            .WithReadAccess(access.Result).Result.Where(row => ids.Contains(row.Id));
        var plan = CosmicQueryPlanner.Plan(query.Result, provider.QueryProviderType,
            new[] { new CosmicQueryTarget(provider.QueryProviderType, provider.QueryCapabilities) });
        return provider.ExecuteCosmicQueryAsync(plan.Result);
    }

    [TestMethod]
    public async Task PublicHolonIsReturnedAndAnUnknownIdentityIsOmitted()
    {
        var (provider, owner, id) = await SavedAsync(isPublic: true);

        var result = await QueryAsync(provider, owner, id, Guid.NewGuid());

        Assert.IsFalse(result.IsError, result.Message);
        Assert.AreEqual(id, result.Result.Single().Id);
    }

    [TestMethod]
    public async Task PrivateHolonFailsWithoutPublishingRows()
    {
        var (provider, owner, id) = await SavedAsync(isPublic: false);

        var result = await QueryAsync(provider, owner, id);

        Assert.IsTrue(result.IsError);
        Assert.AreEqual("CQL_QUERY_FAILED", result.ErrorCode);
    }

    [TestMethod]
    public async Task InactiveProviderIsRejected()
    {
        var (provider, owner, id) = await SavedAsync(isPublic: true);
        await provider.DeActivateProviderAsync();

        var result = await QueryAsync(provider, owner, id);

        Assert.AreEqual("CQL_PROVIDER_INACTIVE", result.ErrorCode);
    }
}

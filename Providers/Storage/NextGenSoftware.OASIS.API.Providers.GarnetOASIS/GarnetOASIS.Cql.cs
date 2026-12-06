using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.GarnetOASIS;

public partial class GarnetOASIS
{
    // Reuse the encrypted transport executor, with a distinct storage authority.
    protected override ProviderType CqlAuthority => Core.Enums.ProviderType.GarnetOASIS;

    protected override OASISResult<IReadOnlyList<Guid>> CompileCqlSelection<T>(CosmicQuery<T> query)
        => GarnetCqlCompiler.Compile(query, QueryProviderType);

    public static GarnetOASIS ForOwnedSandboxQueries(string password, Guid probeId)
        => new OwnedSandboxReadSource(password, probeId);

    private sealed class OwnedSandboxReadSource(string password, Guid probeId) :
        GarnetOASIS($"garnet:6379,user=oasisreader,password={password},connectTimeout=3500,asyncTimeout=3500",
            () => PersistedPrivateKeyValueBackend.ResolveEnvironmentKey("CQL_GARNET_LOCAL_STORAGE_KEY")),
        ICosmicReadOnlyQueryActivation
    {
        public Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
            => ActivateOwnedSandboxQueryAsync(probeId, cancellationToken);
    }
}

/// <summary>Bounded identity selection for Garnet; native admission is a separate gate.</summary>
public static class GarnetCqlCompiler
{
    public static OASISResult<IReadOnlyList<Guid>> Compile<T>(CosmicQuery<T> query, ProviderType authority)
        where T : IHolon
        => BoundedIdentityCqlCompiler.Compile(query, authority, ProviderType.GarnetOASIS);
}

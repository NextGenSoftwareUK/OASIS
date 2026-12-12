using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.DenoDeployOASIS;

public sealed class DenoKvSandboxQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    private static readonly Uri Origin = new("https://denokv-owned:8443/");
    private readonly ExactSnapshotTransport transport = new();
    private readonly DenoKvConnectBackend backend;
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid probe;

    public DenoKvSandboxQuerySource(string readerToken, IReadOnlyList<Guid> catalogue)
    {
        if (readerToken is not { Length: 64 } || readerToken.Any(c => !char.IsAsciiHexDigitLower(c)) ||
            catalogue is not { Count: 3 } || catalogue.Any(id => id == Guid.Empty) ||
            catalogue.Distinct().Count() != catalogue.Count)
            throw new ArgumentException("The isolated Deno KV reader requires a restricted token and three exact Holon IDs.");

        probe = catalogue[0];
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Read-only exact teaching Holons through native Deno KV Connect.";
        ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Storage);
        backend = new DenoKvConnectBackend(Origin.AbsoluteUri, readerToken, transport);
        query = new BoundedPublicKeyValueQuery(QueryProviderType,
            (id, token) => backend.GetAsync($"oasis-teaching/{id:D}", token), 3, catalogue.ToHashSet());
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.DenoDeployOASIS;
    public CosmicQueryCapabilities QueryCapabilities => BoundedIdentityCqlCompiler.Capabilities;
    public bool IsQuerySourceActivated => IsProviderActivated;
    public bool AdmitsPublicIdentityLookup<T>(CosmicQuery<T> plan) where T : IHolon =>
        query.AdmitsPublicIdentityLookup(plan);

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        var result = await query.VerifyProbeAsync(probe, cancellationToken);
        IsProviderActivated = !result.IsError && result.Result;
        return result;
    }

    public override OASISResult<bool> ActivateProvider() => ActivateProviderAsync().GetAwaiter().GetResult();
    public override Task<OASISResult<bool>> ActivateProviderAsync() => ActivateQuerySourceAsync(default);

    public override OASISResult<bool> DeActivateProvider()
    {
        IsProviderActivated = false;
        return new(true);
    }

    public override Task<OASISResult<bool>> DeActivateProviderAsync() => Task.FromResult(DeActivateProvider());

    public Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
        int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon =>
        query.ExecuteAsync(plan, maximumResults, IsProviderActivated, false, cancellationToken);

    public void Dispose()
    {
        IsProviderActivated = false;
        backend.Dispose();
        transport.Dispose();
    }

    private sealed class ExactSnapshotTransport() : DelegatingHandler(
        new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false })
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method != HttpMethod.Post || request.RequestUri is not { IsAbsoluteUri: true } address ||
                (address != Origin && address != new Uri(Origin, "v2/snapshot_read")))
                throw new InvalidOperationException("The owned Deno KV transport admits only metadata and snapshot reads.");
            return base.SendAsync(request, cancellationToken);
        }
    }
}

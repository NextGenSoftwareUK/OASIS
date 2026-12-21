using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.NetlifyBlobsOASIS;

public sealed class NetlifyBlobsSandboxQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    private static readonly Uri Origin = new("https://netlify-owned:8443/");
    private readonly SocketsHttpHandler transport = new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false
    };
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private readonly NetlifyBlobsBackend backend;
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid probe;

    public NetlifyBlobsSandboxQuerySource(string readerToken, IReadOnlyList<Guid> catalogue)
    {
        if (readerToken is not { Length: 64 } || readerToken.Any(c => !char.IsAsciiHexDigitLower(c)) ||
            catalogue is not { Count: 3 } || catalogue.Any(id => id == Guid.Empty) ||
            catalogue.Distinct().Count() != catalogue.Count)
            throw new ArgumentException("The isolated Netlify Blobs reader requires a restricted token and three exact Holon IDs.");

        probe = catalogue[0];
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Read-only exact teaching Holons from the official Netlify Blobs runtime.";
        ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Storage);
        backend = new NetlifyBlobsBackend("oasis-sandbox", readerToken, "oasis", Origin.AbsoluteUri, transport,
            runtimeAccess: true);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, 3, catalogue.ToHashSet());
    }

    private async Task<string> ReadAsync(Guid id, CancellationToken cancellationToken)
    {
        var bytes = await backend.GetApplicationBytesAsync($"oasis-teaching/{id:D}", 1024 * 1024, cancellationToken);
        return bytes == null ? null! : StrictUtf8.GetString(bytes);
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.NetlifyBlobsOASIS;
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

}

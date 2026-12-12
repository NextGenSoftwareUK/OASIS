using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.FaunaOASIS;

public sealed class FaunaSandboxQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    private static readonly Uri Origin = new("https://fauna-owned:8443");
    private readonly HttpClient transport;
    private readonly FaunaOASIS backend;
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid probe;

    public FaunaSandboxQuerySource(string readerToken, IReadOnlyList<Guid> catalogue)
    {
        if (string.IsNullOrWhiteSpace(readerToken) || readerToken.Length > 256 || readerToken.Any(char.IsWhiteSpace) ||
            catalogue is not { Count: 3 } || catalogue.Any(id => id == Guid.Empty) ||
            catalogue.Distinct().Count() != catalogue.Count)
            throw new ArgumentException("The isolated Fauna reader requires a restricted token and three exact Holon IDs.");

        probe = catalogue[0];
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Read-only exact teaching Holons from the official local Fauna FQL engine.";
        ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Storage);
        transport = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false
        }) { MaxResponseContentBufferSize = 1024 * 1024, Timeout = TimeSpan.FromSeconds(15) };
        backend = new FaunaOASIS(readerToken, Origin.AbsoluteUri, transport);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, 3, catalogue.ToHashSet());
    }

    private async Task<string> ReadAsync(Guid id, CancellationToken cancellationToken)
    {
        var result = await backend.FqlAsync(
            $"oasis_holons.where(.id_field == {JsonSerializer.Serialize(id.ToString("D"))} && .is_deleted == false).first()?.data_json",
            cancellationToken);
        return result.GetString()!;
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.FaunaOASIS;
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
        transport.Dispose();
    }

}

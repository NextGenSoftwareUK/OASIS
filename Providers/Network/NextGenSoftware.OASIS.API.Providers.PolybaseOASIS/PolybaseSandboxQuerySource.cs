using System;
using System.Collections.Generic;
using System.IO;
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

namespace NextGenSoftware.OASIS.API.Providers.PolybaseOASIS;

public sealed class PolybaseSandboxQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    private const string Origin = "https://polybase-owned:8443/";
    private const string Collection = "oasis-sandbox/OASISHolons";
    private readonly HttpClient client;
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid probe;

    public PolybaseSandboxQuerySource(string reader, IReadOnlyList<Guid> catalogue)
    {
        if (reader is not { Length: 64 } || reader.Any(c => !char.IsAsciiHexDigitLower(c)) ||
            catalogue is not { Count: 3 } || catalogue.Any(id => id == Guid.Empty) ||
            catalogue.Distinct().Count() != catalogue.Count)
            throw new ArgumentException("The owned Polybase reader requires a restricted token and three exact Holon IDs.");

        probe = catalogue[0];
        client = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseCookies = false, UseProxy = false
        }) { BaseAddress = new Uri(Origin), MaxResponseContentBufferSize = 256 * 1024, Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", reader);
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Read-only teaching Holons from the official self-hosted Polybase database.";
        ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Storage);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, 3, catalogue.ToHashSet());
    }

    private async Task<string> ReadAsync(Guid id, CancellationToken cancellationToken)
    {
        var key = id.ToString("D");
        using var response = await client.GetAsync(
            $"v0/collections/{Uri.EscapeDataString(Collection)}/records/{key}", cancellationToken);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null!;
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancellationToken));
        var row = document.RootElement.GetProperty("data");
        if (row.GetProperty("id").GetString() != key || row.GetProperty("payload").GetString() is not { Length: > 0 } payload)
            throw new InvalidDataException("Polybase returned an invalid native record envelope.");
        return payload;
    }

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        var result = await query.VerifyProbeAsync(probe, cancellationToken);
        IsProviderActivated = !result.IsError && result.Result;
        return result;
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.PolybaseOASIS;
    public CosmicQueryCapabilities QueryCapabilities => BoundedIdentityCqlCompiler.Capabilities;
    public bool IsQuerySourceActivated => IsProviderActivated;
    public bool AdmitsPublicIdentityLookup<T>(CosmicQuery<T> plan) where T : IHolon => query.AdmitsPublicIdentityLookup(plan);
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
    public void Dispose() { IsProviderActivated = false; client.Dispose(); }
}

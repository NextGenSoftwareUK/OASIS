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
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

public sealed class ReservoirSandboxQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    private const string Endpoint = "https://reservoir-owned:8443/tokens/v7?tokens=";
    private readonly HttpClient client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false
    })
    {
        MaxResponseContentBufferSize = 128 * 1024,
        Timeout = TimeSpan.FromSeconds(12)
    };
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid owner;
    private readonly string contract;
    private readonly string reader;
    private readonly Dictionary<Guid, string> tokens;

    public ReservoirSandboxQuerySource(Guid owner, string contract, string reader, IReadOnlyList<Guid> catalogue)
    {
        if (owner == Guid.Empty || contract is not { Length: 42 } || !contract.StartsWith("0x", StringComparison.Ordinal) ||
            !contract.Skip(2).All(char.IsAsciiHexDigitLower) || reader is not { Length: 64 } ||
            !reader.All(char.IsAsciiHexDigitLower) || catalogue is not { Count: 3 } ||
            catalogue.Any(id => id == Guid.Empty) || catalogue.Distinct().Count() != catalogue.Count)
            throw new ArgumentException("The Reservoir reader requires a restricted owned index and three teaching identities.");
        this.owner = owner;
        this.contract = contract;
        this.reader = reader;
        tokens = catalogue.Zip(new[] { "91", "92", "93" }).ToDictionary(pair => pair.First, pair => pair.Second);
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Read-only teaching token identities indexed by the preserved Reservoir v7 engine.";
        ProviderCategory = new EnumValue<ProviderCategory>(global::NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory.StorageAndNetwork);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, 3, tokens.Keys.ToHashSet());
    }

    private async Task<string> ReadAsync(Guid key, CancellationToken cancellationToken)
    {
        var id = tokens[key];
        using var request = new HttpRequestMessage(HttpMethod.Get, Endpoint + Uri.EscapeDataString(contract + ":" + id));
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", reader);
        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);
        var records = document.RootElement.GetProperty("tokens");
        if (records.GetArrayLength() != 1)
            throw new InvalidDataException("Reservoir returned a different number of records for an exact teaching token.");
        var token = records[0].GetProperty("token");
        if (token.GetProperty("contract").GetString() != contract || token.GetProperty("tokenId").GetString() != id ||
            token.GetProperty("kind").GetString() != "erc721")
            throw new InvalidDataException("Reservoir returned a token outside the exact native ERC-721 catalogue.");
        var holon = new Holon
        {
            Id = key, Name = "Reservoir indexed token " + id,
            CreatedByAvatarId = owner, IsPublic = true, IsActive = true
        };
        holon.ProviderUniqueStorageKey[QueryProviderType] = contract + ":" + id;
        holon.MetaData["ReservoirTokenId"] = id;
        holon.MetaData["ReservoirTokenContract"] = contract;
        return StoredRecordJson.Serialize<IHolon>(holon);
    }

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        var result = await query.VerifyProbeAsync(tokens.Keys.First(), cancellationToken);
        IsProviderActivated = !result.IsError && result.Result;
        return result;
    }

    public ProviderType QueryProviderType => global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType.ReservoirOASIS;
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

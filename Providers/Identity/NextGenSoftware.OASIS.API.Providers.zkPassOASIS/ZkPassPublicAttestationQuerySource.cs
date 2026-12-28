using System;
using System.Collections.Generic;
using System.Text;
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
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.API.Providers.BlockscoutOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.zkPassOASIS;

public sealed class ZkPassPublicAttestationQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    private const long SepoliaChainId = 11155111;
    private const string Contract = "0x8c18c0436a8d6ea44c87bf5853f8d11b55cf0302";
    private const string Allocator = "0x19a567b3b212a5b35ba0e3b600fbed5c2ee9083d";
    private const string Schema = "f054300026574202926df30f80482551";
    private static readonly string[] Transactions = [
        "0xa3a9ee047af5fa7540f48ea9b4f815dbfb83f80c9351aef70cbfaa73408823ad",
        "0xedab49d2c2fb8957156950b911956c1b241a0f5bd35426453121c9ceb730da23",
        "0xcc2328dcfdb849ff967e0d9e4dfbfcadf44a01cf76161aefbcb8e9cc26ce8641"
    ];
    private readonly zkPassOASIS verifier = new();
    private readonly HttpClient client = new(NativeConnectionGuard.CreateGuardedHttpHandler())
    {
        MaxResponseContentBufferSize = 256 * 1024,
        Timeout = TimeSpan.FromSeconds(15)
    };
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid owner;
    private readonly string apiKey;
    private readonly Dictionary<Guid, string> transactions;

    public ZkPassPublicAttestationQuerySource(Guid owner, IReadOnlyList<Guid> catalogue, string apiKey = null)
    {
        this.apiKey = apiKey;
        if (owner == Guid.Empty || catalogue is not { Count: 3 } || catalogue.Any(id => id == Guid.Empty) ||
            catalogue.Distinct().Count() != catalogue.Count)
            throw new ArgumentException("The zkPass source requires exactly three teaching identities.");
        this.owner = owner;
        transactions = catalogue.Select((key, index) => (key, id: Transactions[index]))
            .ToDictionary(x => x.key, x => x.id);
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Public facts from genuinely verified Sepolia zkPass attestations.";
        ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Identity);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, 3, transactions.Keys.ToHashSet());
    }

    private async Task<string> ReadAsync(Guid key, CancellationToken cancellationToken)
    {
        var hash = transactions[key];
        var record = await ReadNativeAttestationAsync(client, verifier, hash, apiKey, cancellationToken);
        var holon = new Holon
        {
            Id = key, Name = (string)record.Fields["name"],
            CreatedByAvatarId = owner, IsPublic = true, IsActive = true
        };
        holon.ProviderUniqueStorageKey[QueryProviderType] = hash;
        foreach (var field in record.Fields.Where(field => field.Key != "name"))
            holon.MetaData[field.Key] = field.Value;
        return StoredRecordJson.Serialize<IHolon>(holon);
    }

    internal const string Source = "zkpass-sepolia-attestations";

    internal static async Task<NativeRecord> ReadNativeAttestationAsync(HttpClient client, zkPassOASIS verifier,
        string hash, string apiKey, CancellationToken cancellationToken)
    {
        var endpoint = new Uri(BlockscoutApi.BaseUrl(SepoliaChainId) + "transactions/" + hash);
        BlockscoutApi.RequireKey(endpoint, apiKey);
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        request.Headers.Authorization = BlockscoutApi.Authorization(apiKey);
        using var response = await client.SendAsync(request, cancellationToken);
        BlockscoutApi.EnsureAnswered(response);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancellationToken));
        var tx = document.RootElement;
        if (tx.GetProperty("hash").GetString() != hash || tx.GetProperty("status").GetString() != "ok" ||
            tx.GetProperty("method").GetString() != "attest" ||
            !string.Equals(tx.GetProperty("to").GetProperty("hash").GetString(), Contract, StringComparison.OrdinalIgnoreCase) ||
            !tx.GetProperty("block_number").TryGetUInt64(out var block) || block == 0 ||
            !tx.GetProperty("confirmations").TryGetUInt64(out var confirmations) || confirmations < 64)
            throw new InvalidDataException("The native Sepolia transaction did not confirm the reviewed zkPass attestation.");

        var fields = tx.GetProperty("decoded_input").GetProperty("parameters")[0].GetProperty("value");
        if (fields.GetArrayLength() != 8)
            throw new InvalidDataException("The native zkPass attestation tuple has an invalid shape.");
        string Field(int index) => fields[index].GetString() ?? throw new InvalidDataException("Missing zkPass attestation field.");
        static string TextId(string hex) => Encoding.ASCII.GetString(Convert.FromHexString(hex.AsSpan(2))).TrimEnd('\0');
        if (TextId(Field(1)) != Schema)
            throw new InvalidDataException("The native zkPass schema is outside the reviewed catalogue.");
        var recipient = Field(3);
        var proof = new ZkPassEvmProof(TextId(Field(0)), Field(2), Field(4), recipient,
            Allocator, Field(6), Field(5), Field(7));
        var verified = verifier.Verify(proof, Schema, recipient);
        if (verified.IsError || !verified.Result)
            throw new InvalidDataException("The native zkPass attestation failed allocator or validator verification.");

        return new NativeRecord(Source, hash, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["name"] = "Verified zkPass attestation at Sepolia block " + block,
            ["ZkPassAttestationTransaction"] = hash,
            ["ZkPassAttestationContract"] = Contract,
            ["ZkPassAttestationBlock"] = block,
            ["ZkPassSignatureVerified"] = true
        });
    }

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        try { BlockscoutApi.RequireKey(new Uri(BlockscoutApi.BaseUrl(SepoliaChainId)), apiKey); }
        catch (BlockscoutRefusedException refusal)
        {
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "CQL_SOURCE_UNAVAILABLE", Message = refusal.Message };
        }
        verifier.ActivateProvider();
        var result = await query.VerifyProbeAsync(transactions.Keys.First(), cancellationToken);
        IsProviderActivated = !result.IsError && result.Result;
        return result;
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.zkPassOASIS;
    public CosmicQueryCapabilities QueryCapabilities => BoundedIdentityCqlCompiler.Capabilities;
    public bool IsQuerySourceActivated => IsProviderActivated;
    public bool AdmitsPublicIdentityLookup<T>(CosmicQuery<T> plan) where T : IHolon => query.AdmitsPublicIdentityLookup(plan);
    public override OASISResult<bool> ActivateProvider() => ActivateProviderAsync().GetAwaiter().GetResult();
    public override Task<OASISResult<bool>> ActivateProviderAsync() => ActivateQuerySourceAsync(default);
    public override OASISResult<bool> DeActivateProvider()
    {
        IsProviderActivated = false;
        return verifier.DeActivateProvider();
    }
    public override Task<OASISResult<bool>> DeActivateProviderAsync() => Task.FromResult(DeActivateProvider());
    public Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
        int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon =>
        query.ExecuteAsync(plan, maximumResults, IsProviderActivated, false, cancellationToken);
    public void Dispose() { DeActivateProvider(); client.Dispose(); }
}

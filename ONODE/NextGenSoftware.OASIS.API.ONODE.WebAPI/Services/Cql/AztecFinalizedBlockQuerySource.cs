using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

internal sealed class AztecFinalizedBlockQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    private const string Endpoint = "https://aztec-mainnet.drpc.org/";
    private const string Rollup = "0xe37a2663cc9c119ba41572c40fab0bbb23a5402f";
    private const string Registry = "0x35b22e09ee0390539439e24f06da43d83f90e298";
    private const int RollupVersion = 2070860440;
    private const int ResponseLimit = 262144;
    private static readonly object MetadataOnly = new
    {
        includeTransactions = false, includeL1PublishInfo = false, includeAttestations = false
    };
    private static readonly BlockIdentity[] Reviewed =
    [
        new("2292b1f1-0069-b433-619b-128600dd787a", 78662,
            "0x2292b1f10069b433619b128600dd787a3ebba3a26efd283a9d4a6a85e316793f",
            "0x2ed2bb1e94ddfef6d5a3bbfc5bb7a601c266f2b20214ac9c5f54bccc22a9f376",
            "0x25236f0c9889786fc9357bf2b6872183e508ceee90ea1c6dc97210488b3978cd"),
        new("0ab9ffd9-0816-a399-0323-24f690486a59", 78663,
            "0x0ab9ffd90816a399032324f690486a59d73642e413047a54b56df0649e41cc29",
            "0x1341cd704f69c0812e794ba20e7a9159e27ff9b7165b19851f28f2e80f6c6bac",
            "0x2ed2bb1e94ddfef6d5a3bbfc5bb7a601c266f2b20214ac9c5f54bccc22a9f376"),
        new("187eb252-7ed9-f8af-3c59-5724adc9bafc", 78664,
            "0x187eb2527ed9f8af3c595724adc9bafc43171939bcecebeef79304b124626643",
            "0x1b16fa205bd24edace4b7b2b78f765aef965ac53ab7ee19155327b2e8788afe1",
            "0x1341cd704f69c0812e794ba20e7a9159e27ff9b7165b19851f28f2e80f6c6bac")
    ];
    private static readonly Dictionary<Guid, BlockIdentity> Catalogue = Reviewed.ToDictionary(row => row.Id);
    private readonly Guid owner;
    private readonly HttpClient client;
    private readonly SemaphoreSlim requests = new(1);
    private readonly BoundedPublicKeyValueQuery query;
    private int requestId;

    internal AztecFinalizedBlockQuerySource(Guid owner)
    {
        if (owner == Guid.Empty) throw new ArgumentException("The reviewed Aztec catalogue requires a projection owner.");
        this.owner = owner;
        var transport = (SocketsHttpHandler)NativeConnectionGuard.CreateGuardedHttpHandler();
        transport.UseCookies = false;
        client = new HttpClient(transport);
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Exact public Aztec finalized block metadata reported by the reviewed rollup node.";
        ProviderCategory = new EnumValue<ProviderCategory>(global::NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory.StorageAndNetwork);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, 1, Catalogue.Keys.ToHashSet());
    }

    public ProviderType QueryProviderType => global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType.AztecOASIS;
    public CosmicQueryCapabilities QueryCapabilities => BoundedIdentityCqlCompiler.Capabilities;
    public bool IsQuerySourceActivated => IsProviderActivated;
    public bool AdmitsPublicIdentityLookup<T>(CosmicQuery<T> plan) where T : IHolon =>
        query.AdmitsPublicIdentityLookup(plan);

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        try
        {
            var info = await ReadRpcAsync("aztec_getNodeInfo", [], cancellationToken);
            var addresses = info.GetProperty("l1ContractAddresses");
            if (info.GetProperty("nodeVersion").GetString() != "6.1.0" ||
                info.GetProperty("l1ChainId").GetInt32() != 1 ||
                info.GetProperty("rollupVersion").GetInt32() != RollupVersion ||
                !info.GetProperty("realProofs").GetBoolean() ||
                addresses.GetProperty("rollupAddress").GetString() != Rollup ||
                addresses.GetProperty("registryAddress").GetString() != Registry)
                throw new InvalidDataException("The configured Aztec Mainnet rollup identity differs.");
            var finalized = await ReadRpcAsync("aztec_getBlockNumber", ["finalized"], cancellationToken);
            if (finalized.GetInt64() < Reviewed[^1].Height)
                throw new InvalidDataException("The node does not report the exact catalogue as finalized.");

            var result = await query.VerifyProbeAsync(Reviewed[0].Id, cancellationToken);
            IsProviderActivated = !result.IsError && result.Result;
            return result;
        }
        catch (Exception error)
        {
            return new(false)
            {
                IsError = true,
                ErrorCount = 1,
                ErrorCode = cancellationToken.IsCancellationRequested ? "CQL_QUERY_CANCELLED" : "CQL_SOURCE_UNAVAILABLE",
                Message = "The reviewed Aztec finalized catalogue could not activate.",
                Exception = error
            };
        }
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

    private async Task<string> ReadAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!Catalogue.TryGetValue(id, out var expected))
            throw new InvalidDataException("The selected holon is outside the reviewed Aztec block catalogue.");

        var block = await ReadRpcAsync("aztec_getBlock", [expected.Height, MetadataOnly], cancellationToken);
        var fields = block.EnumerateObject().Select(value => value.Name).ToHashSet(StringComparer.Ordinal);
        if (!fields.SetEquals(["header", "archive", "hash", "checkpointNumber", "indexWithinCheckpoint", "number"]))
            throw new InvalidDataException("Aztec must return the reviewed metadata-only block shape.");

        var header = block.GetProperty("header");
        var archive = block.GetProperty("archive");
        var parentArchive = header.GetProperty("lastArchive");
        var checkpoint = block.GetProperty("checkpointNumber").GetInt64();
        var checkpointIndex = block.GetProperty("indexWithinCheckpoint").GetInt32();
        if (block.GetProperty("number").GetInt64() != expected.Height ||
            header.GetProperty("globalVariables").GetProperty("blockNumber").GetInt64() != expected.Height ||
            block.GetProperty("hash").GetString() != expected.Hash ||
            archive.GetProperty("root").GetString() != expected.Archive ||
            parentArchive.GetProperty("root").GetString() != expected.PreviousArchive ||
            archive.GetProperty("nextAvailableLeafIndex").GetInt64() < 1 ||
            parentArchive.GetProperty("nextAvailableLeafIndex").GetInt64() < 0 ||
            checkpoint < 1 || checkpointIndex < 0)
            throw new InvalidDataException("The Aztec block differs from the reviewed finalized identity.");

        return JsonSerializer.Serialize(new
        {
            id, createdByAvatarId = owner, isPublic = true, holonType = 0,
            name = "Aztec block " + expected.Height.ToString(CultureInfo.InvariantCulture),
            description = "Node-reported finalized block metadata",
            metaData = new Dictionary<string, object>
            {
                ["AztecBlockNumber"] = expected.Height,
                ["AztecBlockHash"] = expected.Hash,
                ["AztecCheckpointNumber"] = checkpoint,
                ["AztecIndexWithinCheckpoint"] = checkpointIndex,
                ["AztecArchiveRoot"] = expected.Archive,
                ["AztecPreviousArchiveRoot"] = expected.PreviousArchive,
                ["AztecRollup"] = Rollup
            }
        });
    }

    private async Task<JsonElement> ReadRpcAsync(string method, object[] parameters, CancellationToken cancellationToken)
    {
        await requests.WaitAsync(cancellationToken);
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(12));
            int id = Interlocked.Increment(ref requestId);
            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
            {
                Content = JsonContent.Create(new { jsonrpc = "2.0", id, method, @params = parameters })
            };
            request.Headers.Accept.ParseAdd("application/json");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            response.EnsureSuccessStatusCode();
            await response.Content.LoadIntoBufferAsync(ResponseLimit, deadline.Token);
            using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(deadline.Token),
                new JsonDocumentOptions { MaxDepth = 24, AllowDuplicateProperties = false });
            var root = document.RootElement;
            if (root.EnumerateObject().Count() != 3 || root.GetProperty("jsonrpc").GetString() != "2.0" ||
                root.GetProperty("id").GetInt32() != id || !root.TryGetProperty("result", out var result))
                throw new InvalidDataException("The native Aztec JSON-RPC envelope does not match the request.");
            await Task.Delay(250, deadline.Token);
            return result.Clone();
        }
        finally { requests.Release(); }
    }

    public void Dispose()
    {
        IsProviderActivated = false;
        client.Dispose();
    }

    private sealed record BlockIdentity(string Key, long Height, string Hash, string Archive, string PreviousArchive)
    {
        public Guid Id { get; } = Guid.Parse(Key);
    }
}

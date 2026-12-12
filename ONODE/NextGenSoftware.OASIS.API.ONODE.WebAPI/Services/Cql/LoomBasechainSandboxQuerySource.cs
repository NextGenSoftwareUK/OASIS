using System;
using System.Collections.Generic;
using System.Globalization;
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

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

internal sealed class LoomBasechainSandboxQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    private static readonly Uri Origin = new("https://loom-basechain-owned:8443/");
    private readonly HttpClient client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false
    }) { BaseAddress = Origin };

    private readonly Guid owner;
    private readonly IReadOnlyDictionary<Guid, NativeHeader> catalogue;
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid probe;

    public LoomBasechainSandboxQuerySource(Guid owner, IReadOnlyList<NativeHeader> headers)
    {
        if (owner == Guid.Empty || headers is not { Count: 3 } ||
            headers.Any(h => h.Id == Guid.Empty || !CanonicalHash(h.Hash) || !CanonicalHash(h.Parent)) ||
            headers.Select(h => h.Id).Distinct().Count() != 3 ||
            headers.Select(h => h.Hash).Distinct(StringComparer.Ordinal).Count() != 3 ||
            !headers.Select(h => h.Height).SequenceEqual([2, 3, 4]) ||
            headers[1].Parent != headers[0].Hash || headers[2].Parent != headers[1].Hash)
            throw new ArgumentException("The owned Loom Basechain catalogue requires three exact linked native headers.");

        this.owner = owner;
        probe = headers[0].Id;
        catalogue = headers.ToDictionary(h => h.Id);
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Exact header metadata from a dedicated Loom Basechain fixture.";
        ProviderCategory = new EnumValue<ProviderCategory>(global::NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory.StorageAndNetwork);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, 3, catalogue.Keys.ToHashSet());
    }

    public sealed record NativeHeader(Guid Id, int Height, string Hash, string Parent);

    public ProviderType QueryProviderType => global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType.BasechainOASIS;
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

    private async Task<string> ReadAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!catalogue.TryGetValue(id, out var expected))
            throw new InvalidDataException("The selected Loom identity is outside the configured catalogue.");

        using var response = await client.GetAsync("headers/" + expected.Height.ToString(CultureInfo.InvariantCulture),
            HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(262144, cancellationToken);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancellationToken),
            new JsonDocumentOptions { MaxDepth = 24, AllowDuplicateProperties = false });
        var root = document.RootElement;
        var header = root.GetProperty("result");
        var number = Quantity(header.GetProperty("number").GetString());
        var timestamp = Quantity(header.GetProperty("timestamp").GetString());
        if (root.GetProperty("jsonrpc").GetString() != "2.0" || root.GetProperty("id").GetInt32() != expected.Height ||
            root.EnumerateObject().Count() != 3 || number != expected.Height || timestamp < 1 ||
            header.GetProperty("hash").GetString() != expected.Hash || header.GetProperty("parentHash").GetString() != expected.Parent)
            throw new InvalidDataException("The live Loom Basechain header differs from the owned native catalogue.");

        return JsonSerializer.Serialize(new
        {
            id, createdByAvatarId = owner, isPublic = true, holonType = 0,
            name = "Loom Basechain block " + number.ToString(CultureInfo.InvariantCulture),
            metaData = new Dictionary<string, object>
            {
                ["LoomBasechainBlockNumber"] = number,
                ["LoomBasechainBlockHash"] = expected.Hash,
                ["LoomBasechainParentHash"] = expected.Parent,
                ["LoomBasechainTimestamp"] = timestamp
            }
        });
    }

    public void Dispose()
    {
        IsProviderActivated = false;
        client.Dispose();
    }

    private static bool CanonicalHash(string value) => value is { Length: 66 } &&
        value.StartsWith("0x", StringComparison.Ordinal) && value.Skip(2).All(char.IsAsciiHexDigitLower);

    private static long Quantity(string value)
    {
        if (value is not { Length: >= 3 and <= 18 } || !value.StartsWith("0x", StringComparison.Ordinal) ||
            !long.TryParse(value.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var result) ||
            result < 0 || value != "0x" + result.ToString("x", CultureInfo.InvariantCulture))
            throw new InvalidDataException("Loom returned an invalid native quantity.");
        return result;
    }
}

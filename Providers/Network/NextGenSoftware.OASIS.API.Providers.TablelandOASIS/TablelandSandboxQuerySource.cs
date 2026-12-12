using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.TablelandOASIS;

public sealed partial class TablelandSandboxQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    private static readonly Uri Validator = new("https://tableland-owned:8443/");
    private readonly HttpClient client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false
    }) { BaseAddress = Validator };
    private readonly string table;
    private readonly Guid probe;
    private readonly BoundedPublicKeyValueQuery query;

    [GeneratedRegex(@"\Aoasis_cql_31337_[1-9][0-9]{0,18}\z", RegexOptions.CultureInvariant)]
    private static partial Regex FixtureTable();

    public TablelandSandboxQuerySource(string table, IReadOnlyList<Guid> catalogue)
    {
        if (table == null || !FixtureTable().IsMatch(table) || catalogue is not { Count: 3 } ||
            catalogue.Any(id => id == Guid.Empty) || catalogue.Distinct().Count() != catalogue.Count)
            throw new ArgumentException("The owned Tableland source requires a native fixture table and three exact IDs.");

        this.table = table;
        probe = catalogue[0];
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Storage);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Exact public teaching holons from an owned Tableland validator.";
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, 3, catalogue.ToHashSet());
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.TablelandOASIS;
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
        var key = id.ToString("D");
        var statement = $"SELECT id, data_json FROM {table} WHERE id = '{key}' AND is_public = 1 AND is_deleted = 0 LIMIT 2";
        using var response = await client.GetAsync("api/v1/query?format=objects&statement=" + Uri.EscapeDataString(statement),
            HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(1024 * 1024, cancellationToken);
        using var rows = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancellationToken));
        var result = rows.RootElement;
        if (result.ValueKind != JsonValueKind.Array || result.GetArrayLength() > 1)
            throw new InvalidDataException("Tableland returned an invalid exact-key row set.");
        if (result.GetArrayLength() == 0) return null!;
        if (result[0].GetProperty("id").GetString() != key)
            throw new InvalidDataException("Tableland returned a mismatched teaching holon.");
        var value = result[0].GetProperty("data_json");
        return value.ValueKind switch
        {
            JsonValueKind.Object => value.GetRawText(),
            JsonValueKind.String when value.GetString() is { Length: > 0 } json => json,
            _ => throw new InvalidDataException("Tableland returned an invalid JSON teaching payload.")
        };
    }

    public void Dispose()
    {
        IsProviderActivated = false;
        client.Dispose();
    }
}

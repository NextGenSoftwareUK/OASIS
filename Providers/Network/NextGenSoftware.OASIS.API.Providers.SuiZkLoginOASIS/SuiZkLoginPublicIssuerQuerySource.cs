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
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.SuiZkLoginOASIS;

public sealed class SuiZkLoginPublicIssuerQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    private const string Endpoint = "https://graphql.mainnet.sui.io/graphql";
    private const string Mainnet = "4btiuiMPvEENsttpZC7CZ53DruC3MAgfznDbASZ7DR6S";
    private const string SystemObject = "0x0000000000000000000000000000000000000000000000000000000000000007";
    private const string AuthenticatorType = "0x0000000000000000000000000000000000000000000000000000000000000002::authenticator_state::AuthenticatorState";
    private const string RegistryQuery = """
        query {
          chainIdentifier
          object(address: "0x0000000000000000000000000000000000000000000000000000000000000007") {
            address version digest
            asMoveObject { contents { type { repr } } }
            dynamicField(name: {literal: "1u64"}) {
              value { ... on MoveValue { type { repr } json } }
            }
          }
        }
        """;
    private static readonly string[] Issuers =
        ["https://accounts.google.com", "https://appleid.apple.com", "https://www.facebook.com"];
    private readonly HttpClient client = new(NativeConnectionGuard.CreateGuardedHttpHandler())
    {
        MaxResponseContentBufferSize = 256 * 1024,
        Timeout = TimeSpan.FromSeconds(15)
    };
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid owner;
    private readonly Dictionary<Guid, string> issuers;

    public SuiZkLoginPublicIssuerQuerySource(Guid owner, IReadOnlyList<Guid> catalogue)
    {
        if (owner == Guid.Empty || catalogue is not { Count: 3 } || catalogue.Any(id => id == Guid.Empty) ||
            catalogue.Distinct().Count() != catalogue.Count)
            throw new ArgumentException("The Sui zkLogin source requires exactly three teaching identities.");
        this.owner = owner;
        issuers = catalogue.Select((key, index) => (key, id: Issuers[index]))
            .ToDictionary(x => x.key, x => x.id);
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Public zkLogin issuer metadata from the native Sui authenticator state.";
        ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Blockchain);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, 3, issuers.Keys.ToHashSet());
    }

    private async Task<string> ReadAsync(Guid key, CancellationToken cancellationToken)
    {
        // The Sui GraphQL gateway requires a Content-Length on HTTP/1.1 requests.
        using var body = new StringContent(JsonSerializer.Serialize(new { query = RegistryQuery }),
            System.Text.Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(Endpoint, body, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(cancellationToken));
        var envelope = document.RootElement;
        if (envelope.TryGetProperty("errors", out _))
            throw new InvalidDataException("Sui GraphQL did not return the reviewed authenticator state.");
        var data = envelope.GetProperty("data");
        var root = data.GetProperty("object");
        var digest = root.GetProperty("digest").GetString();
        var dynamicValue = root.GetProperty("dynamicField").GetProperty("value");
        if (data.GetProperty("chainIdentifier").GetString() != Mainnet ||
            root.GetProperty("address").GetString() != SystemObject ||
            root.GetProperty("asMoveObject").GetProperty("contents").GetProperty("type").GetProperty("repr").GetString() != AuthenticatorType ||
            dynamicValue.GetProperty("type").GetProperty("repr").GetString() != AuthenticatorType + "Inner" ||
            !root.GetProperty("version").TryGetUInt64(out var version) || version == 0 ||
            digest is not { Length: >= 43 and <= 44 })
            throw new InvalidDataException("The native Sui authenticator identity differs from the reviewed mainnet object.");

        var entries = dynamicValue.GetProperty("json").GetProperty("active_jwks");
        if (entries.GetArrayLength() > 512)
            throw new InvalidDataException("The Sui authenticator registry exceeds the teaching read budget.");
        var issuer = issuers[key];
        var count = 0;
        ulong newest = 0;
        var keyIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries.EnumerateArray())
        {
            var identity = entry.GetProperty("jwk_id");
            if (identity.GetProperty("iss").GetString() != issuer) continue;
            var jwk = entry.GetProperty("jwk");
            var keyId = identity.GetProperty("kid").GetString();
            if (keyId is not { Length: > 0 and <= 256 } ||
                jwk.GetProperty("kty").GetString() != "RSA" || jwk.GetProperty("alg").GetString() != "RS256" ||
                !ulong.TryParse(entry.GetProperty("epoch").GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var epoch) ||
                !keyIds.Add(keyId))
                throw new InvalidDataException("The Sui zkLogin teaching issuer returned an invalid active key.");
            count++;
            newest = Math.Max(newest, epoch);
        }

        if (count == 0) return null!;
        var holon = new Holon
        {
            Id = key, Name = "Sui zkLogin issuer " + issuer,
            CreatedByAvatarId = owner, IsPublic = true, IsActive = true
        };
        holon.ProviderUniqueStorageKey[QueryProviderType] = issuer;
        holon.MetaData["SuiZkLoginIssuer"] = issuer;
        holon.MetaData["SuiZkLoginActiveKeyCount"] = count;
        holon.MetaData["SuiZkLoginMostRecentKeyEpoch"] = newest;
        holon.MetaData["SuiZkLoginAuthenticatorDigest"] = digest;
        return StoredRecordJson.Serialize<IHolon>(holon);
    }

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        var result = await query.VerifyProbeAsync(issuers.Keys.First(), cancellationToken);
        IsProviderActivated = !result.IsError && result.Result;
        return result;
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.SuiZkLoginOASIS;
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

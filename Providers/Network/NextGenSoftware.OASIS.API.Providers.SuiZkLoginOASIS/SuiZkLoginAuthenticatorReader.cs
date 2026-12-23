using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.SuiZkLoginOASIS;

internal sealed class SuiZkLoginAuthenticatorReader : IDisposable
{
    internal const string Endpoint = "https://graphql.mainnet.sui.io/graphql";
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
    internal static readonly string[] Issuers =
        ["https://accounts.google.com", "https://appleid.apple.com", "https://www.facebook.com"];
    private readonly HttpClient client = new(NativeConnectionGuard.CreateGuardedHttpHandler())
    {
        MaxResponseContentBufferSize = 256 * 1024,
        Timeout = TimeSpan.FromSeconds(15)
    };

    internal sealed record Observation(string Issuer, int ActiveKeyCount, ulong MostRecentKeyEpoch, string Digest);

    internal async Task<IReadOnlyList<Observation>> ReadAsync(IReadOnlyList<string> issuers, CancellationToken cancellationToken)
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
            throw new InvalidDataException("The Sui authenticator registry exceeds the read budget.");
        return issuers.Select(issuer => Summarize(entries, issuer, digest)).ToArray();
    }

    private static Observation Summarize(JsonElement entries, string issuer, string digest)
    {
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
                throw new InvalidDataException("The Sui zkLogin issuer returned an invalid active key.");
            count++;
            newest = Math.Max(newest, epoch);
        }

        return new Observation(issuer, count, newest, digest);
    }

    public void Dispose() => client.Dispose();
}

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
using Solnet.Wallet;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;
using PType = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS;

/// <summary>Explicit native public-account metadata profile. No wallet, signing,
/// memo decoding, account-data download, history scan or source mutations.</summary>
public sealed class SolanaPublicAccountMetadataSource : KeyValueStorageProviderBase,
    ICosmicQueryStorageProvider, ICosmicReadOnlyQueryActivation, IDisposable
{
    public const string AddressMetadata = "SolanaAccountAddress";
    private const string Prefix = "solana-public-metadata/";
    private readonly AccountsBackend accounts;
    private bool disposed;

    public SolanaPublicAccountMetadataSource(HttpClient client, Uri rpc, string genesis,
        IEnumerable<string> addresses, Guid sourceOwner, bool ownsClient = false)
        : this(new AccountsBackend(client, rpc, genesis, addresses, sourceOwner, ownsClient)) { }

    private SolanaPublicAccountMetadataSource(AccountsBackend accounts) : base(accounts, Prefix)
    {
        this.accounts = accounts;
        ProviderName = "SolanaOASIS";
        ProviderDescription = "Read-only finalized public Solana account metadata; no wallet or account-data download";
        ProviderType = new EnumValue<PType>(PType.SolanaOASIS);
        ProviderCategory = new EnumValue<Core.Enums.ProviderCategory>(Core.Enums.ProviderCategory.StorageAndNetwork);
    }

    public PType QueryProviderType => PType.SolanaOASIS;
    internal static CosmicQueryCapabilities PublicAccountCapabilities { get; } =
        CosmicQueryCapabilities.ForStringMetadataKeyLookup(AddressMetadata, 44, 8);
    public CosmicQueryCapabilities QueryCapabilities => PublicAccountCapabilities;

    /// <summary>Separate host query-profile configuration, never the existing
    /// signed Solana storage settings. Reject unknown fields rather than ignore keys.</summary>
    public static SolanaPublicAccountMetadataSource FromJson(string json) =>
        new(CreateAccounts(json, null));

    internal static AccountsBackend CreateAccounts(string json, HttpClient sharedClient)
    {
        if (json == null || json.Length > 16384) throw new ArgumentException("Bounded explicit Solana query source required.");
        using var document = JsonDocument.Parse(json);
        Unique(document.RootElement);
        var root = document.RootElement;
        var fields = new[] { "schema", "rpcUrl", "genesisHash", "addresses", "sourceOwner" };
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != fields.Length ||
            root.EnumerateObject().Any(property => !fields.Contains(property.Name, StringComparer.Ordinal)) ||
            root.GetProperty("schema").GetInt32() != 1 || root.GetProperty("addresses").GetArrayLength() > 8)
            throw new ArgumentException("An explicit public account source schema is required; no signer settings are accepted.");
        var client = sharedClient ??
            new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler()) { Timeout = TimeSpan.FromSeconds(15) };
        try
        {
            return new(client, new Uri(root.GetProperty("rpcUrl").GetString(), UriKind.Absolute),
                root.GetProperty("genesisHash").GetString(),
                root.GetProperty("addresses").EnumerateArray().Select(value => value.GetString()).ToArray(),
                root.GetProperty("sourceOwner").GetGuid(), ownsClient: sharedClient == null);
        }
        catch { if (sharedClient == null) client.Dispose(); throw; }
    }

    public override Task<OASISResult<bool>> ActivateProviderAsync() => ActivateQuerySourceAsync(default);

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            await accounts.VerifyAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            IsProviderActivated = true;
            return new(true);
        }
        catch (Exception error)
        {
            IsProviderActivated = false;
            return new() { IsError = true, ErrorCount = 1, ErrorCode = error is OperationCanceledException
                ? "CQL_QUERY_CANCELLED" : "CQL_SOURCE_UNAVAILABLE", Message = "Public Solana account source activation failed.", Exception = error };
        }
    }

    public Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
        int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon =>
        ExecutePublicAccountQueryAsync(accounts, IsProviderActivated && !disposed, plan, maximumResults, cancellationToken);

    internal static async Task<OASISResult<IReadOnlyList<IHolon>>> ExecutePublicAccountQueryAsync<T>(
        AccountsBackend accounts, bool active, CosmicQueryPlan<T> plan, int maximumResults,
        CancellationToken cancellationToken) where T : IHolon
    {
        try
        {
            if (plan == null || plan.Targets.Count != 1 || plan.Targets[0].Provider != PType.SolanaOASIS)
                return Failure("CQL_PLAN_TARGET_UNAVAILABLE", "One explicitly admitted public Solana source is required.");
            if (maximumResults is < 1 or > 10000) return Failure("CQL_QUERY_LIMIT", "A bounded result budget is required.");
            if (accounts == null) return Failure("CQL_CAPABILITY_UNSUPPORTED", "Configure the reviewed Solana public account catalogue first.");
            var capabilities = PublicAccountCapabilities;
            var admitted = capabilities.AdmitPlan(plan);
            if (admitted.IsError) return Failure(admitted.ErrorCode, admitted.Message);
            IReadOnlyList<string> keys;
            if (capabilities.StringKeySetLookup.IsKeySetQuery(plan.Query))
            {
                var selected = capabilities.StringKeySetLookup.SelectKeys(plan.Query);
                if (selected.IsError) return Failure(selected.ErrorCode, selected.Message);
                keys = selected.Result;
            }
            else
            {
                var selected = capabilities.StringPointLookup.SelectKey(plan.Query);
                if (selected.IsError) return Failure(selected.ErrorCode, selected.Message);
                keys = new[] { selected.Result };
            }
            if (keys.Any(key => !accounts.Addresses.Contains(key, StringComparer.Ordinal)))
                return Failure("CQL_INVALID_SOURCE_KEY", "Select addresses from the configured public catalogue.");
            cancellationToken.ThrowIfCancellationRequested();
            if (!active) return Failure("CQL_PROVIDER_INACTIVE", "Activate the configured public source first.");
            var native = await accounts.ReadAsync(keys, cancellationToken);
            var rows = native.Where(row => plan.Query.ReadAccess == null || plan.Query.ReadAccess.CanRead(row))
                .Skip(plan.Query.Offset).Take(plan.Query.Limit ?? native.Count).ToArray();
            if (rows.Length > maximumResults) return Failure("CQL_QUERY_LIMIT", "The complete source page exceeds the result budget.");
            cancellationToken.ThrowIfCancellationRequested();
            return new(Array.AsReadOnly(rows)) { IsLoaded = true, LoadedCount = rows.Length };
        }
        catch (OperationCanceledException error) { return Failure("CQL_QUERY_CANCELLED", "Solana query cancelled; no partial rows.", error); }
        catch (Exception error) { return Failure("CQL_QUERY_FAILED", "Public Solana account query failed; no partial rows.", error); }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true; IsProviderActivated = false; accounts.Dispose();
    }

    private static OASISResult<IReadOnlyList<IHolon>> Failure(string code, string message, Exception error = null)
        => new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = error };

    private static void Address(string value)
    {
        if (value == null || value.Length is < 32 or > 44) throw new ArgumentException("A canonical 32-byte base58 address/hash is required.");
        var key = new PublicKey(value);
        if (key.KeyBytes.Length != 32 || new PublicKey(key.KeyBytes).Key != value)
            throw new ArgumentException("A canonical 32-byte base58 address/hash is required.");
    }

    private static void Unique(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in value.EnumerateObject())
            {
                if (!seen.Add(property.Name)) throw new InvalidDataException("Duplicate native/configuration property.");
                Unique(property.Value);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (var entry in value.EnumerateArray()) Unique(entry);
    }

    private static async Task<JsonElement> RpcAsync(HttpClient client, Uri rpc, string method, object[] parameters, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var request = new HttpRequestMessage(HttpMethod.Post, rpc) {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method, @params = parameters }) };
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(token);
        using var body = new MemoryStream(); var buffer = new byte[8192]; int count;
        while ((count = await stream.ReadAsync(buffer.AsMemory(), token)) != 0)
        {
            if (body.Length + count > 65536) throw new InvalidDataException("Native metadata response exceeds 64KiB.");
            body.Write(buffer, 0, count);
        }
        using var document = JsonDocument.Parse(body.ToArray(), new JsonDocumentOptions { MaxDepth = 16 });
        Unique(document.RootElement);
        var root = document.RootElement;
        if (root.GetProperty("jsonrpc").GetString() != "2.0" || root.GetProperty("id").GetInt32() != 1 ||
            root.TryGetProperty("error", out _)) throw new InvalidDataException("Native RPC envelope failed validation.");
        token.ThrowIfCancellationRequested();
        return root.GetProperty("result").Clone();
    }

    /// <summary>Read exact finalized Solana metadata without downloading account bodies.</summary>
    public static async Task<IReadOnlyList<NativeRecord>> ReadFinalizedNativeRecordsAsync(
        HttpClient client, Uri rpc, string genesis, string sourceName, IReadOnlyList<string> keys, CancellationToken token)
    {
        if (keys == null || keys.Count is < 1 or > 8 || keys.Distinct(StringComparer.Ordinal).Count() != keys.Count)
            throw new ArgumentException("One to eight unique public accounts required.", nameof(keys));
        foreach (var key in keys) Address(key);
        return await ReadNativeRecordsAsync(client, rpc, genesis, sourceName, keys, token);
    }

    private static async Task<IReadOnlyList<NativeRecord>> ReadNativeRecordsAsync(
        HttpClient client, Uri rpc, string genesis, string sourceName, IReadOnlyList<string> keys, CancellationToken token)
    {
        var identity = await RpcAsync(client, rpc, "getGenesisHash", Array.Empty<object>(), token);
        if (identity.GetString() != genesis) throw new InvalidDataException("Native cluster identity differs from the pinned source.");
        var result = await RpcAsync(client, rpc, "getMultipleAccounts", new object[] { keys.ToArray(), new {
            encoding = "base64", commitment = "finalized", dataSlice = new { offset = 0, length = 0 } } }, token);
        var slot = result.GetProperty("context").GetProperty("slot").GetUInt64();
        var values = result.GetProperty("value");
        if (values.GetArrayLength() != keys.Count) throw new InvalidDataException("Native account selection is incomplete.");
        var rows = new List<NativeRecord>();
        for (var index = 0; index < keys.Count; index++)
        {
            var value = values[index];
            if (value.ValueKind == JsonValueKind.Null) continue; // Authoritative absence in the complete native response.
            var data = value.GetProperty("data");
            if (data.ValueKind != JsonValueKind.Array || data.GetArrayLength() != 2 ||
                data[0].GetString() != "" || data[1].GetString() != "base64")
                throw new InvalidDataException("Metadata-only RPC must return no account data.");
            var nativeOwner = value.GetProperty("owner").GetString(); Address(nativeOwner);
            string Number(string name) => value.GetProperty(name).GetUInt64().ToString(CultureInfo.InvariantCulture);
            var fields = new Dictionary<string, object> {
                ["name"] = "Solana account " + keys[index],
                ["description"] = "Public finalized Solana account metadata. Account data is not downloaded.",
                [AddressMetadata] = keys[index], ["SolanaGenesisHash"] = genesis,
                ["SolanaSlot"] = slot.ToString(CultureInfo.InvariantCulture), ["SolanaCommitment"] = "finalized",
                ["SolanaAccountOwner"] = nativeOwner, ["SolanaLamports"] = Number("lamports"),
                ["SolanaRentEpoch"] = Number("rentEpoch"), ["SolanaAccountSpace"] = Number("space"),
                ["SolanaExecutable"] = value.GetProperty("executable").GetBoolean()
            };
            rows.Add(new NativeRecord(sourceName, keys[index], fields));
        }
        token.ThrowIfCancellationRequested();
        return rows.AsReadOnly();
    }

    internal sealed class AccountsBackend : IKeyValueBackend, IDisposable
    {
        public bool IsReadOnly => true;
        private readonly HttpClient client;
        private readonly Uri rpc;
        private readonly string genesis, sourceName;
        private readonly Guid owner;
        private readonly bool ownsClient;
        private readonly Dictionary<string, string> records;
        public IReadOnlyList<string> Addresses { get; }

        public AccountsBackend(HttpClient client, Uri rpc, string genesis, IEnumerable<string> addresses, Guid owner, bool ownsClient)
        {
            ArgumentNullException.ThrowIfNull(client);
            if (rpc == null || rpc.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(rpc.UserInfo) ||
                !string.IsNullOrEmpty(rpc.Query) || !string.IsNullOrEmpty(rpc.Fragment) || owner == Guid.Empty)
                throw new ArgumentException("Explicit credential-free HTTPS RPC and source identity required.");
            Address(genesis);
            var keys = addresses?.Take(9).ToArray() ?? throw new ArgumentNullException(nameof(addresses));
            if (keys.Length is < 1 or > 8 || keys.Distinct(StringComparer.Ordinal).Count() != keys.Length)
                throw new ArgumentException("One to eight unique public accounts required.");
            foreach (var key in keys) Address(key);
            this.client = client; this.rpc = rpc; this.genesis = genesis; this.owner = owner; this.ownsClient = ownsClient;
            Addresses = Array.AsReadOnly(keys);
            sourceName = "solana-public-accounts:" + genesis;
            records = keys.ToDictionary(key => Prefix + "holon/" +
                NativeRecordHolonMapper.StableHolonId(owner, PType.SolanaOASIS, sourceName, key).ToString("N"), key => key);
        }

        public async Task<IReadOnlyList<IHolon>> ReadAsync(IReadOnlyList<string> keys, CancellationToken token)
        {
            var records = await ReadNativeRecordsAsync(client, rpc, genesis, sourceName, keys, token);
            var rows = new List<IHolon>(records.Count);
            foreach (var record in records)
            {
                var mapped = NativeRecordHolonMapper.CreateHolon(owner, PType.SolanaOASIS,
                    record, NativeDataMapping.ForSource(sourceName));
                if (mapped.IsError) throw new InvalidDataException(mapped.ErrorCode);
                var row = mapped.Result;
                row.CreatedByAvatarId = owner; row.IsPublic = true; row.IsActive = true; row.Children = Array.Empty<IHolon>();
                row.ProviderUniqueStorageKey[PType.SolanaOASIS] = record.NativeKey;
                rows.Add(row);
            }
            token.ThrowIfCancellationRequested();
            return rows.AsReadOnly();
        }

        public async Task VerifyAsync(CancellationToken cancellationToken = default)
        {
            var rows = await ReadAsync(Addresses, cancellationToken);
            if (rows.Count != Addresses.Count) throw new InvalidDataException("Configured probe accounts are missing.");
        }

        public async Task<string> GetAsync(string key, CancellationToken cancellationToken = default)
        {
            if (!records.TryGetValue(key, out var address)) return null;
            var rows = await ReadAsync(new[] { address }, cancellationToken);
            return rows.Count == 0 ? null : StoredRecordJson.Serialize<IHolon>(rows[0]);
        }
        public Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult<IReadOnlyList<string>>(Array.AsReadOnly(records.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)).ToArray()));
        }
        public Task PutAsync(string key, string value, CancellationToken cancellationToken = default)
            => Task.FromException(new NotSupportedException("Public Solana account metadata is read-only."));
        public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
            => Task.FromException(new NotSupportedException("Public Solana account metadata is read-only."));
        public void Dispose() { if (ownsClient) client.Dispose(); }
    }
}

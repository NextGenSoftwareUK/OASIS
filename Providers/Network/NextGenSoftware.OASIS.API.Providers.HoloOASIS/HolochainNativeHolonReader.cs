#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using NextGenSoftware.Holochain.HoloNET.Client;
using NextGenSoftware.Holochain.HoloNET.Client.Data.Admin.Requests.Objects;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.HoloOASIS;

/// <summary>Reads caller-selected public Holochain hApp records through an operator-configured app origin.</summary>
public sealed class HolochainNativeHolonReader : INativeDataQueryProvider
{
    private const string Source = "holochain-public-holons";
    public ProviderType NativeDataProviderType => ProviderType.HoloOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        using var settings = Capture(connection);
        return settings.Origin.AbsoluteUri;
    }
    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, reader, token) =>
        {
            await ReadRecordAsync(reader, settings.Keys[0], token);
            return [new NativeDataSource(Source, "public Holochain hApp holons")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, reader, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the public Holochain holon source and a page size from 1 to 1000.");
            var start = settings.Offset(continuationToken);
            var end = Math.Min(settings.Keys.Length, start + pageSize);
            var records = new List<NativeRecord>(end - start);
            foreach (var id in settings.Keys[start..end])
                records.Add(await ReadRecordAsync(reader, id, token));
            var next = end < settings.Keys.Length ? settings.Scope + ":" + Number(end) : null;
            return new NativeRecordPage(records, next);
        }, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) =>
        QueryNativeRecordsAsync(sourceName, [new KeyValuePair<string, object>(matchField, matchValue)], fields, limit,
            connection, cancellationToken);

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
        IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        try
        {
            return QueryNativePredicateRecordsAsync(sourceName, NativeRecordFilter.CaptureEqualities(matches),
                fields, limit, connection, cancellationToken);
        }
        catch (ArgumentException)
        {
            return Task.FromResult(Error<IReadOnlyList<NativeRecord>>("NATIVE_QUERY_INVALID", "Select one to eight typed source predicates."));
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        NativeScanQuery.RunAsync(this, sourceName, filters, fields, limit, connection, cancellationToken);

    private static async Task<OASISResult<T>> RunAsync<T>(NativeConnection? connection,
        Func<Settings, HoloOASIS, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            using var settings = Capture(connection);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            var token = deadline.Token;
            settings.DecodeCredentials();
            var dna = new HoloNETDNA
            {
                HolochainConductorAppAgentURI = settings.Origin.AbsoluteUri,
                InstalledAppId = settings.AppId,
                AppAuthenticationToken = settings.AppToken,
                AutoStartHolochainConductor = false,
                AutoShutdownHolochainConductor = false
            };
            var client = new HoloNETClientAppAgent(settings.AppId, null, dna);
            client.ZomeCallSigner = new HoloOasisReadSigner(settings.DnaHash, settings.AgentKey, "oasis",
                new SigningCredentials
                {
                    CapSecret = settings.CapabilitySecret,
                    SigningKey = settings.SigningKey,
                    KeyPair = new KeyPair { PrivateKey = settings.SigningPrivateKey }
                });

            try
            {
                var connected = await client.ConnectAsync(settings.AppId, settings.Origin,
                    retrieveAgentPubKeyAndDnaHashFromSandbox: false,
                    automaticallyAttemptToRetrieveFromSandBoxIfConductorFails: false).WaitAsync(token);
                if (connected == null || connected.IsError || !connected.IsConnected)
                    throw new IOException("The configured Holochain app endpoint could not be connected.");
                var reader = new HoloOASIS(null, client, useHoloNetwork: false);
                var activation = await reader.ActivateProviderAsync().WaitAsync(token);
                if (activation.IsError || !activation.Result)
                    throw new IOException("The authenticated Holochain app session could not be activated.");
                return new OASISResult<T>(await read(settings, reader, token)) { IsLoaded = true };
            }
            finally
            {
                // Cancel any pending app calls, including a handshake that outlived its request deadline.
                client.WebSocket?.UnityWebSocket?.ClientWebSocket?.Dispose();
            }
        }
        catch (NativeConnectionRefusedException error)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", error.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The signed Holochain record read timed out.");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or WebSocketException or CryptographicException or
            JsonException or InvalidDataException or IOException or FormatException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The requested public Holochain record could not be read.");
        }
    }

    private static async Task<NativeRecord> ReadRecordAsync(HoloOASIS reader, Guid id, CancellationToken token)
    {
        var result = await reader.LoadHolonAsync(id, loadChildren: false, recursive: false).WaitAsync(token);
        if (result.IsError || result.Result is not { IsPublic: true, IsDeleted: false } holon || holon.Id != id)
            throw new InvalidDataException("The exact public Holochain record was unavailable.");
        var key = id.ToString("D");
        return new NativeRecord(Source, key, new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["name"] = holon.Name ?? string.Empty,
            ["description"] = holon.Description ?? string.Empty,
            ["HolochainHolonId"] = key
        });
    }

    private static Settings Capture(NativeConnection? connection)
    {
        if (connection == null)
            throw new NativeConnectionRefusedException("Provide an approved Holochain app and a signed read capability.");
        connection.RequireOnly("appId", "keys", "dnaHash", "agentKey", "appToken",
            "capabilitySecret", "signingKey", "signingPrivateKey");
        var configured = Environment.GetEnvironmentVariable("OASIS_HOLOCHAIN_IMPORT_ORIGIN");
        if (!Uri.TryCreate(configured, UriKind.Absolute, out var origin) ||
            (origin.Scheme != "wss" && !(NativeConnectionGuard.AllowPrivate && origin.Scheme == "ws" && origin.IsLoopback)) ||
            origin.AbsolutePath != "/" || origin.UserInfo.Length != 0 || origin.Query.Length != 0 || origin.Fragment.Length != 0)
            throw new NativeConnectionRefusedException("The host needs a trusted Holochain app origin.");
        var appId = connection.Require("appId");
        if (appId.Length > 100 || appId.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.')))
            throw new NativeConnectionRefusedException("Supply the exact installed Holochain app ID.");
        var keys = CaptureKeys(connection.Require("keys"));
        var cellDna = Decode(connection, "dnaHash", 39, 39);
        var agent = Decode(connection, "agentKey", 39, 39);
        var scope = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new { Origin = origin.AbsoluteUri, AppId = appId, Dna = cellDna, Agent = agent, Keys = keys })));
        return new Settings(origin, appId, keys, cellDna, agent, scope, connection);
    }

    private static Guid[] CaptureKeys(string raw)
    {
        if (raw.Length > 320)
            throw new NativeConnectionRefusedException("Supply up to eight exact public holon IDs.");
        var entries = raw.Split(',', StringSplitOptions.TrimEntries);
        if (entries.Length is < 1 or > 8)
            throw new NativeConnectionRefusedException("Supply one to eight exact public holon IDs.");
        var keys = new Guid[entries.Length];
        for (var i = 0; i < entries.Length; i++)
            if (!Guid.TryParseExact(entries[i], "D", out keys[i]) || keys[i] == Guid.Empty)
                throw new NativeConnectionRefusedException("Use the canonical UUID form for public holon IDs.");
        if (keys.Distinct().Count() != keys.Length)
            throw new NativeConnectionRefusedException("Choose distinct public holon IDs.");
        Array.Sort(keys);
        return keys;
    }

    private static byte[] Decode(NativeConnection connection, string setting, int minimum, int maximum)
    {
        var text = connection.Require(setting);
        Span<byte> buffer = stackalloc byte[maximum];
        try
        {
            if (text.Length > 4 * ((maximum + 2) / 3) || !Convert.TryFromBase64String(text, buffer, out var count) ||
                count < minimum || count > maximum)
                throw new NativeConnectionRefusedException($"Provide a valid Base64 {setting} for the authorized Holochain app.");
            return buffer[..count].ToArray();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
        }
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Origin, string AppId, Guid[] Keys, byte[] DnaHash, byte[] AgentKey,
        string Scope, NativeConnection Credentials) : IDisposable
    {
        internal byte[] AppToken { get; private set; } = [];
        internal byte[] CapabilitySecret { get; private set; } = [];
        internal byte[] SigningKey { get; private set; } = [];
        internal byte[] SigningPrivateKey { get; private set; } = [];

        internal void DecodeCredentials()
        {
            AppToken = Decode(Credentials, "appToken", 1, 256);
            CapabilitySecret = Decode(Credentials, "capabilitySecret", 64, 64);
            SigningKey = Decode(Credentials, "signingKey", 39, 39);
            SigningPrivateKey = Decode(Credentials, "signingPrivateKey", 64, 64);
        }

        public void Dispose()
        {
            CryptographicOperations.ZeroMemory(AppToken);
            CryptographicOperations.ZeroMemory(CapabilitySecret);
            CryptographicOperations.ZeroMemory(SigningPrivateKey);
        }

        internal int Offset(string? cursor)
        {
            if (cursor == null)
                return 0;
            if (cursor.Length != 66 || !cursor.StartsWith(Scope + ":", StringComparison.Ordinal) ||
                !int.TryParse(cursor.AsSpan(65), NumberStyles.None, CultureInfo.InvariantCulture, out var offset) ||
                offset <= 0 || offset >= Keys.Length)
                throw new ArgumentException("The Holochain cursor does not belong to this source selection.");
            return offset;
        }
    }
}

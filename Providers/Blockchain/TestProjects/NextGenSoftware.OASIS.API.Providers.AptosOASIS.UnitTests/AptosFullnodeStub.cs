using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace NextGenSoftware.OASIS.API.Providers.AptosOASIS.UnitTests;

/// <summary>
/// A loopback Aptos fullnode for unit tests. It answers the ledger, account, gas, module ABI, view and transaction
/// routes the official SDK uses, and records every request made while <see cref="Recording"/> is on as
/// "METHOD /path". Nothing leaves the machine; keys used against it are throwaway.
/// </summary>
internal sealed class AptosFullnodeStub : IDisposable
{
    private const string LedgerInfo =
        "{\"chain_id\":4,\"epoch\":\"1\",\"ledger_version\":\"1\",\"oldest_ledger_version\":\"0\"," +
        "\"ledger_timestamp\":\"1\",\"node_role\":\"full_node\",\"oldest_block_height\":\"0\"," +
        "\"block_height\":\"1\",\"git_hash\":\"0\"}";

    private const string AptosAccountModule =
        "{\"bytecode\":\"0x\",\"abi\":{\"address\":\"0x1\",\"name\":\"aptos_account\",\"friends\":[]," +
        "\"exposed_functions\":[{\"name\":\"transfer\",\"visibility\":\"public\",\"is_entry\":true," +
        "\"is_view\":false,\"generic_type_params\":[],\"params\":[\"&signer\",\"address\",\"u64\"]," +
        "\"return\":[]}],\"structs\":[]}}";

    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _stop = new();
    private int _submitted;

    public ConcurrentQueue<string> Requests { get; } = new();
    public string Url { get; }
    public volatile bool Recording;

    /// <summary>When false, only the ledger and the aptos_account ABI are served; every other route answers 500.</summary>
    public bool ServeTransactions { get; init; }

    /// <summary>The OASIS Move record payload (canonical JSON) returned by get_record, or null for "no record".</summary>
    public string? Record { get; set; }

    public int Submissions => Requests.Count(request => request == "POST /v1/transactions");

    /// <summary>The signed BCS body of the last transaction submitted to the node.</summary>
    public byte[]? LastSubmission { get; private set; }

    public AptosFullnodeStub(bool serveTransactions = false)
    {
        ServeTransactions = serveTransactions;
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        Url = $"http://127.0.0.1:{port}/v1";
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        _listener.Start();
        _ = Task.Run(ServeAsync);
    }

    private static string OasisModule(string address) =>
        "{\"bytecode\":\"0x\",\"abi\":{\"address\":\"" + address + "\",\"name\":\"oasis\",\"friends\":[],\"exposed_functions\":[" +
        Function("upsert_record", true, false, "\"&signer\",\"vector<u8>\",\"vector<u8>\",\"vector<u8>\"", "") + "," +
        Function("delete_record", true, false, "\"&signer\",\"vector<u8>\",\"vector<u8>\"", "") + "," +
        Function("has_record", false, true, "\"address\",\"vector<u8>\",\"vector<u8>\"", "\"bool\"") + "," +
        Function("get_record", false, true, "\"address\",\"vector<u8>\",\"vector<u8>\"", "\"vector<u8>\"") + "," +
        Function("get_record_keys", false, true, "\"address\"", "\"vector<vector<u8>>\"") +
        "],\"structs\":[]}}";

    private static string Function(string name, bool entry, bool view, string parameters, string returns) =>
        "{\"name\":\"" + name + "\",\"visibility\":\"public\",\"is_entry\":" + (entry ? "true" : "false") +
        ",\"is_view\":" + (view ? "true" : "false") + ",\"generic_type_params\":[],\"params\":[" + parameters +
        "],\"return\":[" + returns + "]}";

    private static string Account(string address) =>
        "{\"sequence_number\":\"0\",\"authentication_key\":\"0x" + new string('0', 64) + "\"}";

    private static string Transaction(string hash, bool committed) =>
        "{\"type\":\"" + (committed ? "user_transaction" : "pending_transaction") + "\",\"hash\":\"" + hash + "\"," +
        "\"sender\":\"0x" + new string('0', 63) + "1\",\"sequence_number\":\"0\",\"max_gas_amount\":\"100000\"," +
        "\"gas_unit_price\":\"100\",\"expiration_timestamp_secs\":\"9999999999\"," +
        "\"payload\":{\"type\":\"entry_function_payload\",\"function\":\"0x1::oasis::upsert_record\",\"type_arguments\":[],\"arguments\":[]}," +
        "\"signature\":{\"type\":\"ed25519_signature\",\"public_key\":\"0x" + new string('0', 64) + "\",\"signature\":\"0x" + new string('0', 128) + "\"}" +
        (committed
            ? ",\"version\":\"2\",\"state_change_hash\":\"0x" + new string('0', 64) + "\",\"event_root_hash\":\"0x" + new string('0', 64) +
              "\",\"state_checkpoint_hash\":null,\"gas_used\":\"1\",\"success\":true,\"vm_status\":\"Executed successfully\"," +
              "\"accumulator_root_hash\":\"0x" + new string('0', 64) + "\",\"changes\":[],\"events\":[],\"timestamp\":\"1\""
            : "") + "}";

    private (int Status, string Body) Answer(string method, string path, byte[] body)
    {
        var trimmed = path.TrimEnd('/');
        if (method == "GET" && trimmed == "/v1") return (200, LedgerInfo);
        if (method == "GET" && trimmed.EndsWith("/module/aptos_account", StringComparison.OrdinalIgnoreCase)) return (200, AptosAccountModule);
        if (!ServeTransactions) return (500, "{\"message\":\"stub\",\"error_code\":\"internal_error\",\"vm_error_code\":null}");

        if (method == "GET" && trimmed.EndsWith("/module/oasis", StringComparison.OrdinalIgnoreCase))
            return (200, OasisModule(trimmed.Split('/')[3]));
        if (method == "GET" && trimmed.StartsWith("/v1/accounts/", StringComparison.Ordinal) && trimmed.Count(c => c == '/') == 3)
            return (200, Account(trimmed.Split('/')[3]));
        if (method == "GET" && trimmed == "/v1/estimate_gas_price")
            return (200, "{\"gas_estimate\":100,\"deprioritized_gas_estimate\":100,\"prioritized_gas_estimate\":150}");
        if (method == "POST" && trimmed == "/v1/view")
        {
            var call = Encoding.ASCII.GetString(body);
            if (call.Contains("has_record", StringComparison.Ordinal)) return (200, Record == null ? "[false]" : "[true]");
            if (call.Contains("get_record_keys", StringComparison.Ordinal)) return (200, "[[]]");
            if (call.Contains("get_record", StringComparison.Ordinal))
                return Record == null
                    ? (400, "{\"message\":\"record not found\",\"error_code\":\"invalid_input\",\"vm_error_code\":null}")
                    : (200, "[\"0x" + Convert.ToHexString(Encoding.UTF8.GetBytes(Record)).ToLowerInvariant() + "\"]");
        }
        if (method == "POST" && trimmed == "/v1/transactions")
        {
            var hash = "0x" + Interlocked.Increment(ref _submitted).ToString("x64");
            return (202, Transaction(hash, committed: false));
        }
        if (method == "GET" && (trimmed.StartsWith("/v1/transactions/wait_by_hash/", StringComparison.Ordinal)
                                || trimmed.StartsWith("/v1/transactions/by_hash/", StringComparison.Ordinal)))
            return (200, Transaction(trimmed[(trimmed.LastIndexOf('/') + 1)..], committed: true));
        return (500, "{\"message\":\"stub\",\"error_code\":\"internal_error\",\"vm_error_code\":null}");
    }

    private async Task ServeAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync(); }
            catch { return; }
            var method = context.Request.HttpMethod;
            // The raw path, before any dot-segment normalisation, is what reached the node.
            var path = context.Request.RawUrl!.Split('?')[0];
            using var buffer = new MemoryStream();
            await context.Request.InputStream.CopyToAsync(buffer);
            var isLedger = method == "GET" && path.TrimEnd('/') == "/v1";
            if (method == "POST" && path.TrimEnd('/') == "/v1/transactions") LastSubmission = buffer.ToArray();
            if (Recording && !isLedger) Requests.Enqueue($"{method} {path.ToLowerInvariant()}");
            var (status, body) = Answer(method, context.Request.Url!.AbsolutePath, buffer.ToArray());
            var bytes = Encoding.UTF8.GetBytes(body);
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/json";
            await context.Response.OutputStream.WriteAsync(bytes);
            context.Response.Close();
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Close();
    }
}

#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;
using Google.Protobuf;
using Temporalio.Api.History.V1;
using Temporalio.Client;
using Temporalio.Exceptions;

namespace NextGenSoftware.OASIS.API.Providers.TemporalOASIS;

/// <summary>Reads the original event history of one caller-selected Temporal workflow execution.</summary>
public sealed class TemporalNativeDataReader : INativeDataQueryProvider
{
    private const string Source = "workflow-events";
    private const int MaxEvents = 1000;
    private const int MaxEventBytes = 256 * 1024;
    private const int MaxPageBytes = 4 * 1024 * 1024;
    private static readonly Regex NamespacePattern = new(@"\A[A-Za-z0-9._-]{1,255}\z", RegexOptions.CultureInvariant);

    public ProviderType NativeDataProviderType => ProviderType.TemporalOASIS;

    public string DescribeNativeConnection(NativeConnection? connection)
    {
        var settings = Settings.Capture(connection);
        return settings.Endpoint.Authority + "/" + settings.Namespace;
    }

    public string DescribeVirtualQueryConnection(NativeConnection? connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<NativeDataSource>>(connection, async (settings, handle, token) =>
        {
            await using var history = handle.FetchHistoryEventsAsync(FetchOptions(token)).GetAsyncEnumerator(token);
            if (!await history.MoveNextAsync())
                throw new InvalidDataException("The selected Temporal run has no event history.");
            return [new NativeDataSource(Source, "Temporal workflow execution history")];
        }, cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        RunAsync(connection, async (settings, handle, token) =>
        {
            if (sourceName != Source || pageSize is < 1 or > 1000)
                throw new ArgumentException("Select the workflow events source and a page size from 1 to 1000.");

            var after = 0L;
            if (continuationToken != null &&
                (!long.TryParse(continuationToken, NumberStyles.None, CultureInfo.InvariantCulture, out after) ||
                 after is < 1 or > MaxEvents))
                throw new ArgumentException("The Temporal event cursor is invalid.");

            var records = new List<NativeRecord>();
            var previousId = 0L;
            var bytes = 0L;
            await foreach (var item in handle.FetchHistoryEventsAsync(FetchOptions(token)).WithCancellation(token))
            {
                if (item.EventId <= previousId || item.EventId > MaxEvents)
                    throw new InvalidDataException("Select a Temporal run with up to 1,000 ordered events.");

                previousId = item.EventId;
                if (item.EventId <= after)
                    continue;

                var size = item.CalculateSize();
                if (size > MaxEventBytes)
                    throw new InvalidDataException("A Temporal event exceeded the native import size limit.");

                if (records.Count == pageSize || bytes + size > MaxPageBytes)
                {
                    var cursor = ((long)records[^1].Fields["eventId"]).ToString(CultureInfo.InvariantCulture);
                    return new NativeRecordPage(records, cursor);
                }

                records.Add(ToRecord(settings, item));
                bytes += size;
            }
            return new NativeRecordPage(records, null);
        }, cancellationToken);

    private static WorkflowHistoryEventFetchOptions FetchOptions(CancellationToken token) =>
        new() { Rpc = new RpcOptions { CancellationToken = token }, WaitNewEvent = false };

    private static NativeRecord ToRecord(Settings settings, HistoryEvent item)
    {
        var id = item.EventId.ToString(CultureInfo.InvariantCulture);
        using var payload = JsonDocument.Parse(JsonFormatter.Default.Format(item));
        var fields = new Dictionary<string, object>
        {
            ["eventId"] = item.EventId,
            ["eventType"] = item.EventType.ToString(),
            ["eventTime"] = item.EventTime.ToDateTime().ToString("O", CultureInfo.InvariantCulture),
            ["workflowId"] = settings.WorkflowId,
            ["runId"] = settings.RunId,
            ["event"] = payload.RootElement.Clone()
        };
        return new NativeRecord(Source, settings.RunId + ":" + id, fields);
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) =>
        QueryNativeRecordsAsync(sourceName, new[] { new KeyValuePair<string, object>(matchField, matchValue) },
            fields, limit, connection, cancellationToken);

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
        Func<Settings, WorkflowHandle, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        try
        {
            var settings = Settings.Capture(connection);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);

            // Connect to a checked address while preserving certificate validation for the configured host.
            var addresses = await NativeConnectionGuard.ResolvePublicAsync(settings.Endpoint.IdnHost, deadline.Token);
            var address = addresses.FirstOrDefault(ip => ip.AddressFamily == AddressFamily.InterNetwork) ?? addresses[0];
            var target = new IPEndPoint(address, settings.Endpoint.Port).ToString();
            var options = new TemporalClientConnectOptions(target)
            {
                Namespace = settings.Namespace,
                ApiKey = settings.Token,
                Tls = settings.Endpoint.Scheme == "https" ? new TlsOptions { Domain = settings.Endpoint.IdnHost } : null
            };
            var client = TemporalClient.CreateLazy(options);
            var handle = client.GetWorkflowHandle(settings.WorkflowId, settings.RunId);
            return new OASISResult<T>(await read(settings, handle, deadline.Token)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException cause)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Temporal history read timed out.");
        }
        catch (Exception cause) when (cause is ArgumentException or InvalidOperationException or TemporalException
            or JsonException or InvalidDataException or IOException or FormatException or SocketException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The selected Temporal history could not be read.");
        }
    }

    private static OASISResult<T> Error<T>(string code, string message) =>
        new() { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message };

    private sealed record Settings(Uri Endpoint, string Namespace, string WorkflowId, string RunId, string? Token)
    {
        public static Settings Capture(NativeConnection? connection)
        {
            ArgumentNullException.ThrowIfNull(connection);
            if (!Uri.TryCreate(connection.Require("endpoint"), UriKind.Absolute, out var endpoint) ||
                string.IsNullOrEmpty(endpoint.Host) || endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 ||
                endpoint.Query.Length != 0 || endpoint.AbsolutePath != "/" ||
                !(endpoint.Scheme == "https" || (endpoint.Scheme == "http" && endpoint.IsLoopback && NativeConnectionGuard.AllowPrivate)))
                throw new NativeConnectionRefusedException("Provide a TLS Temporal frontend origin.");

            var ns = connection.Require("namespace");
            var workflow = connection.Require("workflowId");
            if (!NamespacePattern.IsMatch(ns) || workflow.Length > 255 || workflow.Any(char.IsControl) ||
                !Guid.TryParseExact(connection.Require("runId"), "D", out var run) || run == Guid.Empty)
                throw new ArgumentException("Provide a namespace, workflow ID and exact non-empty Temporal run UUID.");

            var token = connection.Optional("apiKey");
            if (token != null && (endpoint.Scheme != "https" || token.Length > 8192 || token.Any(char.IsControl)))
                throw new NativeConnectionRefusedException("Temporal Cloud API keys require a TLS frontend.");
            return new Settings(endpoint, ns, workflow, run.ToString("D"), token);
        }
    }
}

#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.NansenOASIS;

public sealed class NansenNativeHistoricalBalanceReader : INativeDataQueryProvider
{
    private const string Source = "nansen-ethereum-historical-balances";
    private const int MaximumRecords = 200;
    private static readonly Uri Origin = new("https://api.nansen.ai/");

    public ProviderType NativeDataProviderType => ProviderType.NansenOASIS;

    public string DescribeNativeConnection(NativeConnection connection)
    {
        var selection = Selection.Parse(connection);
        return Origin.AbsoluteUri + "profiler/ethereum/" + selection.Address;
    }

    public string DescribeVirtualQueryConnection(NativeConnection connection) => DescribeNativeConnection(connection);

    public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        ReadAsync<IReadOnlyList<NativeDataSource>>(connection, (selection, records) =>
            [new NativeDataSource(Source, "Nansen Ethereum historical balances", records.Count)], cancellationToken);

    public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string? continuationToken,
        int pageSize, NativeConnection? connection = null, CancellationToken cancellationToken = default)
    {
        if (sourceName != Source || pageSize is < 1 or > 1000)
            return Task.FromResult(Error<NativeRecordPage>("NATIVE_IMPORT_CONNECTION_REFUSED",
                "Select Nansen Ethereum historical balances and a page size from one to 1000."));

        return ReadAsync(connection, (selection, records) =>
        {
            var keys = records.Select(row => row.NativeKey);
            var scope = NativeJsonFile.Scope(selection.CursorIdentity, JsonSerializer.SerializeToUtf8Bytes(keys));
            var offset = NativeJsonFile.Offset(continuationToken, scope);
            if (continuationToken != null && offset >= records.Count)
                throw new NativeConnectionRefusedException("The cursor is beyond the selected Nansen records.");
            var count = Math.Min(pageSize, records.Count - offset);
            var next = offset + count < records.Count ? FormattableString.Invariant($"{scope}:{offset + count}") : null;
            return new NativeRecordPage(records.GetRange(offset, count), next!);
        }, cancellationToken);
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
        object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
        CancellationToken cancellationToken = default) => QueryNativeRecordsAsync(
            sourceName, [new KeyValuePair<string, object>(matchField, matchValue)], fields, limit, connection, cancellationToken);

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
            return Task.FromResult(Error<IReadOnlyList<NativeRecord>>("NATIVE_QUERY_INVALID", "Use one to eight exact typed matches."));
        }
    }

    public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
        IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
        NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
        NativeScanQuery.RunAsync(this, sourceName, filters, fields, limit, connection, cancellationToken);

    private static async Task<OASISResult<T>> ReadAsync<T>(NativeConnection? connection,
        Func<Selection, List<NativeRecord>, T> read, CancellationToken token)
    {
        try
        {
            var selection = Selection.Parse(connection);
            using var client = new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler())
            {
                BaseAddress = Origin,
                MaxResponseContentBufferSize = 512 * 1024
            };
            client.DefaultRequestHeaders.Add("apiKey", selection.ApiKey);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(NativeImportOptions.ReadTimeout);
            using var response = await client.PostAsJsonAsync("api/v1/profiler/address/historical-balances", new
            {
                address = selection.Address,
                chain = "ethereum",
                date = new { from = selection.FromIso + "T00:00:00Z", to = selection.ToIso + "T23:59:59.9999999Z" },
                filters = new { token_address = selection.Tokens },
                pagination = new { page = 1, per_page = MaximumRecords }
            }, deadline.Token);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.PaymentRequired or HttpStatusCode.Forbidden)
                throw new NativeConnectionRefusedException("Nansen refused the historical-balance read entitlement.");
            response.EnsureSuccessStatusCode();
            using var content = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(deadline.Token));
            var root = content.RootElement;
            var paging = root.GetProperty("pagination");
            var data = root.GetProperty("data");
            if (paging.GetProperty("page").GetInt32() != 1 || !paging.GetProperty("is_last_page").GetBoolean() ||
                data.GetArrayLength() > MaximumRecords)
                throw new InvalidDataException("The historical query exceeded the bounded page. Narrow the date or token selection.");

            var records = data.EnumerateArray().Select(row => ReadBalance(selection, row)).ToList();
            if (records.Select(record => record.NativeKey).Distinct(StringComparer.Ordinal).Count() != records.Count)
                throw new InvalidDataException("Nansen returned duplicate historical balance identities.");
            records.Sort((left, right) => StringComparer.Ordinal.Compare(left.NativeKey, right.NativeKey));
            return new OASISResult<T>(read(selection, records)) { IsLoaded = true };
        }
        catch (NativeConnectionRefusedException cause)
        {
            return Error<T>("NATIVE_IMPORT_CONNECTION_REFUSED", cause.Message);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The Nansen historical read timed out.");
        }
        catch (Exception cause) when (cause is ArgumentException or FormatException or HttpRequestException or
            InvalidOperationException or InvalidDataException or JsonException or KeyNotFoundException)
        {
            return Error<T>("NATIVE_IMPORT_READ_FAILED", "The historical balance query returned an invalid or unavailable result.");
        }
    }

    private static NativeRecord ReadBalance(Selection selection, JsonElement row)
    {
        var address = row.GetProperty("token_address").GetString()?.ToLowerInvariant();
        var symbol = row.GetProperty("token_symbol").GetString();
        if (row.GetProperty("chain").GetString() != "ethereum" || address == null ||
            !selection.Tokens.Contains(address, StringComparer.Ordinal) || symbol is not { Length: > 0 and <= 100 } ||
            !DateTimeOffset.TryParse(row.GetProperty("block_timestamp").GetString(), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var time))
            throw new InvalidDataException("Nansen returned a balance outside the selected Ethereum scope.");
        var timestamp = time.UtcDateTime;
        var day = DateOnly.FromDateTime(timestamp);
        if (day < selection.From || day > selection.To)
            throw new InvalidDataException("Nansen returned a balance outside the selected date range.");

        var fields = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["name"] = symbol,
            ["NansenWalletAddress"] = selection.Address,
            ["NansenTokenAddress"] = address,
            ["NansenTokenSymbol"] = symbol,
            ["NansenBlockTimestampUtc"] = timestamp
        };
        AddNumber(row, fields, "token_amount", "NansenTokenAmount");
        AddNumber(row, fields, "value_usd", "NansenValueUsd");
        return new NativeRecord(Source, FormattableString.Invariant($"{selection.Address}:{address}:{timestamp:O}"), fields);
    }

    private static void AddNumber(JsonElement row, Dictionary<string, object> fields, string sourceName, string field)
    {
        if (!row.TryGetProperty(sourceName, out var value) || value.ValueKind == JsonValueKind.Null)
            return;
        if (value.ValueKind != JsonValueKind.Number)
            throw new InvalidDataException("Nansen returned an invalid balance number.");
        var raw = value.GetRawText();
        var digits = raw.AsSpan();
        var exponentIndex = digits.IndexOfAny('e', 'E');
        var exponent = 0;
        if (exponentIndex >= 0)
        {
            if (!int.TryParse(digits[(exponentIndex + 1)..], NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out exponent))
            {
                fields[field] = raw;
                return;
            }
            digits = digits[..exponentIndex];
        }

        digits = digits.TrimStart('-');
        var decimalPoint = digits.IndexOf('.');
        var digitCount = digits.Length - (decimalPoint < 0 ? 0 : 1);
        if (digits[0] == '0' && decimalPoint == 1)
            digitCount--;
        var fractionalDigits = decimalPoint < 0 ? 0 : digits.Length - decimalPoint - 1;
        // TryGetDecimal may round a valid JSON number. Preserve its exact text outside the safe decimal range.
        fields[field] = digitCount <= 28 && (long)fractionalDigits - exponent <= 28 && value.TryGetDecimal(out var exact)
            ? exact
            : raw;
    }

    private static OASISResult<T> Error<T>(string code, string message) => new()
    {
        IsError = true, ErrorCount = 1, ErrorCode = code, Message = message
    };

    private sealed record Selection(string ApiKey, string Address, string[] Tokens, DateOnly From, DateOnly To)
    {
        internal string FromIso => From.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        internal string ToIso => To.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        internal string CursorIdentity => $"{Source}/{Address}/{FromIso}/{ToIso}/{string.Join(',', Tokens)}";

        internal static Selection Parse(NativeConnection? connection)
        {
            if (connection == null)
                throw new NativeConnectionRefusedException("Provide the Nansen native historical-balance connection.");
            connection.RequireOnly("apiKey", "address", "tokenAddresses", "fromUtc", "toUtc");
            var apiKey = connection.Require("apiKey");
            var wallet = connection.Require("address").ToLowerInvariant();
            var list = connection.Require("tokenAddresses");
            if (apiKey.Length > 4096 || apiKey.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch is not ('-' or '_' or '.')))
                throw new NativeConnectionRefusedException("Provide a valid Nansen API key.");
            if (!IsAddress(wallet) || list.Length > 400)
                throw new NativeConnectionRefusedException("Use one wallet and up to eight Ethereum contract addresses.");
            var tokens = list.ToLowerInvariant().Split(',', StringSplitOptions.TrimEntries);
            if (tokens.Length is < 1 or > 8 || tokens.Any(token => !IsAddress(token)) ||
                tokens.Distinct(StringComparer.Ordinal).Count() != tokens.Length)
                throw new NativeConnectionRefusedException("Use one to eight distinct Ethereum token addresses.");
            if (!DateOnly.TryParseExact(connection.Require("fromUtc"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from) ||
                !DateOnly.TryParseExact(connection.Require("toUtc"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var to) ||
                to.DayNumber - from.DayNumber is < 0 or > 13)
                throw new NativeConnectionRefusedException("Use an ordered UTC date range of no more than 14 days.");

            Array.Sort(tokens, StringComparer.Ordinal);
            return new Selection(apiKey, wallet, tokens, from, to);
        }

        private static bool IsAddress(string address) => address.Length == 42 &&
            address.StartsWith("0x", StringComparison.Ordinal) && address.Skip(2).All(Uri.IsHexDigit);
    }
}

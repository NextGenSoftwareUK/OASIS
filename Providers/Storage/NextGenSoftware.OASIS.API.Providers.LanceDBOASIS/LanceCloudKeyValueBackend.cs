using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Apache.Arrow;
using Apache.Arrow.Ipc;
using Apache.Arrow.Types;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.LanceDBOASIS;

/// <summary>Cloud Arrow transport for the same key/value layout used by the embedded SDK.</summary>
internal sealed class LanceCloudKeyValueBackend : ILanceContentBackend, IDisposable
{
    private readonly HttpClient _http;
    private readonly string _url;
    private readonly string _apiKey;
    private readonly string _project;
    private readonly bool _ownsClient;
    private const int MaximumKeys = 100000;
    internal const int MaximumValueBytes = 1024 * 1024;

    public LanceCloudKeyValueBackend(HttpClient http, string baseUrl, string apiKey, string project, bool ownsClient)
    {
        _http = http ?? throw new ArgumentNullException(nameof(http));
        var endpoint = new Uri(baseUrl, UriKind.Absolute);
        if (endpoint.Scheme != Uri.UriSchemeHttps && endpoint.Scheme != Uri.UriSchemeHttp)
            throw new ArgumentException("An explicit HTTP(S) cloud endpoint is required.", nameof(baseUrl));
        _url = endpoint.AbsoluteUri.TrimEnd('/') + "/v1/table/" + LanceDBOASIS.RecordTable;
        _apiKey = apiKey ?? throw new ArgumentNullException(nameof(apiKey));
        _project = project ?? throw new ArgumentNullException(nameof(project));
        _ownsClient = ownsClient;
    }

    private HttpRequestMessage Request(string operation, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, _url + "/" + operation + "/");
        request.Headers.Add("x-api-key", _apiKey);
        request.Headers.Add("x-lancedb-database", _project);
        request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        return request;
    }

    private static string Literal(string value) => "'" + value.Replace("'", "''") + "'";

    public async Task VerifyAsync(CancellationToken cancellationToken = default)
    {
        using var request = Request("describe", new { version = (ulong?)null });
        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentType?.MediaType != "application/json")
            throw new HttpRequestException("LanceDB did not acknowledge the provisioned key/value table.");
        using var doc = JsonDocument.Parse(await BoundedBytes(response, 262144, cancellationToken).ConfigureAwait(false));
        var root = doc.RootElement;
        if (root.GetProperty("version").GetUInt64() == 0) throw new InvalidDataException("A positive native table version is required.");
        var fields = root.GetProperty("schema").GetProperty("fields");
        if (fields.ValueKind != JsonValueKind.Array || fields.GetArrayLength() != 2)
            throw new InvalidDataException("Provision oasis_records_v2 with exactly key/value UTF8 columns; legacy document tables are never migrated implicitly.");
        for (var i = 0; i < 2; i++)
        {
            var field = fields[i];
            if (field.GetProperty("name").GetString() != (i == 0 ? "key" : "value") ||
                field.GetProperty("nullable").GetBoolean() ||
                field.GetProperty("type").GetProperty("type").GetString() != "string" ||
                field.GetProperty("type").EnumerateObject().Count() != 1)
                throw new InvalidDataException("LanceDB key/value schema differs from the Arrow contract.");
        }
    }

    public async Task<string> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        var rows = await Query("key = " + Literal(key), new[] { "key", "value" }, 1, cancellationToken).ConfigureAwait(false);
        if (rows.Count == 0) return null;
        if (rows[0][0] != key) throw new InvalidDataException("LanceDB returned a foreign key.");
        if (Encoding.UTF8.GetByteCount(rows[0][1]) > MaximumValueBytes) throw new InvalidDataException("LanceDB value exceeds1MiB.");
        return rows[0][1];
    }

    public async Task<IReadOnlyDictionary<string, string>> ScanAsync(string filter, int maximumRows, CancellationToken cancellationToken)
    {
        var rows = await Query(filter, new[] { "key", "value" }, maximumRows, cancellationToken).ConfigureAwait(false);
        return rows.ToDictionary(row => row[0], row => row[1], StringComparer.Ordinal);
    }

    public async Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken cancellationToken = default)
    {
        var rows = await Query("starts_with(key, " + Literal(prefix) + ")", new[] { "key" }, MaximumKeys, cancellationToken).ConfigureAwait(false);
        var keys = rows.Select(r => r[0]).ToArray();
        if (keys.Any(k => !k.StartsWith(prefix, StringComparison.Ordinal)) || keys.Distinct(StringComparer.Ordinal).Count() != keys.Length)
            throw new InvalidDataException("LanceDB returned an invalid prefix projection.");
        return keys;
    }

    private async Task<List<string[]>> Query(string predicate, string[] columns, int maximumRows, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        using var request = Request("query", new { k = maximumRows + 1, offset = 0, columns, prefilter = true, filter = predicate });
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.apache.arrow.file"));
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentType?.MediaType != "application/vnd.apache.arrow.file")
            throw new HttpRequestException("LanceDB query did not return the negotiated Arrow file.");
        var bytes = await BoundedBytes(response, 8 * 1024 * 1024, deadline.Token).ConfigureAwait(false);
        if (bytes.Length < 10 || Encoding.ASCII.GetString(bytes, 0, 6) != "ARROW1" ||
            Encoding.ASCII.GetString(bytes, bytes.Length - 6, 6) != "ARROW1")
            throw new InvalidDataException("Incomplete LanceDB Arrow framing.");
        using var stream = new MemoryStream(bytes);
        using var reader = new ArrowFileReader(stream);
        var rows = new List<string[]>();
        void Schema(Apache.Arrow.Schema schema)
        {
            if (schema.FieldsList.Count != columns.Length ||
                schema.FieldsList.Where((f, i) => f.Name != columns[i] || f.DataType is not StringType).Any())
                throw new InvalidDataException("LanceDB changed the selected UTF8 projection.");
        }
        RecordBatch batch;
        while ((batch = await reader.ReadNextRecordBatchAsync(deadline.Token).ConfigureAwait(false)) != null)
        {
            using (batch)
            {
                Schema(batch.Schema);
                if (rows.Count + (long)batch.Length > maximumRows) throw new InvalidDataException("LanceDB complete result exceeds its row budget.");
                var data = Enumerable.Range(0, columns.Length).Select(i => batch.Column(i) as StringArray
                    ?? throw new InvalidDataException("Expected a UTF8 column.")).ToArray();
                if (data.Any(a => a.NullCount != 0 || a.Length != batch.Length)) throw new InvalidDataException("Invalid nullable Arrow projection.");
                for (var n = 0; n < batch.Length; n++) rows.Add(data.Select(a => a.GetString(n)).ToArray());
            }
        }
        Schema(reader.Schema);
        return rows;
    }

    public async Task PutAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        if (Encoding.UTF8.GetByteCount(value) > MaximumValueBytes) throw new InvalidDataException("LanceDB value exceeds1MiB.");
        var schema = new Schema.Builder().Field(new Field("key", StringType.Default, false))
            .Field(new Field("value", StringType.Default, false)).Build();
        // A holon record and its content row are one native commit.
        var keys = new StringArray.Builder().Append(key);
        var values = new StringArray.Builder().Append(value);
        var count = 1;
        if (LanceDbContent.IsHolonRecord(key))
        {
            keys.Append(LanceDbContent.Key(key));
            values.Append(LanceDbContent.Content(value));
            count = 2;
        }
        using var batch = new RecordBatch(schema, new IArrowArray[] { keys.Build(), values.Build() }, count);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        using var bytes = new MemoryStream();
        using (var writer = new ArrowStreamWriter(bytes, schema, leaveOpen: true))
        {
            await writer.WriteRecordBatchAsync(batch, deadline.Token).ConfigureAwait(false);
            await writer.WriteEndAsync(deadline.Token).ConfigureAwait(false);
        }
        using var request = Request("merge_insert", new { });
        request.RequestUri = new Uri(_url + "/merge_insert/?on=key&when_matched_update_all=true&when_not_matched_insert_all=true&when_not_matched_by_source_delete=false");
        request.Content.Dispose();
        request.Content = new ByteArrayContent(bytes.ToArray());
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.apache.arrow.stream");
        using var response = await _http.SendAsync(request, deadline.Token).ConfigureAwait(false);
        using var ack = await Acknowledgement(response, deadline.Token).ConfigureAwait(false);
        var root = ack.RootElement;
        var inserted = root.GetProperty("num_inserted_rows").GetUInt64();
        var updated = root.GetProperty("num_updated_rows").GetUInt64();
        if (inserted > (ulong)count || updated > (ulong)count || inserted + updated != (ulong)count ||
            root.GetProperty("num_deleted_rows").GetUInt64() != 0)
            throw new InvalidDataException("LanceDB did not acknowledge exactly the upserted rows.");
    }

    public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        var predicate = LanceDbContent.IsHolonRecord(key)
            ? "key IN (" + Literal(key) + ", " + Literal(LanceDbContent.Key(key)) + ")"
            : "key = " + Literal(key);
        using var request = Request("delete", new { predicate });
        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        using var ack = await Acknowledgement(response, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<JsonDocument> Acknowledgement(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentType?.MediaType != "application/json")
            throw new HttpRequestException("LanceDB mutation was not acknowledged as native JSON.");
        var doc = JsonDocument.Parse(await BoundedBytes(response, 65536, ct).ConfigureAwait(false));
        if (doc.RootElement.GetProperty("version").GetUInt64() == 0) { doc.Dispose(); throw new InvalidDataException("Missing native commit version."); }
        return doc;
    }

    private static async Task<byte[]> BoundedBytes(HttpResponseMessage response, int maximum, CancellationToken ct)
    {
        using var input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        while ((read = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) != 0)
        {
            if (output.Length + read > maximum) throw new InvalidDataException("LanceDB response exceeds its byte budget.");
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }

    public void Dispose() { if (_ownsClient) _http.Dispose(); }
}

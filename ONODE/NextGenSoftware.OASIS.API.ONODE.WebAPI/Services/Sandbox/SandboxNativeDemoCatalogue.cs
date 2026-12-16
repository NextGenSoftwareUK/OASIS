using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Sandbox;

internal sealed partial class SandboxNativeDemoCatalogue(HolonManager manager, Guid owner, ProviderType provider)
    : INativeDataProjectionQueryProvider
{
    private const string Payload = "sandboxDemoShopV1";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly Dictionary<ProviderType, string[]> Sources = new()
    {
        [ProviderType.MongoDBOASIS] = ["customers", "products", "orders"],
        [ProviderType.SQLLiteDBOASIS] = ["suppliers"],
        [ProviderType.Neo4jOASIS] = ["loyalty"]
    };

    public ProviderType NativeDataProviderType => provider;
    internal static bool Supports(ProviderType type) => Sources.ContainsKey(type);
    private static string LoyaltyLabel => SandboxOptions.Current.DemoNeo4jLabel;
    private Guid RecordId => Identity("shop");
    private Guid Identity(string purpose) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"{Payload}:{owner:D}:{purpose}")).AsSpan(0, 16));

    internal async Task<OASISResult<Dictionary<string, long>>> SeedAsync(CancellationToken token)
    {
        if (owner == Guid.Empty) return Failure<Dictionary<string, long>>("A sandbox avatar is required.");
        var existing = await LoadAsync(token);
        if (existing.IsError) return Failure<Dictionary<string, long>>(existing.Message);
        if (existing.Result != null) return Counts(existing.Result);

        var rows = BuildRows();
        var holon = new Holon
        {
            Id = RecordId,
            Name = "Sandbox demo shop source",
            CreatedByAvatarId = owner,
            IsPublic = false,
            MetaData = new Dictionary<string, object> { [Payload] = JsonSerializer.Serialize(rows, Json) }
        };
        token.ThrowIfCancellationRequested();
        var write = await manager.SaveOwnedHolonsAsync([holon], owner,
            new CosmicWriteOptions(Identity("initialize"), new Dictionary<Guid, Guid?> { [RecordId] = null }),
            saveChildren: false, recursive: false, providerType: ProviderType.MongoDBOASIS, maximumHolons: 1);
        // A concurrent retry may have won the create. Acknowledge only an actual owner-private source.
        var saved = await LoadAsync(token);
        if (saved.IsError) return Failure<Dictionary<string, long>>(saved.Message);
        return saved.Result == null
            ? Failure<Dictionary<string, long>>(write.IsError ? write.Message : "The demo source was not stored.")
            : Counts(saved.Result);
    }

    public async Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(
        NativeConnection connection = null, CancellationToken cancellationToken = default)
    {
        if (connection != null || !Supports(provider))
            return Failure<IReadOnlyList<NativeDataSource>>("Choose a supported demo-shop provider.");
        var loaded = await LoadAsync(cancellationToken);
        if (loaded.IsError) return Failure<IReadOnlyList<NativeDataSource>>(loaded.Message);
        if (loaded.Result == null) return new OASISResult<IReadOnlyList<NativeDataSource>>([]);
        return new OASISResult<IReadOnlyList<NativeDataSource>>(Sources[provider].Select(source =>
            new NativeDataSource(provider == ProviderType.Neo4jOASIS ? LoyaltyLabel : source,
                "demo shop", loaded.Result[source].Length)).ToArray());
    }

    public async Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken,
        int pageSize, NativeConnection connection = null, CancellationToken cancellationToken = default)
    {
        var sourceKey = provider == ProviderType.Neo4jOASIS && sourceName == LoyaltyLabel ? "loyalty" : sourceName;
        if (connection != null || !Supports(provider) ||
            !Sources[provider].Contains(sourceKey, StringComparer.Ordinal) || pageSize <= 0)
            return Failure<NativeRecordPage>("Choose a supported demo-shop source.");
        int offset = 0;
        if (continuationToken != null &&
            (!int.TryParse(continuationToken, NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset < 0))
            return Failure<NativeRecordPage>("The demo-shop page token is invalid.");
        var loaded = await LoadAsync(cancellationToken);
        if (loaded.IsError || loaded.Result == null)
            return Failure<NativeRecordPage>(loaded.Message ?? "Create your demo shop first.");
        var rows = loaded.Result[sourceKey];
        var records = rows.Skip(offset).Take(pageSize).Select(row =>
            new NativeRecord(sourceName, row.NativeKey, row.Fields.ToDictionary(
                pair => pair.Key, pair => Scalar(pair.Value), StringComparer.Ordinal))).ToArray();
        var next = offset + records.Length;
        return new OASISResult<NativeRecordPage>(new NativeRecordPage(records,
            next < rows.Length ? next.ToString(CultureInfo.InvariantCulture) : null));
    }

    public string DescribeNativeConnection(NativeConnection connection) => null;

    private async Task<OASISResult<Dictionary<string, StoredRow[]>>> LoadAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var result = await manager.LoadHolonForWriteAsync(RecordId, owner, ProviderType.MongoDBOASIS);
        if (result?.ErrorCode == OASISResultErrorCodes.RecordNotFound && result.Exception == null)
            return new OASISResult<Dictionary<string, StoredRow[]>>();
        if (result == null || result.IsError || result.IsWarning || result.Result?.Record is not { } holon)
            return Failure<Dictionary<string, StoredRow[]>>(result?.Message ?? "The owned demo shop could not be read.");
        if (holon.Id != RecordId || holon.CreatedByAvatarId != owner || holon.IsPublic ||
            holon.MetaData == null || !holon.MetaData.TryGetValue(Payload, out var value) || value is not string payload)
            return Failure<Dictionary<string, StoredRow[]>>("The stored demo shop does not match this sandbox avatar.");

        // Keep the teaching data bounded and reject alterations before exposing it as a source.
        var canonical = BuildRows();
        if (!string.Equals(payload, JsonSerializer.Serialize(canonical, Json), StringComparison.Ordinal))
            return Failure<Dictionary<string, StoredRow[]>>("The stored demo shop does not match the reviewed teaching records.");
        return new OASISResult<Dictionary<string, StoredRow[]>>(canonical);
    }

    private static OASISResult<Dictionary<string, long>> Counts(Dictionary<string, StoredRow[]> rows) =>
        new(new Dictionary<string, long>
        {
            ["customers"] = rows["customers"].Length,
            ["products"] = rows["products"].Length,
            ["orders"] = rows["orders"].Length,
            ["sqlite:suppliers"] = rows["suppliers"].Length,
            ["neo4j:" + LoyaltyLabel] = rows["loyalty"].Length
        }) { Message = "Demo shop data is ready." };

    private static OASISResult<T> Failure<T>(string message) => new() { IsError = true, Message = message };

    private sealed record StoredRow(string NativeKey, Dictionary<string, JsonElement> Fields);

    private static object Scalar(JsonElement field) => field.ValueKind switch
    {
        JsonValueKind.String => field.GetString(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Null => null,
        JsonValueKind.Number when field.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number when field.TryGetDecimal(out var number) => number,
        _ => field.GetRawText()
    };

    private static object Normalize(BsonValue value) => value.BsonType switch
    {
        BsonType.ObjectId => value.AsObjectId.ToString(),
        BsonType.DateTime => value.AsBsonDateTime.ToUniversalTime(),
        BsonType.Int32 => value.AsInt32,
        BsonType.Int64 => value.AsInt64,
        BsonType.Double => value.AsDouble,
        BsonType.Decimal128 => Decimal128.ToDecimal(value.AsDecimal128),
        BsonType.Boolean => value.AsBoolean,
        BsonType.String => value.AsString,
        BsonType.Null => null,
        _ => value.ToJson()
    };

    private static StoredRow[] Encode(IEnumerable<BsonDocument> records) => records.Select(row =>
        new StoredRow(Convert.ToString(Normalize(row["_id"]), CultureInfo.InvariantCulture),
            row.Elements.ToDictionary(field => field.Name,
                field => JsonSerializer.SerializeToElement(Normalize(field.Value), Json), StringComparer.Ordinal))).ToArray();

    private static Dictionary<string, StoredRow[]> BuildRows() => new(StringComparer.Ordinal)
    {
        ["customers"] = Encode(NativeDemoCustomers()),
        ["products"] = Encode(NativeDemoProducts()),
        ["orders"] = Encode(NativeDemoOrders()),
        ["suppliers"] = Encode(new[]
        {
            (1, "Babbage & Sons", "United Kingdom", 4.8, "Brass gears and difference engines"),
            (2, "Bletchley Rotors", "United Kingdom", 4.5, "Precision rotor drums"),
            (3, "Flow-Matic Press", "United States", 4.2, "Technical manuals"),
            (4, "CERN Software Co-op", "Switzerland", 5.0, "Open web software")
        }.Select(row => new BsonDocument
        {
            ["_id"] = row.Item1, ["name"] = row.Item2, ["country"] = row.Item3,
            ["rating"] = row.Item4, ["description"] = row.Item5
        })),
        ["loyalty"] = Encode(new[]
        {
            ("ada", "Ada Lovelace", "gold", 1840),
            ("grace", "Grace Hopper", "gold", 1210),
            ("alan", "Alan Turing", "silver", 760)
        }.Select(row => new BsonDocument
        {
            ["_id"] = row.Item1, ["handle"] = row.Item1, ["name"] = row.Item2,
            ["tier"] = row.Item3, ["points"] = row.Item4
        }))
    };

    private static IEnumerable<BsonDocument> NativeDemoCustomers() => new[]
    {
        ("665f1c2a9b1e8a0001a1c001", "Ada Lovelace", "London", "gold", 1842),
        ("665f1c2a9b1e8a0001a1c002", "Alan Turing", "Manchester", "silver", 1936),
        ("665f1c2a9b1e8a0001a1c003", "Grace Hopper", "New York", "gold", 1952),
        ("665f1c2a9b1e8a0001a1c004", "Katherine Johnson", "Hampton", "bronze", 1961),
        ("665f1c2a9b1e8a0001a1c005", "Tim Berners-Lee", "Geneva", "silver", 1989)
    }.Select(c => new BsonDocument
    {
        { "_id", ObjectId.Parse(c.Item1) }, { "name", c.Item2 }, { "city", c.Item3 }, { "tier", c.Item4 },
        { "customerSince", new DateTime(c.Item5, 1, 1, 0, 0, 0, DateTimeKind.Utc) }, { "marketingOptIn", c.Item5 % 2 == 0 }
    });

    private static IEnumerable<BsonDocument> NativeDemoProducts() => new[]
    {
        ("SKU-ENGINE", "Analytical Engine kit", "Brass gears, punch cards included.", 249.00m, new[] { "hardware", "classic" }),
        ("SKU-BOMBE", "Bombe replica", "Rotor drums for the patient codebreaker.", 499.50m, new[] { "hardware", "crypto" }),
        ("SKU-COBOL", "COBOL field guide", "Readable by managers, they said.", 19.99m, new[] { "book" }),
        ("SKU-WWW", "World Wide Web starter", "One server, one browser, endless links.", 0m, new[] { "software", "open" })
    }.Select(p => new BsonDocument
    {
        { "_id", p.Item1 }, { "title", p.Item2 }, { "summary", p.Item3 }, { "price", new BsonDecimal128(p.Item4) },
        { "tags", new BsonArray(p.Item5) }, { "inStock", p.Item4 > 0 }
    });

    private static IEnumerable<BsonDocument> NativeDemoOrders() => new[]
    {
        (1001, "665f1c2a9b1e8a0001a1c001", "SKU-ENGINE", 1, 249.00m, 3),
        (1002, "665f1c2a9b1e8a0001a1c003", "SKU-COBOL", 3, 59.97m, 5),
        (1003, "665f1c2a9b1e8a0001a1c002", "SKU-BOMBE", 1, 499.50m, 9),
        (1004, "665f1c2a9b1e8a0001a1c005", "SKU-WWW", 2, 0m, 12),
        (1005, "665f1c2a9b1e8a0001a1c001", "SKU-COBOL", 1, 19.99m, 20)
    }.Select(o => new BsonDocument
    {
        { "_id", o.Item1 }, { "customerId", ObjectId.Parse(o.Item2) }, { "status", o.Item6 > 10 ? "delivered" : "shipped" },
        { "total", new BsonDecimal128(o.Item5) }, { "placedAt", new DateTime(2026, 10, o.Item6, 9, 30, 0, DateTimeKind.Utc) },
        { "items", new BsonArray { new BsonDocument { { "sku", o.Item3 }, { "quantity", o.Item4 } } } }
    });
}

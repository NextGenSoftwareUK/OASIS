using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

/// <summary>
/// A schemaless ledger record (replaces the free-form <c>BsonDocument</c> rows such as billing-audit entries and notification
/// settings). Fields keep their JSON type: decimals stay exact, times are ISO-8601 UTC, lists are JSON arrays. Build with
/// <see cref="Create"/> / <see cref="Set"/>, read with the typed getters, and persist through a <c>LedgerKind&lt;LedgerDocument&gt;</c>.
/// </summary>
public sealed class LedgerDocument
{
    public string Id { get; set; }
    public string Kind { get; set; }
    public Dictionary<string, JsonElement> Fields { get; set; } = new();

    public static LedgerDocument Create(string id, string kind, params (string Name, object Value)[] fields)
    {
        var document = new LedgerDocument { Id = id, Kind = kind };
        foreach (var (name, value) in fields) document.Set(name, value);
        return document;
    }

    /// <summary>Sets a field (null stores JSON null). Returns this for chaining.</summary>
    public LedgerDocument Set(string name, object value)
    {
        Fields[name] = JsonSerializer.SerializeToElement(value, LedgerKind<LedgerDocument>.Json);
        return this;
    }

    public bool Has(string name) => Fields.TryGetValue(name, out var value) && value.ValueKind != JsonValueKind.Null;

    public string Text(string name) => Has(name) ? (Fields[name].ValueKind == JsonValueKind.String ? Fields[name].GetString() : Fields[name].GetRawText()) : null;
    public long Long(string name, long fallback = 0) => Has(name) ? Fields[name].GetInt64() : fallback;
    public int Int(string name, int fallback = 0) => Has(name) ? Fields[name].GetInt32() : fallback;
    public bool Bool(string name, bool fallback = false) => Has(name) ? Fields[name].GetBoolean() : fallback;
    public decimal Money(string name, decimal fallback = 0) => Has(name) ? Fields[name].GetDecimal() : fallback;
    public DateTime? Time(string name) => Has(name)
        ? DateTime.Parse(Fields[name].GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal)
        : null;
    public T Get<T>(string name) => Has(name) ? Fields[name].Deserialize<T>(LedgerKind<LedgerDocument>.Json) : default;
}

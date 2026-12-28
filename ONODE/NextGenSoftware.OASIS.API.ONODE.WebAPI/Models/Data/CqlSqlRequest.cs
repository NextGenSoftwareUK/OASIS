using System.Text.Json;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Data;

/// <summary>A SQL-like CQL statement and the values of its @named parameters.</summary>
public sealed class CqlSqlRequest
{
    public string Query { get; set; }
    public JsonElement? Parameters { get; set; }
    /// <summary>False only compiles: the result is { sql, path, body, scalarAlias }.</summary>
    public bool Execute { get; set; } = true;
    /// <summary>Adds each row's OCHAIN status and proof. Only for statements that return whole holons (SELECT *).</summary>
    public bool IncludeProofs { get; set; }
}

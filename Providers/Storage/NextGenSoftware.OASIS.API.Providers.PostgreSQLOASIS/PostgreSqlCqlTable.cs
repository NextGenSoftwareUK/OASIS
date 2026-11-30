namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;

/// <summary>The physical shape of an <c>oasis_holons</c> table holding canonical stored-record JSON.
/// Every member is a fixed SQL expression chosen by the provider, never user input.</summary>
/// <param name="Document">The record as <c>jsonb</c>.</param>
/// <param name="Payload">The record as text, read back for canonical materialization.</param>
/// <param name="Deleted">A non-null boolean that is true for soft-deleted rows.</param>
public sealed record PostgreSqlCqlTable(string Document, string Payload, string Deleted)
{
    /// <summary>The PostgreSQL provider family: <c>data_json TEXT</c> plus an <c>is_deleted</c> column.</summary>
    public static PostgreSqlCqlTable Standard { get; } = new("data_json::jsonb", "data_json", "is_deleted");

    /// <summary>pgvector: <c>doc JSONB</c>; deletion is the record's own IsDeleted flag.</summary>
    public static PostgreSqlCqlTable PgVector { get; } = new("doc", "doc::text", "(COALESCE(doc->'IsDeleted' = 'true'::jsonb, FALSE))");
}

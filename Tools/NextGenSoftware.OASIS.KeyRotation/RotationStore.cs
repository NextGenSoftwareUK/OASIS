namespace NextGenSoftware.OASIS.KeyRotation;

/// <summary>
/// Where an encrypted value lives inside one stored record: the record itself (<see cref="ArchiveIndex"/> null) or
/// a revision of it kept in the record's revision archive. <see cref="Path"/> is the store's own address for it.
/// </summary>
internal sealed record FieldLocation(FieldKind Kind, string Path, int? ArchiveIndex)
{
    public bool InArchive => ArchiveIndex.HasValue;
}

internal sealed record StoredValue(FieldLocation Location, string? Value);

/// <summary>One record as read from the store: its encrypted values and anything the store could not interpret.</summary>
internal sealed class RotationRecord
{
    public RotationRecord(string id, IReadOnlyList<StoredValue> values, int shapeProblems, object storeState, int unhandledSecretValues = 0)
    {
        Id = id;
        Values = values;
        ShapeProblems = shapeProblems;
        StoreState = storeState;
        UnhandledSecretValues = unhandledSecretValues;
    }

    /// <summary>The store's id for the record (written to the backup, never to the report).</summary>
    public string Id { get; }

    public IReadOnlyList<StoredValue> Values { get; }

    /// <summary>
    /// Parts of the record the store could not interpret: an unrecognised wallet layout, a non-string secret, or a
    /// revision archive entry whose checksum does not verify. A record with problems is counted but never written.
    /// </summary>
    public int ShapeProblems { get; }

    /// <summary>
    /// Non-empty strings under a secret-looking field name that are not among <see cref="Values"/>: copies of secrets
    /// the tool does not know how to rotate. Reported; they do not stop the known values from being rotated.
    /// </summary>
    public int UnhandledSecretValues { get; }

    /// <summary>The store's own copy of the record, used to plan a guarded write.</summary>
    internal object StoreState { get; }

    public string? ValueAt(FieldLocation location) => Values.FirstOrDefault(value => value.Location == location)?.Value;
}

/// <summary>Replace <see cref="Expected"/> with <see cref="Replacement"/> at one location.</summary>
internal sealed record FieldChange(FieldLocation Location, string Expected, string Replacement);

/// <summary>A revision archive entry's integrity checksum, recomputed for the changed revision.</summary>
internal sealed record ChecksumChange(int ArchiveIndex, string Expected, string Replacement);

/// <summary>
/// One guarded write: every <see cref="FieldChange.Expected"/> value and every expected checksum must still be
/// stored when it is applied, or nothing is written.
/// </summary>
internal sealed record StoreWrite(string RecordId, IReadOnlyList<FieldChange> Changes, IReadOnlyList<ChecksumChange> Checksums);

internal enum ApplyOutcome
{
    Applied,

    /// <summary>The record changed since it was read (or is gone); nothing was written.</summary>
    Conflict
}

/// <summary>A store holding records with encrypted fields.</summary>
internal interface IRotationStore : IAsyncDisposable
{
    /// <summary>Name of the store kind, for the report ("MongoDB").</summary>
    string Kind { get; }

    /// <summary>Identifies the database and collection, for the backup header (no credentials).</summary>
    string Target { get; }

    /// <summary>Every record, in a stable order, in batches of at most <paramref name="batchSize"/>.</summary>
    IAsyncEnumerable<IReadOnlyList<RotationRecord>> ReadBatchesAsync(int batchSize, CancellationToken cancellationToken);

    Task<RotationRecord?> ReadAsync(string id, CancellationToken cancellationToken);

    /// <summary>How many records the store holds now (the completeness check of a full run).</summary>
    Task<long> CountAsync(CancellationToken cancellationToken);

    /// <summary>The exact guarded write for <paramref name="changes"/>, including recomputed archive checksums. Writes nothing.</summary>
    StoreWrite Plan(RotationRecord record, IReadOnlyList<FieldChange> changes);

    /// <summary>Applies <paramref name="write"/> only if every expected value is still stored (compare-and-set).</summary>
    Task<ApplyOutcome> ApplyAsync(StoreWrite write, CancellationToken cancellationToken);
}

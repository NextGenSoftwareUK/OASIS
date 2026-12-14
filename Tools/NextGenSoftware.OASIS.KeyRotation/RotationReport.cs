using System.Text.Json;
using System.Text.Json.Serialization;

namespace NextGenSoftware.OASIS.KeyRotation;

/// <summary>Counts for one field kind in one place (current records or archived revisions).</summary>
internal sealed class FieldCounts
{
    [JsonPropertyName("values")] public int Values { get; set; }
    [JsonPropertyName("empty")] public int Empty { get; set; }
    [JsonPropertyName("noRijndaelLayer")] public int NoRijndaelLayer { get; set; }
    [JsonPropertyName("oldKey")] public int OldKey { get; set; }
    [JsonPropertyName("newKey")] public int NewKey { get; set; }
    [JsonPropertyName("unreadable")] public int Unreadable { get; set; }
    [JsonPropertyName("quantumLayerUnreadable")] public int QuantumLayerUnreadable { get; set; }
    [JsonPropertyName("ambiguous")] public int Ambiguous { get; set; }

    /// <summary>Values carrying the outer "qpq:" layer when read.</summary>
    [JsonPropertyName("quantumWrapped")] public int QuantumWrapped { get; set; }

    [JsonPropertyName("rotated")] public int Rotated { get; set; }
    [JsonPropertyName("restored")] public int Restored { get; set; }
    [JsonPropertyName("conflicts")] public int Conflicts { get; set; }
    [JsonPropertyName("verifyFailures")] public int VerifyFailures { get; set; }

    internal void Count(ValueState state)
    {
        Values++;
        switch (state)
        {
            case ValueState.Empty: Empty++; break;
            case ValueState.NoRijndaelLayer: NoRijndaelLayer++; break;
            case ValueState.OldKey: OldKey++; break;
            case ValueState.NewKey: NewKey++; break;
            case ValueState.Unreadable: Unreadable++; break;
            case ValueState.QuantumLayerUnreadable: QuantumLayerUnreadable++; break;
            case ValueState.Ambiguous: Ambiguous++; break;
            default: throw new ArgumentOutOfRangeException(nameof(state));
        }
    }

    internal int Problems => Unreadable + QuantumLayerUnreadable + Ambiguous + Conflicts + VerifyFailures;
}

internal sealed class FieldPlaceCounts
{
    [JsonPropertyName("current")] public FieldCounts Current { get; } = new();
    [JsonPropertyName("archive")] public FieldCounts Archive { get; } = new();

    internal FieldCounts For(FieldLocation location) => location.InArchive ? Archive : Current;
}

/// <summary>The only output of a run: counts. No ids, values, keys or connection details.</summary>
internal sealed class RotationReport
{
    public RotationReport(string mode, KeySet keySet, string store, IEnumerable<FieldKind> fields)
    {
        Mode = mode;
        KeySet = keySet;
        Store = store;
        foreach (FieldKind field in fields)
            Fields[field] = new FieldPlaceCounts();
    }

    [JsonPropertyName("tool")] public string Tool => "oasis-key-rotation";
    [JsonPropertyName("mode")] public string Mode { get; }
    [JsonPropertyName("keySet")] public KeySet KeySet { get; }
    [JsonPropertyName("store")] public string Store { get; }

    /// <summary>Whether the DNA's own key for this key set equals the old key, the new key, neither, or is empty.</summary>
    [JsonPropertyName("dnaKeyMatches")] public string DnaKeyMatches { get; set; } = "unknown";

    [JsonPropertyName("newKeySupplied")] public bool NewKeySupplied { get; set; }
    [JsonPropertyName("records")] public int Records { get; set; }
    [JsonPropertyName("batches")] public int Batches { get; set; }
    [JsonPropertyName("recordsWithShapeProblems")] public int RecordsWithShapeProblems { get; set; }
    [JsonPropertyName("shapeProblems")] public int ShapeProblems { get; set; }
    [JsonPropertyName("recordsWritten")] public int RecordsWritten { get; set; }
    [JsonPropertyName("backupEntries")] public int BackupEntries { get; set; }

    /// <summary>Rollback only: backup entries whose record no longer exists.</summary>
    [JsonPropertyName("recordsMissing")] public int RecordsMissing { get; set; }

    /// <summary>False when the run stopped at --max-batches, or at a verification failure, before reading every record.</summary>
    [JsonPropertyName("complete")] public bool Complete { get; set; } = true;

    /// <summary>True when the run stopped at a verification failure; nothing was written after it.</summary>
    [JsonPropertyName("stoppedOnVerifyFailure")] public bool StoppedOnVerifyFailure { get; set; }

    /// <summary>
    /// Rotation runs that read every record: how many records the store held at the end. It must equal
    /// <see cref="Records"/>; a difference means records were not reached (or the data changed during the run).
    /// </summary>
    [JsonPropertyName("recordsInStore")] public long? RecordsInStore { get; set; }

    /// <summary>
    /// Non-empty strings under a secret-looking field name (PrivateKey, SecretRecoveryPhrase, mnemonic, seed phrase)
    /// that are not at a location the tool rotates, for example a legacy field. They are not rotated; investigate.
    /// </summary>
    [JsonPropertyName("unhandledSecretValues")] public int UnhandledSecretValues { get; set; }

    [JsonPropertyName("fields")] public Dictionary<FieldKind, FieldPlaceCounts> Fields { get; } = new();

    /// <summary>clean, problems, or incomplete.</summary>
    [JsonPropertyName("result")] public string Result => HasProblems ? "problems" : Complete ? "clean" : "incomplete";

    [JsonIgnore]
    internal bool HasProblems => ShapeProblems > 0 || RecordsMissing > 0 || StoppedOnVerifyFailure || UnhandledSecretValues > 0
        || (RecordsInStore is long held && held != Records)
        || Fields.Values.Any(place => place.Current.Problems > 0 || place.Archive.Problems > 0);

    internal string ToJson() => JsonSerializer.Serialize(this, new JsonSerializerOptions
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    });
}

internal static class RotationModes
{
    internal const string DryRun = "dry-run";
    internal const string Execute = "execute";
    internal const string RollbackDryRun = "rollback-dry-run";
    internal const string RollbackExecute = "rollback-execute";
}

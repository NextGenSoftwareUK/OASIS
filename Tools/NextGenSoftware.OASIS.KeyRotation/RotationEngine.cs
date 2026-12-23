using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.KeyRotation;

/// <summary>
/// Re-encrypts every value stored under the old key with the new key, one guarded record write at a time.
/// <list type="bullet">
/// <item>Dry run (no backup writer): counts every value by state and writes nothing.</item>
/// <item>Execute: for each record, plans the write, appends it to the backup (flushed to disk), applies it only if
/// the record still holds the values that were read, then reads the record back and decrypts each new value.</item>
/// <item>Idempotent: a value that already decrypts with the new key is skipped, so a stopped run is resumed by
/// running it again.</item>
/// <item>Stops at the first verification failure: a replacement that would not read back as the new key's (the
/// record is then not written), or a written value that does not read back. Nothing further is written.</item>
/// <item>A complete run checks it reached every record the store holds.</item>
/// </list>
/// Plaintext exists only in memory, for one record at a time, and is never written or reported.
/// </summary>
internal sealed class RotationEngine
{
    private readonly KeySet _keySet;
    private readonly IFieldCipher _cipher;
    private readonly IReadOnlyList<FieldKind> _fields;
    private readonly EncryptionSettings _oldKey;
    private readonly EncryptionSettings? _newKey;

    public RotationEngine(KeySet keySet, EncryptionSettings oldKey, EncryptionSettings? newKey)
        : this(keySet, oldKey, newKey, KeySets.Cipher(keySet))
    {
    }

    /// <summary>With a given cipher: the tests use it to make an encryption fail its check.</summary>
    internal RotationEngine(KeySet keySet, EncryptionSettings oldKey, EncryptionSettings? newKey, IFieldCipher cipher)
    {
        _keySet = keySet;
        _cipher = cipher ?? throw new ArgumentNullException(nameof(cipher));
        _fields = KeySets.Fields(keySet);
        _oldKey = oldKey ?? throw new ArgumentNullException(nameof(oldKey));
        _newKey = newKey;
    }

    /// <summary>Scans (and with a backup writer, rotates) every record, stopping after <paramref name="maxBatches"/> batches when given.</summary>
    public async Task<RotationReport> RotateAsync(IRotationStore store, int batchSize, int? maxBatches, BackupWriter? backup, CancellationToken cancellationToken)
    {
        if (backup != null && _newKey == null)
            throw new InvalidOperationException("Rotation needs the new key.");

        var report = new RotationReport(backup == null ? RotationModes.DryRun : RotationModes.Execute, _keySet, store.Kind, _fields)
        {
            NewKeySupplied = _newKey != null
        };

        await foreach (IReadOnlyList<RotationRecord> batch in store.ReadBatchesAsync(batchSize, cancellationToken))
        {
            if (maxBatches is int limit && report.Batches >= limit)
            {
                report.Complete = false;
                break;
            }

            report.Batches++;

            foreach (RotationRecord record in batch)
            {
                // Stop only between records: a record's write, read-back and verification always complete together.
                cancellationToken.ThrowIfCancellationRequested();

                if (await RotateRecordAsync(store, record, report, backup, CancellationToken.None))
                {
                    report.StoppedOnVerifyFailure = true;
                    report.Complete = false;
                    break;
                }
            }

            if (report.StoppedOnVerifyFailure)
                break;
        }

        // Every record must have been reached: a paging gap would otherwise leave old-key values behind unseen.
        if (report.Complete)
            report.RecordsInStore = await store.CountAsync(cancellationToken);

        report.BackupEntries = backup?.Entries ?? 0;
        return report;
    }

    /// <summary>Counts, and with a backup writer rotates, one record. True when the run must stop (a verification failed).</summary>
    private async Task<bool> RotateRecordAsync(IRotationStore store, RotationRecord record, RotationReport report, BackupWriter? backup, CancellationToken cancellationToken)
    {
        report.Records++;
        report.UnhandledSecretValues += record.UnhandledSecretValues;

        if (record.ShapeProblems > 0)
        {
            report.RecordsWithShapeProblems++;
            report.ShapeProblems += record.ShapeProblems;
        }

        var plaintexts = new Dictionary<FieldLocation, string>();
        var changes = new List<FieldChange>();

        try
        {
            foreach (StoredValue value in record.Values.Where(value => _fields.Contains(value.Location.Kind)))
            {
                FieldCounts counts = report.Fields[value.Location.Kind].For(value.Location);
                ValueState state = ValueClassifier.Classify(_cipher, value.Value, _oldKey, _newKey, out string? plaintext);
                counts.Count(state);

                if (ValueClassifier.HasQuantumLayer(value.Value))
                    counts.QuantumWrapped++;

                if (backup == null || state != ValueState.OldKey || record.ShapeProblems > 0)
                    continue;

                string replacement = _cipher.Encrypt(plaintext!, _newKey!);

                // Store only a value that the next run will classify as the new key's, with the same plaintext.
                // Anything else means the encryption itself is wrong: write nothing for this record and stop.
                if (ValueClassifier.Classify(_cipher, replacement, _oldKey, _newKey, out string? check) != ValueState.NewKey || check != plaintext)
                {
                    counts.VerifyFailures++;
                    return true;
                }

                plaintexts[value.Location] = plaintext!;
                changes.Add(new FieldChange(value.Location, value.Value!, replacement));
            }

            if (changes.Count == 0)
                return false;

            StoreWrite write = store.Plan(record, changes);
            backup!.Append(write);

            if (await store.ApplyAsync(write, cancellationToken) == ApplyOutcome.Conflict)
            {
                foreach (FieldChange change in changes)
                    CountsFor(report, change.Location).Conflicts++;
                return false;
            }

            report.RecordsWritten++;
            return !VerifyWritten(await store.ReadAsync(record.Id, cancellationToken), changes, plaintexts, _newKey!, report, restored: false);
        }
        finally
        {
            plaintexts.Clear();
        }
    }

    /// <summary>
    /// Restores the backed-up old ciphertext wherever the record still holds the new ciphertext written by the run.
    /// A dry run counts what would be restored and proves each pair decrypts to the same secret under the two keys.
    /// </summary>
    public async Task<RotationReport> RollbackAsync(IRotationStore store, IReadOnlyList<BackupEntry> entries, bool execute, CancellationToken cancellationToken)
    {
        if (_newKey == null)
            throw new InvalidOperationException("Rollback needs the new key.");

        var report = new RotationReport(execute ? RotationModes.RollbackExecute : RotationModes.RollbackDryRun, _keySet, store.Kind, _fields)
        {
            NewKeySupplied = true,
            BackupEntries = entries.Count
        };

        foreach (BackupEntry entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await RollbackRecordAsync(store, entry, execute, report, CancellationToken.None))
            {
                report.StoppedOnVerifyFailure = true;
                report.Complete = false;
                break;
            }
        }

        return report;
    }

    /// <summary>Checks, and when executing restores, one backed-up record. True when the run must stop (a written value did not read back).</summary>
    private async Task<bool> RollbackRecordAsync(IRotationStore store, BackupEntry entry, bool execute, RotationReport report, CancellationToken cancellationToken)
    {
        report.Records++;
        RotationRecord? current = await store.ReadAsync(entry.Id, cancellationToken);

        if (current == null)
        {
            report.RecordsMissing++;
            return false;
        }

        if (current.ShapeProblems > 0)
        {
            report.RecordsWithShapeProblems++;
            report.ShapeProblems += current.ShapeProblems;
            return false;
        }

        StoreWrite backedUp = entry.ToWrite();
        var plaintexts = new Dictionary<FieldLocation, string>();
        var restore = new List<FieldChange>();

        try
        {
            foreach (FieldChange change in backedUp.Changes.Where(change => _fields.Contains(change.Location.Kind)))
            {
                FieldCounts counts = CountsFor(report, change.Location);
                counts.Values++;
                string? stored = current.ValueAt(change.Location);

                if (stored == change.Expected)
                {
                    // Still (or again) the old value: nothing to restore.
                    counts.OldKey++;
                    continue;
                }

                if (stored != change.Replacement)
                {
                    // Changed since the rotation wrote it; restoring would lose that change.
                    counts.Conflicts++;
                    continue;
                }

                counts.NewKey++;

                // Both backed-up values must decrypt to the same secret, each under its own key.
                if (ValueClassifier.Classify(_cipher, change.Replacement, _oldKey, _newKey, out string? underNew) != ValueState.NewKey
                    || ValueClassifier.Classify(_cipher, change.Expected, _oldKey, _newKey, out string? underOld) != ValueState.OldKey
                    || underNew != underOld)
                {
                    counts.VerifyFailures++;
                    continue;
                }

                plaintexts[change.Location] = underOld!;
                restore.Add(new FieldChange(change.Location, change.Replacement, change.Expected));
            }

            if (!execute || restore.Count == 0)
                return false;

            StoreWrite write = store.Plan(current, restore);

            // A restored revision must hash back to exactly the checksum it had before the rotation.
            foreach (ChecksumChange checksum in write.Checksums)
            {
                ChecksumChange? original = backedUp.Checksums.FirstOrDefault(candidate => candidate.ArchiveIndex == checksum.ArchiveIndex);

                if (original == null || original.Expected != checksum.Replacement || original.Replacement != checksum.Expected)
                {
                    foreach (FieldChange change in restore)
                        CountsFor(report, change.Location).VerifyFailures++;
                    return false;
                }
            }

            if (await store.ApplyAsync(write, cancellationToken) == ApplyOutcome.Conflict)
            {
                foreach (FieldChange change in restore)
                    CountsFor(report, change.Location).Conflicts++;
                return false;
            }

            report.RecordsWritten++;
            return !VerifyWritten(await store.ReadAsync(entry.Id, cancellationToken), restore, plaintexts, _oldKey, report, restored: true);
        }
        finally
        {
            plaintexts.Clear();
        }
    }

    /// <summary>
    /// Counts each written value as rotated (or restored) when the record read back holds exactly that value and it
    /// decrypts under <paramref name="key"/> to the same secret; otherwise as a verify failure. False on any failure.
    /// </summary>
    private bool VerifyWritten(RotationRecord? readBack, IReadOnlyList<FieldChange> written, Dictionary<FieldLocation, string> plaintexts,
        EncryptionSettings key, RotationReport report, bool restored)
    {
        bool allVerified = true;

        foreach (FieldChange change in written)
        {
            FieldCounts counts = CountsFor(report, change.Location);
            string? stored = readBack?.ValueAt(change.Location);
            bool verified = readBack != null && readBack.ShapeProblems == 0 && stored == change.Replacement
                && _cipher.TryDecrypt(stored, key) == plaintexts[change.Location];

            if (!verified)
            {
                counts.VerifyFailures++;
                allVerified = false;
            }
            else if (restored)
            {
                counts.Restored++;
            }
            else
            {
                counts.Rotated++;
            }
        }

        return allVerified;
    }

    private static FieldCounts CountsFor(RotationReport report, FieldLocation location) => report.Fields[location.Kind].For(location);
}

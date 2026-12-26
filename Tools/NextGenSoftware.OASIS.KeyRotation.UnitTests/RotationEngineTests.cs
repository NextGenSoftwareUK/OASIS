using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Helpers;

namespace NextGenSoftware.OASIS.KeyRotation.UnitTests;

[TestClass]
public class RotationEngineTests
{
    private static readonly string KeyA = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
    private static readonly string KeyB = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
    private const string Phrase = "synthetic test phrase one two three four five six seven eight nine";

    private static readonly FieldLocation PrivateKey0 = new(FieldKind.PrivateKey, "ProviderWallets.0.1.0.PrivateKey", null);
    private static readonly FieldLocation Phrase0 = new(FieldKind.SecretRecoveryPhrase, "ProviderWallets.0.1.0.SecretRecoveryPhrase", null);
    private static readonly FieldLocation PrivateKey1 = new(FieldKind.PrivateKey, "ProviderWallets.0.1.1.PrivateKey", null);
    private static readonly FieldLocation ArchivedKey0 = new(FieldKind.PrivateKey, "OasisHolonRevisionArchive.records.0.bson.ProviderWallets.0.1.0.PrivateKey", 0);
    private static readonly FieldLocation Password = new(FieldKind.Password, "Password", null);

    private string _directory = null!;

    [TestInitialize]
    public void CreateDirectory() => _directory = Directory.CreateTempSubdirectory("keyrot-unit-").FullName;

    [TestCleanup]
    public void DeleteDirectory() => Directory.Delete(_directory, recursive: true);

    private static RotationEngine Engine(bool quantum, bool withNewKey = true, KeySet keySet = KeySet.OASISProviderPrivateKeys)
        => new(keySet, Keys.OldSettings(quantum), withNewKey ? Keys.NewSettings(quantum) : null);

    /// <summary>Three avatars: two wallets with old-key secrets (one also in an archived revision), and one already rotated.</summary>
    private static MemoryStore WalletStore(bool quantum)
    {
        var store = new MemoryStore();
        store.Put("a", PrivateKey0, CoreWalletCrypto.Encrypt(KeyA, Keys.OldSettings(quantum)));
        store.Put("a", Phrase0, CoreWalletCrypto.Encrypt(Phrase, Keys.OldSettings(quantum)));
        store.Put("a", PrivateKey1, CoreWalletCrypto.Encrypt(KeyB, Keys.OldSettings(quantum)));
        store.Put("a", ArchivedKey0, CoreWalletCrypto.Encrypt(KeyA, Keys.OldSettings(quantum)));
        store.Put("b", PrivateKey0, CoreWalletCrypto.Encrypt(KeyB, Keys.OldSettings(quantum)));
        store.Put("b", Phrase0, null);
        store.Put("c", PrivateKey0, CoreWalletCrypto.Encrypt(KeyA, Keys.NewSettings(quantum)));
        return store;
    }

    private BackupWriter NewBackup(MemoryStore store, KeySet keySet = KeySet.OASISProviderPrivateKeys)
        => BackupWriter.Create(Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".jsonl"),
            new BackupHeader(BackupHeader.FormatName, BackupHeader.CurrentVersion, keySet, store.Kind, store.Target, DateTimeOffset.UtcNow));

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Dry_run_counts_every_value_and_writes_nothing(bool quantum)
    {
        MemoryStore store = WalletStore(quantum);
        var before = store.Snapshot();

        RotationReport report = await Engine(quantum).RotateAsync(store, batchSize: 2, maxBatches: null, backup: null, CancellationToken.None);

        Assert.AreEqual(0, store.Applies);
        CollectionAssert.AreEquivalent(before.Keys.ToList(), store.Snapshot().Keys.ToList());
        foreach (var (id, values) in before)
            CollectionAssert.AreEquivalent(values.ToList(), store.Snapshot()[id].ToList());

        Assert.AreEqual(RotationModes.DryRun, report.Mode);
        Assert.AreEqual(3, report.Records);
        Assert.AreEqual(2, report.Batches);
        Assert.AreEqual(0, report.RecordsWritten);
        FieldCounts keys = report.Fields[FieldKind.PrivateKey].Current;
        Assert.AreEqual(4, keys.Values);
        Assert.AreEqual(3, keys.OldKey);
        Assert.AreEqual(1, keys.NewKey);
        Assert.AreEqual(quantum ? 4 : 0, keys.QuantumWrapped);
        Assert.AreEqual(1, report.Fields[FieldKind.PrivateKey].Archive.OldKey);
        Assert.AreEqual(1, report.Fields[FieldKind.SecretRecoveryPhrase].Current.OldKey);
        Assert.AreEqual(1, report.Fields[FieldKind.SecretRecoveryPhrase].Current.Empty);
        Assert.AreEqual("clean", report.Result);
    }

    [TestMethod]
    public async Task Dry_run_without_the_new_key_reports_rotated_values_as_unreadable()
    {
        RotationReport report = await Engine(false, withNewKey: false).RotateAsync(WalletStore(false), 100, null, null, CancellationToken.None);

        Assert.IsFalse(report.NewKeySupplied);
        Assert.AreEqual(1, report.Fields[FieldKind.PrivateKey].Current.Unreadable);
        Assert.AreEqual("problems", report.Result);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Execute_rotates_every_old_value_backs_it_up_first_and_verifies_it(bool quantum)
    {
        MemoryStore store = WalletStore(quantum);
        var before = store.Snapshot();
        using BackupWriter backup = NewBackup(store);
        var entriesAtApply = new List<int>();
        store.BeforeApply = _ => entriesAtApply.Add(backup.Entries);

        RotationReport report = await Engine(quantum).RotateAsync(store, 1, null, backup, CancellationToken.None);

        Assert.AreEqual("clean", report.Result, report.ToJson());
        Assert.AreEqual(2, report.RecordsWritten);
        Assert.AreEqual(2, report.BackupEntries);
        CollectionAssert.AreEqual(new[] { 1, 2 }, entriesAtApply, "Each record is in the backup before it is written.");
        Assert.AreEqual(3, report.Fields[FieldKind.PrivateKey].Current.Rotated);
        Assert.AreEqual(1, report.Fields[FieldKind.PrivateKey].Archive.Rotated);
        Assert.AreEqual(1, report.Fields[FieldKind.SecretRecoveryPhrase].Current.Rotated);

        // Core, configured with the new key, reads every rotated secret.
        Assert.AreEqual(KeyA, CoreWalletCrypto.Decrypt(store.Get("a", PrivateKey0)!, Keys.NewSettings(quantum)));
        Assert.AreEqual(Phrase, CoreWalletCrypto.Decrypt(store.Get("a", Phrase0)!, Keys.NewSettings(quantum)));
        Assert.AreEqual(KeyB, CoreWalletCrypto.Decrypt(store.Get("a", PrivateKey1)!, Keys.NewSettings(quantum)));
        Assert.AreEqual(KeyA, CoreWalletCrypto.Decrypt(store.Get("a", ArchivedKey0)!, Keys.NewSettings(quantum)));
        Assert.AreEqual(KeyB, CoreWalletCrypto.Decrypt(store.Get("b", PrivateKey0)!, Keys.NewSettings(quantum)));
        Assert.IsNull(store.Get("b", Phrase0));
        Assert.AreEqual(before["c"][PrivateKey0], store.Get("c", PrivateKey0), "An already-rotated value is left alone.");
    }

    [TestMethod]
    public async Task A_second_run_writes_nothing()
    {
        MemoryStore store = WalletStore(false);
        using (BackupWriter first = NewBackup(store))
            await Engine(false).RotateAsync(store, 100, null, first, CancellationToken.None);

        int applies = store.Applies;
        using BackupWriter second = NewBackup(store);
        RotationReport rerun = await Engine(false).RotateAsync(store, 100, null, second, CancellationToken.None);

        Assert.AreEqual(applies, store.Applies);
        Assert.AreEqual(0, rerun.RecordsWritten);
        Assert.AreEqual(0, rerun.BackupEntries);
        Assert.AreEqual(0, rerun.Fields[FieldKind.PrivateKey].Current.OldKey);
        Assert.AreEqual(4, rerun.Fields[FieldKind.PrivateKey].Current.NewKey);
        Assert.AreEqual("clean", rerun.Result);
    }

    [TestMethod]
    public async Task The_backup_holds_ciphertext_only_and_round_trips()
    {
        MemoryStore store = WalletStore(false);
        string path;
        using (BackupWriter backup = NewBackup(store))
        {
            await Engine(false).RotateAsync(store, 100, null, backup, CancellationToken.None);
            path = Directory.GetFiles(_directory).Single();
        }

        string text = File.ReadAllText(path);
        foreach (string secret in new[] { KeyA, KeyB, Phrase, Keys.Old, Keys.New, Keys.Quantum })
            Assert.IsFalse(text.Contains(secret, StringComparison.Ordinal), "The backup must not contain plaintext or keys.");

        var (header, entries) = BackupReader.Read(path);
        Assert.AreEqual(KeySet.OASISProviderPrivateKeys, header.KeySet);
        Assert.AreEqual(store.Target, header.Target);
        Assert.AreEqual(2, entries.Count);
        BackupChange archived = entries.Single(entry => entry.Id == "a").Changes.Single(change => change.ArchiveIndex == 0);
        Assert.AreEqual(ArchivedKey0.Path, archived.Path);
        Assert.AreEqual(store.Get("a", ArchivedKey0), archived.New);
        Assert.AreEqual(KeyA, CoreWalletCrypto.Decrypt(archived.Old, Keys.OldSettings(false)));
    }

    [TestMethod]
    public void A_backup_file_is_never_overwritten()
    {
        var store = new MemoryStore();
        string path = Path.Combine(_directory, "existing.jsonl");
        File.WriteAllText(path, "keep");

        Assert.ThrowsException<IOException>(() => BackupWriter.Create(path,
            new BackupHeader(BackupHeader.FormatName, BackupHeader.CurrentVersion, KeySet.AvatarPassword, store.Kind, store.Target, DateTimeOffset.UtcNow)));
        Assert.AreEqual("keep", File.ReadAllText(path));
    }

    [DataTestMethod]
    [DataRow("{\"format\":\"something-else\",\"version\":1,\"keySet\":\"AvatarPassword\",\"store\":\"m\",\"target\":\"t\",\"createdUtc\":\"2026-12-13T00:00:00Z\"}\n")]
    [DataRow("{\"format\":\"oasis-key-rotation-backup\",\"version\":2,\"keySet\":\"AvatarPassword\",\"store\":\"m\",\"target\":\"t\",\"createdUtc\":\"2026-12-13T00:00:00Z\"}\n")]
    [DataRow("")]
    public void Backups_of_another_format_or_version_are_refused(string content)
    {
        string path = Path.Combine(_directory, "other.jsonl");
        File.WriteAllText(path, content);

        Assert.ThrowsException<InvalidDataException>(() => BackupReader.Read(path));
    }

    [TestMethod]
    public void A_truncated_backup_entry_is_refused()
    {
        string path = Path.Combine(_directory, "truncated.jsonl");
        File.WriteAllText(path, "{\"format\":\"oasis-key-rotation-backup\",\"version\":1,\"keySet\":\"AvatarPassword\",\"store\":\"m\",\"target\":\"t\",\"createdUtc\":\"2026-12-13T00:00:00Z\"}\n{\"id\":\"a\",\"chan");

        Assert.ThrowsException<System.Text.Json.JsonException>(() => BackupReader.Read(path));
    }

    [TestMethod]
    public async Task A_record_changed_after_it_was_read_is_not_overwritten()
    {
        MemoryStore store = WalletStore(false);
        string concurrent = CoreWalletCrypto.Encrypt(KeyB, Keys.OldSettings(false));
        store.BeforeApply = id =>
        {
            if (id == "b")
                store.Put("b", PrivateKey0, concurrent);
        };
        using BackupWriter backup = NewBackup(store);

        RotationReport report = await Engine(false).RotateAsync(store, 100, null, backup, CancellationToken.None);

        Assert.AreEqual(concurrent, store.Get("b", PrivateKey0));
        Assert.AreEqual(1, report.Fields[FieldKind.PrivateKey].Current.Conflicts);
        Assert.AreEqual(1, report.RecordsWritten);
        Assert.AreEqual("problems", report.Result);
    }

    [TestMethod]
    public async Task A_value_that_does_not_read_back_is_a_verify_failure_and_stops_the_run()
    {
        MemoryStore store = WalletStore(false);
        string untouched = store.Get("b", PrivateKey0)!;
        store.ReadBackOverride = (id, location, value) => id == "a" && location == PrivateKey0 ? "tampered" : value;
        using BackupWriter backup = NewBackup(store);

        RotationReport report = await Engine(false).RotateAsync(store, 100, null, backup, CancellationToken.None);

        Assert.AreEqual(1, report.Fields[FieldKind.PrivateKey].Current.VerifyFailures);
        Assert.IsTrue(report.StoppedOnVerifyFailure);
        Assert.IsFalse(report.Complete);
        Assert.IsNull(report.RecordsInStore, "A stopped run does not claim to have reached every record.");
        Assert.AreEqual(1, report.Records, "Nothing is read or written after the failure.");
        Assert.AreEqual(1, store.Applies);
        Assert.AreEqual(untouched, store.Get("b", PrivateKey0));
        Assert.AreEqual("problems", report.Result);
    }

    [TestMethod]
    public async Task A_replacement_that_fails_its_check_is_never_written_and_stops_the_run()
    {
        MemoryStore store = WalletStore(false);
        var before = store.Snapshot();
        using BackupWriter backup = NewBackup(store);
        var engine = new RotationEngine(KeySet.OASISProviderPrivateKeys, Keys.OldSettings(false), Keys.NewSettings(false), new OldKeyEncryptingCipher());

        RotationReport report = await engine.RotateAsync(store, 100, null, backup, CancellationToken.None);

        Assert.AreEqual(0, store.Applies);
        Assert.AreEqual(0, backup.Entries);
        Assert.AreEqual(1, report.Records);
        Assert.AreEqual(1, report.Fields[FieldKind.PrivateKey].Current.VerifyFailures);
        Assert.IsTrue(report.StoppedOnVerifyFailure);
        Assert.AreEqual("problems", report.Result);
        foreach (var (id, values) in before)
            foreach (var (location, value) in values)
                Assert.AreEqual(value, store.Get(id, location));
    }

    /// <summary>A broken encryption: "re-encrypts" under the old key, so the replacement is not the new key's.</summary>
    private sealed class OldKeyEncryptingCipher : IFieldCipher
    {
        private readonly ProviderSecretCipher _real = new();

        public bool CarriesRijndaelLayer(string stored, NextGenSoftware.OASIS.API.DNA.EncryptionSettings settings) => _real.CarriesRijndaelLayer(stored, settings);

        public string? TryDecrypt(string stored, NextGenSoftware.OASIS.API.DNA.EncryptionSettings settings) => _real.TryDecrypt(stored, settings);

        public string Encrypt(string plaintext, NextGenSoftware.OASIS.API.DNA.EncryptionSettings settings) => _real.Encrypt(plaintext, Keys.OldSettings(false));
    }

    [TestMethod]
    public async Task A_complete_run_checks_it_reached_every_record()
    {
        MemoryStore store = WalletStore(false);

        RotationReport clean = await Engine(false).RotateAsync(store, 2, null, null, CancellationToken.None);
        Assert.AreEqual(3, clean.RecordsInStore);
        Assert.AreEqual("clean", clean.Result, clean.ToJson());

        store.CountOverride = 4;
        RotationReport gap = await Engine(false).RotateAsync(store, 2, null, null, CancellationToken.None);
        Assert.AreEqual(3, gap.Records);
        Assert.AreEqual(4, gap.RecordsInStore);
        Assert.AreEqual("problems", gap.Result);

        RotationReport partial = await Engine(false).RotateAsync(store, 1, 1, null, CancellationToken.None);
        Assert.IsNull(partial.RecordsInStore, "A run stopped at --max-batches is not checked for completeness.");
        Assert.AreEqual("incomplete", partial.Result);
    }

    [TestMethod]
    public async Task Unhandled_secret_values_are_reported_and_the_known_values_still_rotate()
    {
        MemoryStore store = WalletStore(false);
        store.UnhandledSecretValues["a"] = 2;
        using BackupWriter backup = NewBackup(store);

        RotationReport report = await Engine(false).RotateAsync(store, 100, null, backup, CancellationToken.None);

        Assert.AreEqual(2, report.UnhandledSecretValues);
        Assert.AreEqual(3, report.Fields[FieldKind.PrivateKey].Current.Rotated);
        Assert.AreEqual("problems", report.Result);
    }

    [TestMethod]
    public async Task A_record_with_shape_problems_is_counted_and_never_written()
    {
        MemoryStore store = WalletStore(false);
        store.ShapeProblems["a"] = 2;
        using BackupWriter backup = NewBackup(store);

        RotationReport report = await Engine(false).RotateAsync(store, 100, null, backup, CancellationToken.None);

        Assert.AreEqual(1, report.RecordsWithShapeProblems);
        Assert.AreEqual(2, report.ShapeProblems);
        Assert.AreEqual(1, report.RecordsWritten);
        Assert.AreEqual(KeyA, CoreWalletCrypto.Decrypt(store.Get("a", PrivateKey0)!, Keys.OldSettings(false)));
        Assert.AreEqual("problems", report.Result);
    }

    [TestMethod]
    public async Task Unreadable_and_ambiguous_values_are_left_alone()
    {
        var store = new MemoryStore();
        store.Put("x", PrivateKey0, CoreWalletCrypto.Encrypt(KeyA, KeySets.WithKey(Keys.Section(false), Keys.Other)));
        store.Put("x", Phrase0, "plain text that was never encrypted");
        using BackupWriter backup = NewBackup(store);

        RotationReport report = await Engine(false).RotateAsync(store, 100, null, backup, CancellationToken.None);

        Assert.AreEqual(0, store.Applies);
        Assert.AreEqual(1, report.Fields[FieldKind.PrivateKey].Current.Unreadable);
        Assert.AreEqual(1, report.Fields[FieldKind.SecretRecoveryPhrase].Current.Unreadable);
        Assert.AreEqual("problems", report.Result);
    }

    [TestMethod]
    public async Task Max_batches_stops_early_and_the_next_run_continues()
    {
        MemoryStore store = WalletStore(false);
        using (BackupWriter first = NewBackup(store))
        {
            RotationReport partial = await Engine(false).RotateAsync(store, 1, 1, first, CancellationToken.None);
            Assert.IsFalse(partial.Complete);
            Assert.AreEqual("incomplete", partial.Result);
            Assert.AreEqual(1, partial.Records);
        }

        using BackupWriter second = NewBackup(store);
        RotationReport rest = await Engine(false).RotateAsync(store, 1, null, second, CancellationToken.None);

        Assert.IsTrue(rest.Complete);
        Assert.AreEqual(1, rest.RecordsWritten);
        Assert.AreEqual(0, rest.Fields[FieldKind.PrivateKey].Current.OldKey - rest.Fields[FieldKind.PrivateKey].Current.Rotated);
        Assert.AreEqual("clean", rest.Result);
    }

    [TestMethod]
    public async Task Cancellation_stops_between_records()
    {
        using var cancellation = new CancellationTokenSource();
        MemoryStore store = WalletStore(false);
        store.BeforeApply = _ => cancellation.Cancel();
        using BackupWriter backup = NewBackup(store);

        await Assert.ThrowsExceptionAsync<OperationCanceledException>(() => Engine(false).RotateAsync(store, 100, null, backup, cancellation.Token));

        // The record being written when the cancel came was still completed, verified and backed up.
        Assert.AreEqual(1, store.Applies);
        Assert.AreEqual(1, backup.Entries);
        Assert.AreEqual(KeyA, CoreWalletCrypto.Decrypt(store.Get("a", PrivateKey0)!, Keys.NewSettings(false)));
    }

    [TestMethod]
    public async Task Execute_needs_the_new_key()
    {
        MemoryStore store = WalletStore(false);
        using BackupWriter backup = NewBackup(store);

        await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => Engine(false, withNewKey: false).RotateAsync(store, 100, null, backup, CancellationToken.None));
        await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => Engine(false, withNewKey: false).RollbackAsync(store, Array.Empty<BackupEntry>(), false, CancellationToken.None));
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Rollback_restores_the_exact_old_ciphertext(bool quantum)
    {
        MemoryStore store = WalletStore(quantum);
        var before = store.Snapshot();
        string path = Path.Combine(_directory, "rotation.jsonl");
        using (BackupWriter backup = BackupWriter.Create(path, new BackupHeader(BackupHeader.FormatName, BackupHeader.CurrentVersion, KeySet.OASISProviderPrivateKeys, store.Kind, store.Target, DateTimeOffset.UtcNow)))
            await Engine(quantum).RotateAsync(store, 100, null, backup, CancellationToken.None);

        var (_, entries) = BackupReader.Read(path);
        int applies = store.Applies;

        RotationReport dryRun = await Engine(quantum).RollbackAsync(store, entries, execute: false, CancellationToken.None);
        Assert.AreEqual(applies, store.Applies, "A rollback dry run writes nothing.");
        Assert.AreEqual(RotationModes.RollbackDryRun, dryRun.Mode);
        Assert.AreEqual(3, dryRun.Fields[FieldKind.PrivateKey].Current.NewKey);
        Assert.AreEqual("clean", dryRun.Result, dryRun.ToJson());

        RotationReport rollback = await Engine(quantum).RollbackAsync(store, entries, execute: true, CancellationToken.None);
        Assert.AreEqual("clean", rollback.Result, rollback.ToJson());
        Assert.AreEqual(3, rollback.Fields[FieldKind.PrivateKey].Current.Restored);
        Assert.AreEqual(1, rollback.Fields[FieldKind.PrivateKey].Archive.Restored);
        Assert.AreEqual(1, rollback.Fields[FieldKind.SecretRecoveryPhrase].Current.Restored);

        foreach (var (id, values) in before)
            foreach (var (location, value) in values)
                Assert.AreEqual(value, store.Get(id, location));

        RotationReport again = await Engine(quantum).RollbackAsync(store, entries, execute: true, CancellationToken.None);
        Assert.AreEqual(0, again.RecordsWritten, "A second rollback finds nothing to restore.");
        Assert.AreEqual(3, again.Fields[FieldKind.PrivateKey].Current.OldKey);
    }

    [TestMethod]
    public async Task Rollback_leaves_values_changed_since_the_rotation_and_reports_missing_records()
    {
        MemoryStore store = WalletStore(false);
        string path = Path.Combine(_directory, "rotation.jsonl");
        using (BackupWriter backup = BackupWriter.Create(path, new BackupHeader(BackupHeader.FormatName, BackupHeader.CurrentVersion, KeySet.OASISProviderPrivateKeys, store.Kind, store.Target, DateTimeOffset.UtcNow)))
            await Engine(false).RotateAsync(store, 100, null, backup, CancellationToken.None);

        var (_, entries) = BackupReader.Read(path);
        string changed = CoreWalletCrypto.Encrypt(KeyB, Keys.NewSettings(false));
        store.Put("b", PrivateKey0, changed);
        var withMissing = entries.Append(new BackupEntry("gone", Array.Empty<BackupChange>(), Array.Empty<BackupChecksum>())).ToList();

        RotationReport rollback = await Engine(false).RollbackAsync(store, withMissing, execute: true, CancellationToken.None);

        Assert.AreEqual(changed, store.Get("b", PrivateKey0));
        Assert.AreEqual(1, rollback.Fields[FieldKind.PrivateKey].Current.Conflicts);
        Assert.AreEqual(1, rollback.RecordsMissing);
        Assert.AreEqual(KeyA, CoreWalletCrypto.Decrypt(store.Get("a", PrivateKey0)!, Keys.OldSettings(false)));
        Assert.AreEqual("problems", rollback.Result);
    }

    [TestMethod]
    public async Task Rollback_stops_at_a_restored_value_that_does_not_read_back()
    {
        MemoryStore store = WalletStore(false);
        string path = Path.Combine(_directory, "rotation.jsonl");
        using (BackupWriter backup = BackupWriter.Create(path, new BackupHeader(BackupHeader.FormatName, BackupHeader.CurrentVersion, KeySet.OASISProviderPrivateKeys, store.Kind, store.Target, DateTimeOffset.UtcNow)))
            await Engine(false).RotateAsync(store, 100, null, backup, CancellationToken.None);

        var (_, entries) = BackupReader.Read(path);
        string rotatedB = store.Get("b", PrivateKey0)!;
        int appliesBefore = store.Applies;
        store.ReadBackOverride = (id, location, value) => id == "a" && location == PrivateKey0 && store.Applies > appliesBefore ? "tampered" : value;

        RotationReport rollback = await Engine(false).RollbackAsync(store, entries, execute: true, CancellationToken.None);

        Assert.IsTrue(rollback.StoppedOnVerifyFailure);
        Assert.AreEqual(1, rollback.Records);
        Assert.AreEqual(rotatedB, store.Get("b", PrivateKey0), "Nothing is restored after the failure.");
        Assert.AreEqual("problems", rollback.Result);
    }

    [TestMethod]
    public async Task Rollback_refuses_a_backup_pair_that_does_not_hold_the_same_secret()
    {
        var store = new MemoryStore();
        string rotated = CoreWalletCrypto.Encrypt(KeyA, Keys.NewSettings(false));
        store.Put("a", PrivateKey0, rotated);
        var forged = new BackupEntry("a", new[] { new BackupChange(FieldKind.PrivateKey, PrivateKey0.Path, null, CoreWalletCrypto.Encrypt(KeyB, Keys.OldSettings(false)), rotated) }, Array.Empty<BackupChecksum>());

        RotationReport rollback = await Engine(false).RollbackAsync(store, new[] { forged }, execute: true, CancellationToken.None);

        Assert.AreEqual(rotated, store.Get("a", PrivateKey0));
        Assert.AreEqual(1, rollback.Fields[FieldKind.PrivateKey].Current.VerifyFailures);
        Assert.AreEqual(0, store.Applies);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Avatar_passwords_are_rewrapped_and_still_verify(bool quantum)
    {
        var store = new MemoryStore();
        store.Put("a", Password, PasswordEncryptionHelper.HashPassword("first password", Keys.OldSettings(quantum)));
        store.Put("b", Password, PasswordEncryptionHelper.HashPassword("second password", Keys.Section(quantum, rijndaelEnabled: false)));
        store.Put("c", Password, null);
        using BackupWriter backup = NewBackup(store, KeySet.AvatarPassword);

        RotationReport report = await Engine(quantum, keySet: KeySet.AvatarPassword).RotateAsync(store, 100, null, backup, CancellationToken.None);

        FieldCounts counts = report.Fields[FieldKind.Password].Current;
        Assert.AreEqual(1, counts.Rotated);
        Assert.AreEqual(1, counts.NoRijndaelLayer);
        Assert.AreEqual(1, counts.Empty);
        Assert.AreEqual("clean", report.Result, report.ToJson());
        Assert.IsTrue(PasswordEncryptionHelper.VerifyPassword("first password", store.Get("a", Password)!, Keys.NewSettings(quantum)));
        Assert.IsFalse(PasswordEncryptionHelper.VerifyPassword("first password", store.Get("a", Password)!, Keys.OldSettings(quantum)));
        Assert.IsFalse(report.Fields.ContainsKey(FieldKind.PrivateKey), "The password key set does not touch wallets.");
    }

    [TestMethod]
    public async Task The_wallet_key_set_ignores_passwords()
    {
        var store = new MemoryStore();
        string password = PasswordEncryptionHelper.HashPassword("pw", Keys.OldSettings(false));
        store.Put("a", Password, password);
        using BackupWriter backup = NewBackup(store);

        RotationReport report = await Engine(false).RotateAsync(store, 100, null, backup, CancellationToken.None);

        Assert.AreEqual(password, store.Get("a", Password));
        Assert.AreEqual(0, report.Fields[FieldKind.PrivateKey].Current.Values);
        Assert.AreEqual(0, store.Applies);
    }

    [TestMethod]
    public async Task Throughput_is_reported_for_planning_the_maintenance_window()
    {
        // Rijndael256 derives the AES key with PBKDF2 on every call, so each value costs several derivations.
        var store = new MemoryStore();
        for (int i = 0; i < 20; i++)
            store.Put(i.ToString("D3"), PrivateKey0, CoreWalletCrypto.Encrypt(KeyA, Keys.OldSettings(true)));
        using BackupWriter backup = NewBackup(store);

        var clock = Stopwatch.StartNew();
        RotationReport report = await Engine(true).RotateAsync(store, 100, null, backup, CancellationToken.None);
        clock.Stop();

        Assert.AreEqual(20, report.Fields[FieldKind.PrivateKey].Current.Rotated);
        Console.WriteLine($"Rotated 20 values in {clock.ElapsedMilliseconds} ms ({clock.ElapsedMilliseconds / 20.0:F1} ms per value, in-memory store).");
    }
}

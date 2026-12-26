using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

namespace NextGenSoftware.OASIS.KeyRotation.IntegrationTests;

/// <summary>
/// The tool end to end against a real MongoDB, on avatar documents written by the real MongoDBOASIS provider with
/// version control on, so archived revisions hold copies of the secrets too. Each test uses its own database and
/// drops it afterwards.
/// </summary>
[TestClass]
public class MongoKeyRotationTests
{
    private const string Phrase = "synthetic test phrase one two three four five six seven eight nine";

    private string _connection = null!;
    private string _database = null!;
    private string _directory = null!;
    private Dictionary<string, string> _environment = null!;

    [TestInitialize]
    public void Setup()
    {
        _connection = LocalMongo.ConnectionString();
        _database = LocalMongo.NewDatabaseName();
        _directory = Directory.CreateTempSubdirectory("keyrot-it-").FullName;
        _environment = new Dictionary<string, string>
        {
            [RotationOptions.DefaultOldKeyVariable] = Keys.Old,
            [RotationOptions.DefaultNewKeyVariable] = Keys.New
        };
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        await LocalMongo.DropAsync(_connection, _database);
        Directory.Delete(_directory, recursive: true);
    }

    private async Task<(int ExitCode, JsonNode Report, string Output)> RunTool(params string[] args)
    {
        using var output = new StringWriter();
        int exitCode = await KeyRotationCli.RunAsync(args, output, name => _environment.GetValueOrDefault(name), new NoPrompt(), KeyRotationCli.OpenMongoStore);
        string text = output.ToString();

        foreach (string secret in new[] { Keys.Old, Keys.New, Keys.Quantum, Phrase, _connection })
            Assert.IsFalse(text.Contains(secret, StringComparison.Ordinal), "The tool prints counts only.");

        return (exitCode, JsonNode.Parse(text)!, text);
    }

    private static int Count(JsonNode report, FieldKind kind, string place, string counter) => (int)report["fields"]![kind.ToString()]![place]![counter]!;

    private async Task<List<BsonDocument>> Documents()
        => await LocalMongo.Avatars(_connection, _database).Find(FilterDefinition<BsonDocument>.Empty).Sort(Builders<BsonDocument>.Sort.Ascending("_id")).ToListAsync();

    /// <summary>Every wallet secret in a document (current and archived), by path.</summary>
    private static Dictionary<string, string> Secrets(BsonDocument document)
    {
        var secrets = new Dictionary<string, string>();

        void Walk(BsonValue value, string path)
        {
            if (value.IsBsonDocument)
            {
                foreach (BsonElement element in value.AsBsonDocument)
                {
                    string child = path.Length == 0 ? element.Name : path + "." + element.Name;
                    if (element.Name is "PrivateKey" or "SecretRecoveryPhrase" && element.Value.IsString)
                        secrets[child] = element.Value.AsString;
                    else
                        Walk(element.Value, child);
                }
            }
            else if (value.IsBsonArray)
            {
                for (int i = 0; i < value.AsBsonArray.Count; i++)
                    Walk(value.AsBsonArray[i], path + "." + i);
            }
        }

        Walk(document, string.Empty);
        return secrets;
    }

    /// <summary>The document with every wallet secret and archive checksum blanked: what must not change.</summary>
    private static BsonDocument WithoutSecrets(BsonDocument document)
    {
        BsonDocument copy = document.DeepClone().AsBsonDocument;

        void Walk(BsonValue value)
        {
            if (value.IsBsonDocument)
            {
                foreach (BsonElement element in value.AsBsonDocument.ToList())
                {
                    if (element.Name is "PrivateKey" or "SecretRecoveryPhrase" or "sha256" && element.Value.IsString)
                        value.AsBsonDocument[element.Name] = "-";
                    else
                        Walk(element.Value);
                }
            }
            else if (value.IsBsonArray)
            {
                foreach (BsonValue item in value.AsBsonArray)
                    Walk(item);
            }
        }

        Walk(copy);
        return copy;
    }

    private static void AssertArchiveChecksumsVerify(BsonDocument document)
    {
        foreach (BsonValue entry in document[MongoAvatarRotationStore.ArchiveField]["records"].AsBsonArray)
            Assert.AreEqual(entry["sha256"].AsString, MongoAvatarRotationStore.Checksum(entry["bson"].AsBsonDocument));
    }

    /// <summary>Three avatars: two wallets (archived once by a second save), one wallet without a phrase, and none.</summary>
    private async Task<Dictionary<Guid, string[]>> SeedWallets(bool quantum)
    {
        var seeder = await Seeder.StartAsync(_connection, _database);
        var old = Keys.Settings(Keys.Old, quantum);
        string solana = Keys.RandomWalletKey(), ethereum = Keys.RandomWalletKey(), other = Keys.RandomWalletKey();

        IAvatar first = await seeder.SaveAsync("keyrot-first", null,
            Seeder.Wallet(ProviderType.SolanaOASIS, Keys.EncryptWalletSecret(solana, old), Keys.EncryptWalletSecret(Phrase, old)),
            Seeder.Wallet(ProviderType.EthereumOASIS, Keys.EncryptWalletSecret(ethereum, old), null));
        await seeder.SaveNewVersionAsync(first.Id, "Archived");
        IAvatar second = await seeder.SaveAsync("keyrot-second", null, Seeder.Wallet(ProviderType.SolanaOASIS, Keys.EncryptWalletSecret(other, old), null));
        await seeder.SaveAsync("keyrot-third", null);

        return new Dictionary<Guid, string[]> { [first.Id] = new[] { solana, Phrase, ethereum }, [second.Id] = new[] { other } };
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Dry_run_execute_rerun_and_rollback_on_provider_written_avatars(bool quantum)
    {
        Dictionary<Guid, string[]> plaintexts = await SeedWallets(quantum);
        string dna = TestDna.Write(_directory, _connection, _database, quantum);
        List<BsonDocument> original = await Documents();
        Assert.AreEqual(3, original.Count);
        Assert.AreEqual(1, original.Count(document => document.Contains(MongoAvatarRotationStore.ArchiveField)), "The provider archived the first avatar's previous revision.");

        // Dry run: counts everything, writes nothing.
        var (dryExit, dryRun, dryText) = await RunTool("--dna", dna);
        Assert.AreEqual(ExitCodes.Clean, dryExit, dryText);
        Assert.AreEqual("old", (string?)dryRun["dnaKeyMatches"]);
        Assert.AreEqual(3, (int)dryRun["records"]!);
        Assert.AreEqual(3, (long)dryRun["recordsInStore"]!, "The run reached every avatar.");
        Assert.AreEqual(0, (int)dryRun["unhandledSecretValues"]!, "The provider stores wallet secrets only where the tool rotates them.");
        Assert.AreEqual(3, Count(dryRun, FieldKind.PrivateKey, "current", "oldKey"));
        Assert.AreEqual(2, Count(dryRun, FieldKind.PrivateKey, "archive", "oldKey"));
        Assert.AreEqual(1, Count(dryRun, FieldKind.SecretRecoveryPhrase, "current", "oldKey"));
        Assert.AreEqual(1, Count(dryRun, FieldKind.SecretRecoveryPhrase, "archive", "oldKey"));
        Assert.AreEqual(quantum ? 3 : 0, Count(dryRun, FieldKind.PrivateKey, "current", "quantumWrapped"));
        CollectionAssert.AreEqual(original, await Documents(), "A dry run writes nothing.");

        // Execute: every secret, current and archived, moves to the new key; nothing else changes.
        string backup = Path.Combine(_directory, "rotation-1.jsonl");
        var (exit, executed, text) = await RunTool("--dna", dna, "--execute", "--backup", backup, "--batch-size", "2");
        Assert.AreEqual(ExitCodes.Clean, exit, text);
        Assert.AreEqual(2, (int)executed["recordsWritten"]!);
        Assert.AreEqual(2, (int)executed["batches"]!);
        Assert.AreEqual(3, Count(executed, FieldKind.PrivateKey, "current", "rotated"));
        Assert.AreEqual(2, Count(executed, FieldKind.PrivateKey, "archive", "rotated"));
        Assert.AreEqual(1, Count(executed, FieldKind.SecretRecoveryPhrase, "archive", "rotated"));

        List<BsonDocument> rotated = await Documents();
        var newSettings = Keys.Settings(Keys.New, quantum);
        for (int i = 0; i < original.Count; i++)
        {
            Assert.AreEqual(WithoutSecrets(original[i]), WithoutSecrets(rotated[i]), "Only the secrets and archive checksums change.");
            Dictionary<string, string> before = Secrets(original[i]), after = Secrets(rotated[i]);
            CollectionAssert.AreEquivalent(before.Keys.ToList(), after.Keys.ToList());
            foreach (var (path, value) in after)
            {
                Assert.AreNotEqual(before[path], value, path);
                Assert.AreEqual(Keys.DecryptWalletSecret(before[path], Keys.Settings(Keys.Old, quantum)), Keys.DecryptWalletSecret(value, newSettings), path);
            }
            if (rotated[i].Contains(MongoAvatarRotationStore.ArchiveField))
                AssertArchiveChecksumsVerify(rotated[i]);
        }

        // The provider loads the rotated avatar, and Core's WalletManager, configured with the new key, decrypts it.
        var seeder = await Seeder.StartAsync(_connection, _database);
        var rotatedDna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { Security = new SecuritySettings
        {
            OASISProviderPrivateKeys = newSettings, AvatarPassword = newSettings
        } } };
        OASISDNA? previousDna = ProviderManager.Instance.OASISDNA;
        ProviderManager.Instance.OASISDNA = rotatedDna;
        try
        {
            var walletManager = new WalletManager(null, rotatedDna);
            foreach (var (id, secrets) in plaintexts)
            {
                var loaded = await seeder.Provider.LoadAvatarAsync(id);
                Assert.IsFalse(loaded.IsError, loaded.Message);
                var values = new List<string>();
                foreach (IProviderWallet wallet in loaded.Result.ProviderWallets.Values.SelectMany(list => list))
                {
                    var read = walletManager.GetWalletThatPublicKeyBelongsTo(wallet.PublicKey, loaded.Result, showPrivateKey: true, showSecretWords: true);
                    Assert.IsFalse(read.IsError, read.Message);
                    values.AddRange(new[] { read.Result.PrivateKey, read.Result.SecretRecoveryPhrase }.OfType<string>());
                }
                CollectionAssert.AreEquivalent(secrets, values);
            }
        }
        finally
        {
            ProviderManager.Instance.OASISDNA = previousDna;
        }

        // The backup holds ciphertext only.
        string backupText = File.ReadAllText(backup);
        foreach (string secret in plaintexts.Values.SelectMany(values => values).Append(Keys.Old).Append(Keys.New))
            Assert.IsFalse(backupText.Contains(secret, StringComparison.Ordinal));

        // A second run finds nothing to do.
        var (rerunExit, rerun, rerunText) = await RunTool("--dna", dna, "--execute", "--backup", Path.Combine(_directory, "rotation-2.jsonl"));
        Assert.AreEqual(ExitCodes.Clean, rerunExit, rerunText);
        Assert.AreEqual(0, (int)rerun["recordsWritten"]!);
        Assert.AreEqual(3, Count(rerun, FieldKind.PrivateKey, "current", "newKey"));
        CollectionAssert.AreEqual(rotated, await Documents());

        // Rollback: a dry run first, then the exact original documents come back.
        var (checkExit, check, checkText) = await RunTool("--dna", dna, "--rollback", backup);
        Assert.AreEqual(ExitCodes.Clean, checkExit, checkText);
        Assert.AreEqual("rollback-dry-run", (string?)check["mode"]);
        CollectionAssert.AreEqual(rotated, await Documents());

        var (rollbackExit, rollback, rollbackText) = await RunTool("--dna", dna, "--rollback", backup, "--execute");
        Assert.AreEqual(ExitCodes.Clean, rollbackExit, rollbackText);
        Assert.AreEqual(3, Count(rollback, FieldKind.PrivateKey, "current", "restored"));
        CollectionAssert.AreEqual(original, await Documents(), "Rollback restores every byte, archive checksums included.");
    }

    [TestMethod]
    public async Task The_provider_keeps_saving_and_archiving_rotated_avatars()
    {
        Dictionary<Guid, string[]> plaintexts = await SeedWallets(quantum: true);
        string dna = TestDna.Write(_directory, _connection, _database, quantum: true);
        var (exit, _, text) = await RunTool("--dna", dna, "--execute", "--backup", Path.Combine(_directory, "rotation.jsonl"));
        Assert.AreEqual(ExitCodes.Clean, exit, text);

        // Saving again makes the provider read and re-verify the rewritten archive before it adds a revision.
        var seeder = await Seeder.StartAsync(_connection, _database);
        Guid first = plaintexts.Keys.First();
        await seeder.SaveNewVersionAsync(first, "AfterRotation");

        BsonDocument document = (await Documents()).Single(candidate => candidate["Username"] == "keyrot-first");
        Assert.AreEqual(2, document[MongoAvatarRotationStore.ArchiveField]["records"].AsBsonArray.Count);
        AssertArchiveChecksumsVerify(document);
        foreach (string value in Secrets(document).Values)
            Keys.DecryptWalletSecret(value, Keys.Settings(Keys.New, quantum: true));

        var (afterExit, after, afterText) = await RunTool("--dna", dna);
        Assert.AreEqual(ExitCodes.Clean, afterExit, afterText);
        Assert.AreEqual(0, Count(after, FieldKind.PrivateKey, "current", "oldKey") + Count(after, FieldKind.PrivateKey, "archive", "oldKey"));
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Avatar_passwords_rotate_and_still_verify(bool quantum)
    {
        var seeder = await Seeder.StartAsync(_connection, _database);
        var old = Keys.Settings(Keys.Old, quantum);
        string wallet = Keys.EncryptWalletSecret(Keys.RandomWalletKey(), old);
        IAvatar avatar = await seeder.SaveAsync("keyrot-password", PasswordEncryptionHelper.HashPassword("correct horse battery staple", old),
            Seeder.Wallet(ProviderType.SolanaOASIS, wallet, null));
        await seeder.SaveNewVersionAsync(avatar.Id, "Archived");
        string dna = TestDna.Write(_directory, _connection, _database, quantum);

        var (exit, report, text) = await RunTool("--dna", dna, "--key-set", "AvatarPassword", "--execute", "--backup", Path.Combine(_directory, "passwords.jsonl"));

        Assert.AreEqual(ExitCodes.Clean, exit, text);
        Assert.AreEqual(1, Count(report, FieldKind.Password, "current", "rotated"));
        Assert.AreEqual(1, Count(report, FieldKind.Password, "archive", "rotated"));
        var loaded = await seeder.Provider.LoadAvatarAsync(avatar.Id);
        Assert.IsTrue(PasswordEncryptionHelper.VerifyPassword("correct horse battery staple", loaded.Result.Password, Keys.Settings(Keys.New, quantum)));
        Assert.IsFalse(PasswordEncryptionHelper.VerifyPassword("correct horse battery staple", loaded.Result.Password, old));
        BsonDocument document = (await Documents()).Single();
        Assert.AreEqual(wallet, Secrets(document).Values.First(), "The password key set leaves wallets alone.");
        AssertArchiveChecksumsVerify(document);
    }

    [TestMethod]
    public async Task A_record_changed_between_read_and_write_is_not_overwritten()
    {
        await SeedWallets(quantum: false);
        await using var store = new MongoAvatarRotationStore(new MongoDbContext(_connection, _database), KeySet.OASISProviderPrivateKeys);
        RotationRecord? record = null;
        await foreach (IReadOnlyList<RotationRecord> batch in store.ReadBatchesAsync(1, CancellationToken.None))
        {
            record = batch.Single();
            break;
        }
        Assert.IsNotNull(record);
        StoredValue value = record.Values.First(candidate => candidate.Value != null && !candidate.Location.InArchive);
        StoreWrite write = store.Plan(record, new[] { new FieldChange(value.Location, value.Value!, "replacement") });

        // Another writer changes the same secret after the tool read it.
        await LocalMongo.Avatars(_connection, _database).UpdateOneAsync(new BsonDocument("_id", MongoAvatarRotationStore.ParseId(record.Id)),
            new BsonDocument("$set", new BsonDocument(value.Location.Path, "concurrent")));

        Assert.AreEqual(ApplyOutcome.Conflict, await store.ApplyAsync(write, CancellationToken.None));
        Assert.AreEqual("concurrent", (await store.ReadAsync(record.Id, CancellationToken.None))!.ValueAt(value.Location));
    }

    [TestMethod]
    public void Only_a_MongoDB_on_this_machine_is_accepted()
    {
        LocalMongo.RequireLoopback("mongodb://127.0.0.1:27017");
        LocalMongo.RequireLoopback("mongodb://localhost:27017,[::1]:27018/?replicaSet=rs");
        Assert.ThrowsException<InvalidOperationException>(() => LocalMongo.RequireLoopback("mongodb://db.example.com:27017"));
        Assert.ThrowsException<InvalidOperationException>(() => LocalMongo.RequireLoopback("mongodb://127.0.0.1:27017,10.0.0.5:27017"));
        Assert.ThrowsException<InvalidOperationException>(() => LocalMongo.RequireLoopback("mongodb+srv://cluster0.example.mongodb.net"));
    }

    private sealed class NoPrompt : ISecretPrompt
    {
        public string? Read(string label) => throw new InvalidOperationException("The integration tests supply keys through the environment.");
    }
}

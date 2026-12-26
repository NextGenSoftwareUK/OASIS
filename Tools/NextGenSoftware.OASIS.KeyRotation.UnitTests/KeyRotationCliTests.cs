using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.KeyRotation.UnitTests;

/// <summary>The whole command line, with the DNA read from a real file and an in-memory store.</summary>
[TestClass]
public class KeyRotationCliTests
{
    private static readonly FieldLocation PrivateKey0 = new(FieldKind.PrivateKey, "ProviderWallets.0.1.0.PrivateKey", null);
    private static readonly string WalletKey = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();

    private string _directory = null!;
    private MemoryStore _store = null!;
    private Dictionary<string, string> _environment = null!;

    [TestInitialize]
    public void Setup()
    {
        _directory = Directory.CreateTempSubdirectory("keyrot-cli-").FullName;
        _store = new MemoryStore();
        _store.Put("ObjectId(\"a\")", PrivateKey0, CoreWalletCrypto.Encrypt(WalletKey, Keys.OldSettings(true)));
        _environment = new Dictionary<string, string>
        {
            [RotationOptions.DefaultOldKeyVariable] = Keys.Old,
            [RotationOptions.DefaultNewKeyVariable] = Keys.New
        };
    }

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_directory, recursive: true);

    private async Task<(int ExitCode, string Output)> Run(params string[] args)
    {
        using var output = new StringWriter();
        int exitCode = await KeyRotationCli.RunAsync(args, output, name => _environment.GetValueOrDefault(name), new FixedPrompt(), (_, _) => _store);
        return (exitCode, output.ToString());
    }

    private static void AssertNoSecrets(string output)
    {
        foreach (string secret in new[] { Keys.Old, Keys.New, Keys.Quantum, WalletKey, "ObjectId", "127.0.0.1" })
            Assert.IsFalse(output.Contains(secret, StringComparison.Ordinal), "Output must hold counts only.");
    }

    [TestMethod]
    public async Task Help_prints_usage()
    {
        var (exitCode, output) = await Run("--help");

        Assert.AreEqual(ExitCodes.Clean, exitCode);
        StringAssert.Contains(output, "--dry-run");
    }

    [TestMethod]
    public async Task A_dry_run_reports_counts_and_whether_the_DNA_key_is_the_old_key()
    {
        string dna = TestDna.Write(_directory, quantum: true);

        var (exitCode, output) = await Run("--dna", dna);

        Assert.AreEqual(ExitCodes.Clean, exitCode, output);
        JsonNode report = JsonNode.Parse(output)!;
        Assert.AreEqual("dry-run", (string?)report["mode"]);
        Assert.AreEqual("old", (string?)report["dnaKeyMatches"]);
        Assert.AreEqual(1, (int?)report["fields"]!["PrivateKey"]!["current"]!["oldKey"]);
        Assert.AreEqual(1, (int?)report["fields"]!["PrivateKey"]!["current"]!["quantumWrapped"]);
        Assert.AreEqual(0, _store.Applies);
        AssertNoSecrets(output);
    }

    [TestMethod]
    public async Task Execute_writes_the_backup_then_rotates_and_a_rollback_restores()
    {
        string dna = TestDna.Write(_directory, quantum: true);
        string backup = Path.Combine(_directory, "backup.jsonl");
        string original = _store.Get("ObjectId(\"a\")", PrivateKey0)!;

        var (exitCode, output) = await Run("--dna", dna, "--execute", "--backup", backup);

        Assert.AreEqual(ExitCodes.Clean, exitCode, output);
        Assert.AreEqual(1, (int?)JsonNode.Parse(output)!["fields"]!["PrivateKey"]!["current"]!["rotated"]);
        Assert.AreEqual(WalletKey, CoreWalletCrypto.Decrypt(_store.Get("ObjectId(\"a\")", PrivateKey0)!, Keys.NewSettings(true)));
        Assert.AreEqual(1, BackupReader.Read(backup).Entries.Count);
        AssertNoSecrets(output);

        var (again, againOutput) = await Run("--dna", dna, "--execute", "--backup", backup);
        Assert.AreEqual(ExitCodes.InvalidArguments, again);
        Assert.AreEqual("BACKUP_EXISTS", (string?)JsonNode.Parse(againOutput)!["code"]);

        var (rollback, rollbackOutput) = await Run("--dna", dna, "--rollback", backup, "--execute");
        Assert.AreEqual(ExitCodes.Clean, rollback, rollbackOutput);
        Assert.AreEqual(original, _store.Get("ObjectId(\"a\")", PrivateKey0));
        AssertNoSecrets(rollbackOutput);
    }

    [TestMethod]
    public async Task A_rollback_refuses_a_backup_from_another_key_set_or_target()
    {
        string dna = TestDna.Write(_directory, quantum: false);
        string otherSet = Path.Combine(_directory, "password.jsonl");
        using (BackupWriter.Create(otherSet, new BackupHeader(BackupHeader.FormatName, BackupHeader.CurrentVersion, KeySet.AvatarPassword, _store.Kind, _store.Target, DateTimeOffset.UtcNow))) { }
        string otherTarget = Path.Combine(_directory, "other-db.jsonl");
        using (BackupWriter.Create(otherTarget, new BackupHeader(BackupHeader.FormatName, BackupHeader.CurrentVersion, KeySet.OASISProviderPrivateKeys, _store.Kind, "other/Avatar", DateTimeOffset.UtcNow))) { }
        string garbage = Path.Combine(_directory, "garbage.jsonl");
        File.WriteAllText(garbage, "{not json");

        Assert.AreEqual("BACKUP_KEY_SET_MISMATCH", await ErrorCode("--dna", dna, "--rollback", otherSet));
        Assert.AreEqual("BACKUP_TARGET_MISMATCH", await ErrorCode("--dna", dna, "--rollback", otherTarget));
        Assert.AreEqual("BACKUP_INVALID", await ErrorCode("--dna", dna, "--rollback", garbage));
        Assert.AreEqual(0, _store.Applies);
    }

    [TestMethod]
    public async Task Configuration_errors_exit_with_2_and_a_code()
    {
        string noMongo = TestDna.Write(Directory.CreateTempSubdirectory("keyrot-cli-").FullName, quantum: false, withMongo: false);
        string notDna = Path.Combine(_directory, "not-dna.json");
        File.WriteAllText(notDna, "[1,2,3]");

        try
        {
            Assert.AreEqual("MONGO_SETTINGS_MISSING", await ErrorCode("--dna", noMongo));
            Assert.AreEqual("DNA_INVALID", await ErrorCode("--dna", notDna));
            Assert.AreEqual("KEY_ARGUMENT_REFUSED", await ErrorCode("--dna", notDna, "--old-key", Keys.Old));

            _environment.Remove(RotationOptions.DefaultOldKeyVariable);
            Assert.AreEqual("OLD_KEY_REQUIRED", await ErrorCode("--dna", TestDna.Write(_directory, quantum: false)));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(noMongo)!, recursive: true);
        }
    }

    [TestMethod]
    public async Task The_report_says_when_the_DNA_already_holds_the_new_key()
    {
        string dna = TestDna.Write(_directory, quantum: false, providerKey: Keys.New);

        var (_, output) = await Run("--dna", dna);

        Assert.AreEqual("new", (string?)JsonNode.Parse(output)!["dnaKeyMatches"]);
    }

    [TestMethod]
    public async Task Problems_exit_with_1_and_an_early_stop_with_3()
    {
        string dna = TestDna.Write(_directory, quantum: true);
        _store.Put("ObjectId(\"b\")", PrivateKey0, "not encrypted");
        _store.Put("ObjectId(\"c\")", PrivateKey0, CoreWalletCrypto.Encrypt(WalletKey, Keys.OldSettings(true)));

        Assert.AreEqual(ExitCodes.Problems, (await Run("--dna", dna)).ExitCode);
        Assert.AreEqual(ExitCodes.Incomplete, (await Run("--dna", dna, "--batch-size", "1", "--max-batches", "1")).ExitCode);
    }

    [TestMethod]
    public async Task A_store_failure_reports_the_exception_type_only()
    {
        string dna = TestDna.Write(_directory, quantum: false);
        using var output = new StringWriter();

        int exitCode = await KeyRotationCli.RunAsync(new[] { "--dna", dna }, output, name => _environment.GetValueOrDefault(name), new FixedPrompt(),
            (_, _) => throw new InvalidOperationException("database failure quoting secret-detail"));

        Assert.AreEqual(ExitCodes.Problems, exitCode);
        StringAssert.Contains(output.ToString(), "InvalidOperationException");
        Assert.IsFalse(output.ToString().Contains("secret-detail", StringComparison.Ordinal));
    }

    [TestMethod]
    public void The_DNA_is_read_from_exactly_the_named_file()
    {
        string dna = TestDna.Write(_directory, quantum: true);

        OASISDNA? loaded = KeyRotationCli.LoadDna(dna);

        Assert.IsNotNull(loaded);
        Assert.AreEqual("oasis_key_rotation_unit", loaded.OASIS.StorageProviders.MongoDBOASIS.DBName);
        Assert.AreEqual(Keys.Old, loaded.OASIS.Security.OASISProviderPrivateKeys.Rijndael256Key);
        Assert.IsNull(KeyRotationCli.LoadDna(Path.Combine(_directory, "missing.json")));
    }

    [TestMethod]
    public void The_Mongo_store_is_opened_from_the_DNA_settings_without_connecting()
    {
        OASISDNA dna = KeyRotationCli.LoadDna(TestDna.Write(_directory, quantum: false))!;

        IRotationStore store = KeyRotationCli.OpenMongoStore(dna, KeySet.AvatarPassword);

        Assert.AreEqual("oasis_key_rotation_unit/Avatar", store.Target);
    }

    private async Task<string?> ErrorCode(params string[] args)
    {
        var (exitCode, output) = await Run(args);
        Assert.AreEqual(ExitCodes.InvalidArguments, exitCode, output);
        AssertNoSecrets(output);
        return JsonDocument.Parse(output).RootElement.GetProperty("code").GetString();
    }
}

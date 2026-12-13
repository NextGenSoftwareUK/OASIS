using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using Rijndael256;
using Rijndael = Rijndael256.Rijndael;

// End-to-end harness for the key rotation tool: seeds a disposable database on a local MongoDB through the real
// MongoDBOASIS provider, runs the built tool as its own process (keys in its environment only), checks each report
// and the stored data with Core, then drops the database.
//
//   OASIS_KEY_ROTATION_MONGO=mongodb://127.0.0.1:27017 dotnet NextGenSoftware.OASIS.KeyRotation.TestHarness.dll --tool <path to NextGenSoftware.OASIS.KeyRotation.dll>
//
// Exit code 0 when every step passed, 1 otherwise. Never point it at a shared or production database.

string? toolPath = args.Length == 2 && args[0] == "--tool" ? args[1] : null;
if (toolPath == null || !File.Exists(toolPath))
{
    Console.Error.WriteLine("Usage: --tool <path to NextGenSoftware.OASIS.KeyRotation.dll>");
    return 2;
}

string connection = Environment.GetEnvironmentVariable("OASIS_KEY_ROTATION_MONGO") ?? "";
if (!IsLocal(connection))
{
    Console.Error.WriteLine("OASIS_KEY_ROTATION_MONGO must name a MongoDB on this machine (mongodb://127.0.0.1:<port>).");
    return 2;
}

string database = "oasis_keyrot_harness_" + Guid.NewGuid().ToString("N")[..12];
string directory = Directory.CreateTempSubdirectory("keyrot-harness-").FullName;
string oldKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(64));
string newKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(64));
string quantumKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
var failures = new List<string>();

void Check(bool condition, string step)
{
    Console.WriteLine($"{(condition ? "PASS" : "FAIL")}  {step}");
    if (!condition)
        failures.Add(step);
}

EncryptionSettings Settings(string key) => new()
{
    BCryptEncryptionEnabled = true,
    Rijndael256EncryptionEnabled = true,
    Rijndael256Key = key,
    QuantumEncryptionEnabled = true,
    QuantumEncryptionKey = quantumKey
};

string EncryptWalletSecret(string secret, EncryptionSettings settings)
    => PasswordEncryptionHelper.WrapQuantumLayer(Rijndael.Encrypt(secret, settings.Rijndael256Key, KeySize.Aes256), settings);

string? DecryptWalletSecret(string stored, EncryptionSettings settings)
{
    try
    {
        return Rijndael.Decrypt(PasswordEncryptionHelper.UnwrapQuantumLayer(stored, settings), settings.Rijndael256Key, KeySize.Aes256);
    }
    catch (CryptographicException)
    {
        return null;
    }
}

async Task<(int ExitCode, JsonNode? Report)> RunToolAsync(params string[] toolArgs)
{
    var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
    start.ArgumentList.Add(toolPath);
    foreach (string arg in toolArgs)
        start.ArgumentList.Add(arg);
    start.Environment["OASIS_ROTATION_OLD_KEY"] = oldKey;
    start.Environment["OASIS_ROTATION_NEW_KEY"] = newKey;

    using Process process = Process.Start(start)!;
    Task<string> stdout = process.StandardOutput.ReadToEndAsync();
    Task<string> stderr = process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    string output = await stdout + await stderr;

    Check(!new[] { oldKey, newKey, quantumKey, connection }.Any(secret => output.Contains(secret, StringComparison.Ordinal)),
        $"tool {string.Join(' ', toolArgs.Where(arg => arg.StartsWith("--", StringComparison.Ordinal)))}: output holds no key or connection string");

    try
    {
        return (process.ExitCode, JsonNode.Parse(await stdout));
    }
    catch (System.Text.Json.JsonException)
    {
        Console.WriteLine("The tool did not print a JSON report.");
        return (process.ExitCode, null);
    }
}

int Count(JsonNode? report, string kind, string place, string counter) => (int?)report?["fields"]?[kind]?[place]?[counter] ?? -1;

var client = new MongoClient(connection);

try
{
    // Seed through the provider: two wallets and a password on one avatar, archived once by a second save.
    var provider = new MongoDBOASIS(connection, database)
    {
        OASISDNA = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { Security = new SecuritySettings() } },
        IsVersionControlEnabled = true
    };
    Check(!(await provider.ActivateProviderAsync()).IsError, "provider activates on the disposable database");

    EncryptionSettings old = Settings(oldKey);
    string solanaKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
    string ethereumKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
    const string phrase = "synthetic test phrase one two three four five six seven eight nine";
    const string password = "correct horse battery staple";

    var avatar = new Avatar
    {
        Id = Guid.NewGuid(), Username = "keyrot-harness", Email = "keyrot-harness@example.invalid", FirstName = "Key", LastName = "Rotation",
        Password = PasswordEncryptionHelper.HashPassword(password, old)
    };
    avatar.ProviderWallets[ProviderType.SolanaOASIS] = new List<IProviderWallet>
    {
        new ProviderWallet { Id = Guid.NewGuid(), ProviderType = ProviderType.SolanaOASIS, PrivateKey = EncryptWalletSecret(solanaKey, old), SecretRecoveryPhrase = EncryptWalletSecret(phrase, old), PublicKey = "pub-1" }
    };
    avatar.ProviderWallets[ProviderType.EthereumOASIS] = new List<IProviderWallet>
    {
        new ProviderWallet { Id = Guid.NewGuid(), ProviderType = ProviderType.EthereumOASIS, PrivateKey = EncryptWalletSecret(ethereumKey, old), PublicKey = "pub-2" }
    };
    Check(!(await provider.SaveAvatarAsync(avatar)).IsError, "avatar with encrypted wallets saved");

    IAvatar reloaded = (await provider.LoadAvatarAsync(avatar.Id)).Result;
    reloaded.PreviousVersionId = reloaded.VersionId;
    reloaded.VersionId = Guid.NewGuid();
    reloaded.Version++;
    reloaded.FirstName = "Archived";
    Check(!(await provider.SaveAvatarAsync(reloaded)).IsError, "second version saved (previous revision archived)");

    var avatars = client.GetDatabase(database).GetCollection<BsonDocument>("Avatar");
    BsonDocument original = await avatars.Find(FilterDefinition<BsonDocument>.Empty).SingleAsync();
    Check(original.Contains("OasisHolonRevisionArchive"), "the provider kept the previous revision");

    // A DNA file naming the disposable database, its keys set to the old key.
    JsonNode dna = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TemplateDNA", "OASIS_DNA.json")).TrimStart('﻿'))!;
    dna["OASIS"]!["StorageProviders"]!["MongoDBOASIS"]!["ConnectionString"] = connection;
    dna["OASIS"]!["StorageProviders"]!["MongoDBOASIS"]!["DBName"] = database;
    foreach (string block in new[] { "OASISProviderPrivateKeys", "AvatarPassword" })
    {
        dna["OASIS"]!["Security"]![block]!["Rijndael256EncryptionEnabled"] = true;
        dna["OASIS"]!["Security"]![block]!["Rijndael256Key"] = oldKey;
        dna["OASIS"]!["Security"]![block]!["QuantumEncryptionEnabled"] = true;
        dna["OASIS"]!["Security"]![block]!["QuantumEncryptionKey"] = quantumKey;
    }
    string dnaPath = Path.Combine(directory, "OASIS_DNA.json");
    File.WriteAllText(dnaPath, dna.ToJsonString());

    var (dryExit, dryRun) = await RunToolAsync("--dna", dnaPath);
    Check(dryExit == 0 && Count(dryRun, "PrivateKey", "current", "oldKey") == 2 && Count(dryRun, "PrivateKey", "archive", "oldKey") == 2
        && Count(dryRun, "SecretRecoveryPhrase", "current", "oldKey") == 1, "dry run counts 2 current and 2 archived private keys, 1 phrase");
    Check((await avatars.Find(FilterDefinition<BsonDocument>.Empty).SingleAsync()).Equals(original), "dry run wrote nothing");

    string backup = Path.Combine(directory, "wallets.jsonl");
    var (exit, executed) = await RunToolAsync("--dna", dnaPath, "--execute", "--backup", backup);
    Check(exit == 0 && Count(executed, "PrivateKey", "current", "rotated") == 2 && Count(executed, "PrivateKey", "archive", "rotated") == 2
        && Count(executed, "SecretRecoveryPhrase", "current", "rotated") == 1, "execute rotates every wallet secret, archived copies included");
    string backupText = File.ReadAllText(backup);
    Check(!new[] { solanaKey, ethereumKey, phrase, oldKey, newKey }.Any(secret => backupText.Contains(secret, StringComparison.Ordinal)), "backup holds ciphertext only");

    IAvatar rotated = (await provider.LoadAvatarAsync(avatar.Id)).Result;
    EncryptionSettings next = Settings(newKey);
    IProviderWallet solana = rotated.ProviderWallets[ProviderType.SolanaOASIS].Single();
    IProviderWallet ethereum = rotated.ProviderWallets[ProviderType.EthereumOASIS].Single();
    Check(DecryptWalletSecret(solana.PrivateKey, next) == solanaKey && DecryptWalletSecret(solana.SecretRecoveryPhrase, next) == phrase
        && DecryptWalletSecret(ethereum.PrivateKey, next) == ethereumKey, "the provider loads the wallets and Core reads them with the new key");

    var (passwordExit, passwords) = await RunToolAsync("--dna", dnaPath, "--key-set", "AvatarPassword", "--execute", "--backup", Path.Combine(directory, "passwords.jsonl"));
    Check(passwordExit == 0 && Count(passwords, "Password", "current", "rotated") == 1 && Count(passwords, "Password", "archive", "rotated") == 1,
        "the AvatarPassword key set rotates the password hash and its archived copy");
    Check(PasswordEncryptionHelper.VerifyPassword(password, (await provider.LoadAvatarAsync(avatar.Id)).Result.Password, next), "the password still verifies with the new key");

    var (rerunExit, rerun) = await RunToolAsync("--dna", dnaPath, "--execute", "--backup", Path.Combine(directory, "wallets-2.jsonl"));
    Check(rerunExit == 0 && (int?)rerun?["recordsWritten"] == 0 && Count(rerun, "PrivateKey", "current", "newKey") == 2, "a second run writes nothing");

    var (rollbackExit, rollback) = await RunToolAsync("--dna", dnaPath, "--rollback", backup);
    Check(rollbackExit == 0 && (string?)rollback?["mode"] == "rollback-dry-run" && Count(rollback, "PrivateKey", "current", "newKey") == 2,
        "rollback dry run finds every rotated wallet secret restorable");

    // A later provider save must accept the rewritten archive (the provider re-verifies its checksums).
    IAvatar again = (await provider.LoadAvatarAsync(avatar.Id)).Result;
    again.PreviousVersionId = again.VersionId;
    again.VersionId = Guid.NewGuid();
    again.Version++;
    again.FirstName = "AfterRotation";
    Check(!(await provider.SaveAvatarAsync(again)).IsError, "the provider saves a new version on top of the rotated archive");
}
catch (Exception cause)
{
    Check(false, "harness stopped: " + cause.GetType().Name);
}
finally
{
    await client.DropDatabaseAsync(database);
    Directory.Delete(directory, recursive: true);
    Console.WriteLine($"Cleaned up the disposable database and {directory}.");
}

Console.WriteLine(failures.Count == 0 ? "KEY ROTATION HARNESS: ALL STEPS PASSED" : $"KEY ROTATION HARNESS: {failures.Count} STEP(S) FAILED");
return failures.Count == 0 ? 0 : 1;

static bool IsLocal(string connection)
{
    if (string.IsNullOrWhiteSpace(connection) || connection.TrimStart().StartsWith("mongodb+srv:", StringComparison.OrdinalIgnoreCase))
        return false;

    try
    {
        return new MongoUrl(connection).Servers.All(server => server.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || (IPAddress.TryParse(server.Host.Trim('[', ']'), out IPAddress? address) && IPAddress.IsLoopback(address)));
    }
    catch (MongoConfigurationException)
    {
        return false;
    }
}

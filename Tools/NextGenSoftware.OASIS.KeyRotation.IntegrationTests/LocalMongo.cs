using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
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

namespace NextGenSoftware.OASIS.KeyRotation.IntegrationTests;

/// <summary>
/// A disposable database on a local MongoDB (the CI service container). The tests fail, not skip, when it is not
/// configured, and refuse any server that is not on this machine: never the shared Atlas cluster.
/// </summary>
internal static class LocalMongo
{
    internal const string Variable = "OASIS_KEY_ROTATION_MONGO";

    internal static string ConnectionString()
    {
        string connection = Environment.GetEnvironmentVariable(Variable)
            ?? throw new InvalidOperationException($"{Variable} must name a local MongoDB (for example mongodb://127.0.0.1:27017).");
        RequireLoopback(connection);
        return connection;
    }

    /// <summary>Throws unless every server in the connection string is a loopback address.</summary>
    internal static void RequireLoopback(string connection)
    {
        var url = new MongoUrl(connection);

        if (connection.TrimStart().StartsWith("mongodb+srv:", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("SRV connection strings are refused: the tests use a local MongoDB only.");

        foreach (MongoServerAddress server in url.Servers)
        {
            bool loopback = server.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                || (IPAddress.TryParse(server.Host.Trim('[', ']'), out IPAddress? address) && IPAddress.IsLoopback(address));

            if (!loopback)
                throw new InvalidOperationException("Only a MongoDB on this machine may be used by these tests.");
        }
    }

    internal static string NewDatabaseName() => "oasis_keyrot_it_" + Guid.NewGuid().ToString("N")[..12];

    internal static async Task DropAsync(string connection, string database)
        => await new MongoClient(connection).DropDatabaseAsync(database);

    internal static IMongoCollection<BsonDocument> Avatars(string connection, string database)
        => new MongoClient(connection).GetDatabase(database).GetCollection<BsonDocument>("Avatar");
}

internal static class Keys
{
    internal static readonly string Old = Convert.ToHexString(RandomNumberGenerator.GetBytes(64));
    internal static readonly string New = Convert.ToHexString(RandomNumberGenerator.GetBytes(64));
    internal static readonly string Quantum = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    internal static EncryptionSettings Settings(string key, bool quantum) => new()
    {
        BCryptEncryptionEnabled = true,
        Rijndael256EncryptionEnabled = true,
        Rijndael256Key = key,
        QuantumEncryptionEnabled = quantum,
        QuantumEncryptionKey = quantum ? Quantum : null
    };

    /// <summary>The Core statements that write wallet secrets (WalletManager / KeyManager).</summary>
    internal static string EncryptWalletSecret(string secret, EncryptionSettings settings)
        => PasswordEncryptionHelper.WrapQuantumLayer(Rijndael.Encrypt(secret, settings.Rijndael256Key, KeySize.Aes256), settings);

    /// <summary>The Core statements that read wallet secrets.</summary>
    internal static string DecryptWalletSecret(string stored, EncryptionSettings settings)
        => Rijndael.Decrypt(PasswordEncryptionHelper.UnwrapQuantumLayer(stored, settings), settings.Rijndael256Key, KeySize.Aes256);

    internal static string RandomWalletKey() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
}

/// <summary>Seeds avatars through the real MongoDBOASIS provider, with version control on so revisions are archived.</summary>
internal sealed class Seeder
{
    private readonly MongoDBOASIS _provider;

    private Seeder(MongoDBOASIS provider) => _provider = provider;

    internal MongoDBOASIS Provider => _provider;

    internal static async Task<Seeder> StartAsync(string connection, string database)
    {
        var provider = new MongoDBOASIS(connection, database)
        {
            OASISDNA = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { Security = new SecuritySettings() } },
            IsVersionControlEnabled = true
        };
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        return new Seeder(provider);
    }

    internal static ProviderWallet Wallet(ProviderType type, string? privateKey, string? phrase) => new()
    {
        Id = Guid.NewGuid(),
        ProviderType = type,
        PrivateKey = privateKey,
        SecretRecoveryPhrase = phrase,
        PublicKey = "public-" + Guid.NewGuid().ToString("N")[..8],
        WalletAddress = "address-" + Guid.NewGuid().ToString("N")[..8]
    };

    internal async Task<IAvatar> SaveAsync(string username, string? password, params ProviderWallet[] wallets)
    {
        var avatar = new Avatar
        {
            Id = Guid.NewGuid(),
            Username = username,
            Email = username + "@example.invalid",
            FirstName = "Key",
            LastName = "Rotation",
            Password = password
        };

        foreach (IGrouping<ProviderType, ProviderWallet> group in wallets.GroupBy(wallet => wallet.ProviderType))
            avatar.ProviderWallets[group.Key] = group.Cast<IProviderWallet>().ToList();

        var saved = await _provider.SaveAvatarAsync(avatar);
        Assert.IsFalse(saved.IsError, saved.Message);
        return saved.Result;
    }

    /// <summary>Saves a new version of the avatar, so the provider archives the previous revision (with its secrets).</summary>
    internal async Task SaveNewVersionAsync(Guid id, string firstName)
    {
        var loaded = await _provider.LoadAvatarAsync(id);
        Assert.IsFalse(loaded.IsError, loaded.Message);
        IAvatar avatar = loaded.Result;
        avatar.PreviousVersionId = avatar.VersionId;
        avatar.VersionId = Guid.NewGuid();
        avatar.Version++;
        avatar.FirstName = firstName;
        var saved = await _provider.SaveAvatarAsync(avatar);
        Assert.IsFalse(saved.IsError, saved.Message);
    }
}

internal static class TestDna
{
    /// <summary>A copy of the committed DNA template naming the disposable database and the key blocks under test.</summary>
    internal static string Write(string directory, string connection, string database, bool quantum)
    {
        JsonNode dna = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TemplateDNA", "OASIS_DNA.json")).TrimStart('﻿'))!;
        JsonNode mongo = dna["OASIS"]!["StorageProviders"]!["MongoDBOASIS"]!;
        mongo["ConnectionString"] = connection;
        mongo["DBName"] = database;

        foreach (string block in new[] { "OASISProviderPrivateKeys", "AvatarPassword" })
        {
            JsonNode section = dna["OASIS"]!["Security"]![block]!;
            section["Rijndael256EncryptionEnabled"] = true;
            section["Rijndael256Key"] = Keys.Old;
            section["QuantumEncryptionEnabled"] = quantum;
            section["QuantumEncryptionKey"] = quantum ? Keys.Quantum : "";
        }

        string path = Path.Combine(directory, "OASIS_DNA.json");
        File.WriteAllText(path, dna.ToJsonString());
        return path;
    }
}

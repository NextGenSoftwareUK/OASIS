using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.HyperDrive;

// The web API declares its own Avatar in an enclosing namespace; these tests save the Core holon.
using Avatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;

/// <summary>Stage 2 of two-way replication, at the store level: accounts reach SQLite, MongoDB is stopped, sessions are
/// issued and ended and a password is changed on SQLite, and when MongoDB returns it takes the sessions and holds the
/// password change.</summary>
[Collection("replica-mongo")]
public sealed class AccountOutageReplicationTests
{
    [Fact]
    [Trait("Category", "Outage")]
    public async Task AccountsAndSessionsSurviveAMainStoreOutage()
    {
        var uri = Environment.GetEnvironmentVariable("OASIS_OUTAGE_MONGO")
            ?? throw new InvalidOperationException("OASIS_OUTAGE_MONGO must name a disposable MongoDB replica set.");
        var container = Environment.GetEnvironmentVariable("OASIS_OUTAGE_MONGO_CONTAINER")
            ?? throw new InvalidOperationException("OASIS_OUTAGE_MONGO_CONTAINER must name the container this test stops.");
        var database = "account_outage_" + Guid.NewGuid().ToString("N");
        var folder = Directory.CreateTempSubdirectory("account-outage-");
        var mongo = new MongoDBOASIS(uri, database);
        var sqlite = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "second.db")};Pooling=False");
        var stopped = false;

        void Docker(string command)
        {
            using var process = Process.Start("docker", command + " " + container);
            process.WaitForExit();
            if (process.ExitCode != 0) throw new InvalidOperationException("docker " + command + " failed.");
        }

        try
        {
            Assert.False((await mongo.ActivateProviderAsync()).IsError);
            Assert.False((await sqlite.ActivateProviderAsync()).IsError);
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(),
                  OASISHyperDriveConfig = new OASISHyperDriveConfig { ReplicateAccountsDurably = true } } };
            var providers = new ProviderManager(null, dna);
            providers.RegisterProvider(mongo);
            providers.RegisterProvider(sqlite);
            var both = new[] { mongo.ProviderType, sqlite.ProviderType };
            providers.IsAutoReplicationEnabled = true;
            Assert.False(providers.SetAndReplaceAutoFailOverListForProviders(both.ToList()).IsError);
            Assert.False(providers.SetAndReplaceAutoReplicationListForProviders(both.ToList()).IsError);

            async Task Deliver()
            {
                var delivered = await AccountReplication.DeliverAsync(providers, dna);
                Assert.False(delivered.IsError, delivered.Message);
            }
            static RefreshToken Token(string value) => new RefreshToken
            { Token = value, Created = DateTime.UtcNow, Expires = DateTime.UtcNow.AddDays(1) };
            static void Follow(IAvatar avatar)
            {
                avatar.PreviousVersionId = avatar.VersionId;
                avatar.VersionId = Guid.NewGuid();
                avatar.Version++;
            }
            async Task<IAvatar> SignUp(string name)
            {
                var avatar = new Avatar
                {
                    Id = Guid.NewGuid(), Username = name, Email = name + "@example.test", FirstName = name, LastName = "Test",
                    Password = "test-hash-" + name, IsActive = true, Version = 1, VersionId = Guid.NewGuid(),
                    CreatedDate = DateTime.UtcNow, RefreshTokens = new List<RefreshToken> { Token(name + "-first") }
                };
                var saved = await mongo.SaveAvatarAsync(avatar);
                Assert.False(saved.IsError, saved.Message);
                return avatar;
            }

            await Deliver();
            var signedIn = await SignUp("sessions");
            var changed = await SignUp("password");
            await Deliver();
            Assert.Equal("test-hash-sessions", (await sqlite.ReadAccountAsync(signedIn.Id)).Result?.Password);
            Assert.Single((await sqlite.ReadAccountAsync(signedIn.Id)).Result.RefreshTokens);

            Docker("stop");
            stopped = true;
            var copy = (await sqlite.ReadAccountAsync(signedIn.Id)).Result;
            Follow(copy);
            copy.RefreshTokens.Single().Revoked = DateTime.UtcNow;
            copy.RefreshTokens.Add(Token("issued-in-the-outage"));
            var written = await sqlite.SaveAvatarAsync(copy);
            Assert.False(written.IsError, written.Message);
            var password = (await sqlite.ReadAccountAsync(changed.Id)).Result;
            Follow(password);
            password.Password = "test-hash-changed-on-the-copy";
            written = await sqlite.SaveAvatarAsync(password);
            Assert.False(written.IsError, written.Message);
            Assert.NotEmpty((await sqlite.ReadAccountChangesAsync(mongo.ProviderType.Value)).Result);

            Docker("start");
            stopped = false;
            var client = new MongoClient(uri);
            for (var attempt = 0; ; attempt++)
            {
                try { await client.GetDatabase(database).ListCollectionNamesAsync(); break; }
                catch when (attempt < 30) { await Task.Delay(2000); }
            }
            await Deliver();
            await Deliver();

            var main = (await mongo.ReadAccountAsync(signedIn.Id)).Result;
            Assert.Contains(main.RefreshTokens, token => token.Token == "issued-in-the-outage" && token.Revoked == null);
            Assert.Contains(main.RefreshTokens, token => token.Token == "sessions-first" && token.Revoked != null);
            Assert.Equal("test-hash-password", (await mongo.ReadAccountAsync(changed.Id)).Result.Password);
            Assert.Contains((await sqlite.ReadAccountChangesAsync(mongo.ProviderType.Value)).Result,
                change => change.RecordId == changed.Id && change.Held);
            Assert.Equal("test-hash-changed-on-the-copy", (await sqlite.ReadAccountAsync(changed.Id)).Result.Password);
        }
        finally
        {
            if (stopped) Docker("start");
            await new MongoClient(uri).DropDatabaseAsync(database);
            sqlite.Dispose();
            folder.Delete(recursive: true);
        }
    }
}

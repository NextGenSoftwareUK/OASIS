using FluentAssertions;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.Utilities;
using RandomNumberGenerator = System.Security.Cryptography.RandomNumberGenerator;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>How avatar passwords are stored and checked, read back from a real SQLite database, new for each test.</summary>
public sealed class PasswordStorageTests
{
    private const string Typed = "correct-horse-battery";

    public static TheoryData<string, bool> Configurations => new()
    {
        { "none", true }, { "none", false }, { "off", true }, { "off", false },
        { "bcrypt", true }, { "bcrypt", false }, { "all", true }, { "all", false }, { "keyless", true }, { "keyless", false }
    };

    [Fact]
    public void ADnaWithoutThePasswordSectionAsksForBCrypt()
    {
        var security = JsonConvert.DeserializeObject<SecuritySettings>("{}")!;

        security.AvatarPassword.BCryptEncryptionEnabled.Should().BeTrue();
        security.AvatarPasswordConfigured.Should().BeFalse();
        var configured = JsonConvert.DeserializeObject<SecuritySettings>("{\"AvatarPassword\":{\"BCryptEncryptionEnabled\":true}}")!;
        configured.AvatarPasswordConfigured.Should().BeTrue();
        PasswordEncryptionHelper.ConfigurationWarning(configured.AvatarPassword).Should().BeNull();
        PasswordEncryptionHelper.ConfigurationWarning(null).Should().NotBeNull();
        PasswordEncryptionHelper.ConfigurationWarning(new EncryptionSettings()).Should().NotBeNull();
    }

    [Theory]
    [MemberData(nameof(Configurations))]
    public Task APasswordIsStoredHashedAndSignsIn(string configuration, bool sync) => WithStoreAsync(configuration, async rig =>
    {
        Guid id = await rig.SaveThroughManagerAsync(Typed, sync);

        string stored = await rig.StoredPasswordAsync(id);
        stored.Should().NotContain(Typed);
        PasswordEncryptionHelper.IsAlreadyHashed(stored).Should().BeTrue();
        stored.StartsWith(configuration switch { "all" => "qpq:", "keyless" => "r256:", _ => "$2" }).Should().BeTrue();

        (await rig.SignInAsync(id, Typed, sync)).IsError.Should().BeFalse();
        (await rig.SignInAsync(id, "not-the-password", sync)).IsError.Should().BeTrue();
        (await rig.SignInAsync(id, stored, sync)).IsError.Should().BeTrue("a stored hash is not a password");
    });

    [Theory]
    [MemberData(nameof(Configurations))]
    public Task AnAccountStoredUnhashedSignsInAndIsThenHashed(string configuration, bool sync) => WithStoreAsync(configuration, async rig =>
    {
        Guid id = await rig.SeedAsync(Typed);

        (await rig.SignInAsync(id, "not-the-password", sync)).IsError.Should().BeTrue();
        (await rig.StoredPasswordAsync(id)).Should().Be(Typed);

        var signedIn = await rig.SignInAsync(id, Typed, sync);

        signedIn.IsError.Should().BeFalse(signedIn.Message);
        string stored = await rig.StoredPasswordAsync(id);
        stored.Should().NotContain(Typed);
        PasswordEncryptionHelper.IsAlreadyHashed(stored).Should().BeTrue();
        (await rig.SignInAsync(id, Typed, sync)).IsError.Should().BeFalse();
    });

    [Theory]
    [InlineData("$2", true)]
    [InlineData("$2", false)]
    [InlineData("r256:", true)]
    [InlineData("r256:", false)]
    [InlineData("qpq:", true)]
    [InlineData("qpq:", false)]
    public Task APasswordThatStartsLikeAStoredValueIsHashed(string prefix, bool sync) => WithStoreAsync("bcrypt", async rig =>
    {
        string password = prefix + "my-own-password";
        Guid id = await rig.SaveThroughManagerAsync(password, sync);

        (await rig.StoredPasswordAsync(id)).Should().NotContain(password);
        var signedIn = await rig.SignInAsync(id, password, sync);
        signedIn.IsError.Should().BeFalse(signedIn.Message);
    });

    [Theory]
    [InlineData("bcrypt cut short", true)]
    [InlineData("bcrypt cut short", false)]
    [InlineData("bcrypt with an extra character", true)]
    [InlineData("bcrypt with an extra character", false)]
    [InlineData("r256 bad base64", true)]
    [InlineData("r256 bad base64", false)]
    [InlineData("qpq bad base64", true)]
    [InlineData("qpq bad base64", false)]
    public Task ADamagedHashIsNotAPasswordAndAResetRepairsTheAccount(string damage, bool sync) => WithStoreAsync("bcrypt", async rig =>
    {
        string hash = PasswordEncryptionHelper.HashPassword(Typed, new EncryptionSettings());
        string damaged = damage switch
        {
            "bcrypt cut short" => hash.Substring(0, 40),
            "bcrypt with an extra character" => hash + "x",
            "r256 bad base64" => "r256:" + new string('A', 60) + "!!",
            _ => "qpq:" + new string('A', 60) + "!!"
        };
        PasswordEncryptionHelper.IsDamagedHash(damaged).Should().BeTrue();
        Guid id = await rig.SeedAsync(damaged);

        (await rig.SignInAsync(id, damaged, sync)).IsError.Should().BeTrue("whoever read the damaged value cannot sign in with it");
        (await rig.SignInAsync(id, Typed, sync)).IsError.Should().BeTrue();

        var loaded = (await rig.Provider.LoadAvatarAsync(id)).Result;
        loaded.FirstName = "saved-again";
        var saved = sync ? rig.Avatars.SaveAvatar(loaded) : await rig.Avatars.SaveAvatarAsync(loaded);
        saved.IsError.Should().BeFalse(saved.Message);
        (await rig.StoredPasswordAsync(id)).Should().Be(damaged, "an ordinary save must not hash a damaged value");

        const string token = "0123456789abcdef0123456789abcdef";
        var waiting = (await rig.Provider.LoadAvatarAsync(id)).Result;
        waiting.ResetToken = PasswordResetTokenHash.Of(token)!;
        waiting.ResetTokenExpires = DateTime.UtcNow.AddHours(1);
        (await rig.Provider.SaveAvatarAsync(waiting)).IsError.Should().BeFalse();

        var reset = sync ? rig.Avatars.ResetPassword(token, "", "a-brand-new-password")
            : await rig.Avatars.ResetPasswordAsync(token, "", "a-brand-new-password");

        reset.IsError.Should().BeFalse(reset.Message);
        (await rig.SignInAsync(id, "a-brand-new-password", sync)).IsError.Should().BeFalse();
    });

    [Fact]
    public void ALayerWithoutItsKeyIsSkippedWithAWarningNamingTheSetting()
    {
        PasswordEncryptionHelper.ConfigurationWarning(new EncryptionSettings { BCryptEncryptionEnabled = true, Rijndael256EncryptionEnabled = true })
            .Should().Contain("Rijndael256Key");
        PasswordEncryptionHelper.ConfigurationWarning(new EncryptionSettings { BCryptEncryptionEnabled = true, QuantumEncryptionEnabled = true, QuantumEncryptionKey = " " })
            .Should().Contain("QuantumEncryptionKey");
        PasswordEncryptionHelper.ConfigurationWarning(new EncryptionSettings { BCryptEncryptionEnabled = true }).Should().BeNull();

        var keyless = new EncryptionSettings { BCryptEncryptionEnabled = true, Rijndael256EncryptionEnabled = true,
            Rijndael256Key = "a-rijndael-key", QuantumEncryptionEnabled = true, QuantumEncryptionKey = "" };
        string stored = PasswordEncryptionHelper.HashPassword(Typed, keyless);

        stored.Should().StartWith("r256:");
        PasswordEncryptionHelper.VerifyPassword(Typed, stored, keyless).Should().BeTrue();
    }

    [Fact]
    public void AValueStoredWithAnExtraLayerStillNeedsThatLayersKey()
    {
        var full = new EncryptionSettings { BCryptEncryptionEnabled = true, Rijndael256EncryptionEnabled = true,
            Rijndael256Key = "a-rijndael-key", QuantumEncryptionEnabled = true, QuantumEncryptionKey = "a-quantum-key" };
        string stored = PasswordEncryptionHelper.HashPassword(Typed, full);
        var quantumKeyGone = new EncryptionSettings { BCryptEncryptionEnabled = true, Rijndael256EncryptionEnabled = true,
            Rijndael256Key = "a-rijndael-key", QuantumEncryptionEnabled = true, QuantumEncryptionKey = "" };

        PasswordEncryptionHelper.VerifyPassword(Typed, stored, full).Should().BeTrue();
        PasswordEncryptionHelper.VerifyPassword(Typed, stored, quantumKeyGone).Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task WithTheLiveSwitchesSignUpSignInChangeResetAndAnOldAccountAllWork(bool sync) => WithStoreAsync("keyless", async rig =>
    {
        const string email = "new@example.test";
        var made = sync ? rig.Avatars.Register("Mr", "New", "Person", email, Typed, "new-person", AvatarType.User, default)
            : await rig.Avatars.RegisterAsync("Mr", "New", "Person", email, Typed, "new-person", AvatarType.User, default);
        made.IsError.Should().BeFalse(made.Message);
        (await rig.StoredPasswordAsync(made.Result.Id)).Should().StartWith("r256:");

        Guid old = await rig.SeedAsync(BCrypt.Net.BCrypt.HashPassword(Typed));
        (await rig.SignInAsync(old, Typed, sync)).IsError.Should().BeFalse();

        var changing = (await rig.Provider.LoadAvatarAsync(old)).Result;
        changing.Password = "a-changed-password";
        var changed = sync ? rig.Avatars.SaveAvatar(changing) : await rig.Avatars.SaveAvatarAsync(changing);
        changed.IsError.Should().BeFalse(changed.Message);
        (await rig.SignInAsync(old, "a-changed-password", sync)).IsError.Should().BeFalse();

        const string token = "0123456789abcdef0123456789abcdef";
        var waiting = (await rig.Provider.LoadAvatarAsync(old)).Result;
        waiting.ResetToken = PasswordResetTokenHash.Of(token)!;
        waiting.ResetTokenExpires = DateTime.UtcNow.AddHours(1);
        (await rig.Provider.SaveAvatarAsync(waiting)).IsError.Should().BeFalse();
        var reset = sync ? rig.Avatars.ResetPassword(token, "a-changed-password", "a-reset-password")
            : await rig.Avatars.ResetPasswordAsync(token, "a-changed-password", "a-reset-password");
        reset.IsError.Should().BeFalse(reset.Message);
        (await rig.SignInAsync(old, "a-reset-password", sync)).IsError.Should().BeFalse();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARowReplicatedUnhashedIsHashedOnSignInAndTheOtherProviderGetsTheHash(bool sync)
    {
        var folder = Directory.CreateTempSubdirectory("oasis-password-replica-");
        SQLLiteDBOASIS? sqlite = null;
        LocalFileOASIS? local = null;
        try
        {
            sqlite = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "avatars.db")};Pooling=False");
            local = new LocalFileOASIS(storageDirectory: Path.Combine(folder.FullName, "files"));
            (await sqlite.ActivateProviderAsync()).IsError.Should().BeFalse();
            (await local.ActivateProviderAsync()).IsError.Should().BeFalse();
            var dna = Dna("bcrypt");
            var runtime = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = true };
            runtime.RegisterProvider(sqlite);
            runtime.RegisterProvider(local);
            runtime.SetAndActivateCurrentStorageProvider(sqlite).IsError.Should().BeFalse();
            var signIn = new[] { new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS) };
            runtime.SetAndReplaceAutoFailOverListForProviders(signIn).IsError.Should().BeFalse();
            runtime.SetAndReplaceAutoFailOverListForProvidersForAvatarLogin(signIn).IsError.Should().BeFalse();
            runtime.SetAndReplaceAutoReplicationListForProviders(new[] { new EnumValue<ProviderType>(ProviderType.LocalFileOASIS) }).IsError.Should().BeFalse();
            var avatars = new AvatarManager(sqlite, dna, runtime);

            var rig = new Rig(sqlite, avatars, Path.Combine(folder.FullName, "avatars.db"));
            Guid id = await rig.SeedAsync(Typed);
            var row = (await sqlite.LoadAvatarAsync(id)).Result;
            (await local.SaveAvatarAsync(row)).IsError.Should().BeFalse();

            var signedIn = await rig.SignInAsync(id, Typed, sync);

            signedIn.IsError.Should().BeFalse(signedIn.Message);
            string hashed = await rig.StoredPasswordAsync(id);
            PasswordEncryptionHelper.IsAlreadyHashed(hashed).Should().BeTrue();
            var replica = await local.LoadAvatarAsync(id);
            replica.IsError.Should().BeFalse(replica.Message);
            replica.Result.Password.Should().Be(hashed);
        }
        finally
        {
            if (local != null) await local.DeActivateProviderAsync();
            (sqlite as IDisposable)?.Dispose();
            folder.Delete(recursive: true);
        }
    }

    /// <summary>The database refuses the write that stores the new hash, once. The next sign-in works.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ASignInWhoseHashSaveFailsAsksToTryAgainAndThenWorks(bool sync) => WithStoreAsync("bcrypt", async rig =>
    {
        Guid id = await rig.SeedAsync(Typed);
        await rig.ExecuteAsync("CREATE TRIGGER refuse_hash BEFORE UPDATE ON Avatar BEGIN SELECT RAISE(ABORT, 'database is full'); END; " +
            "CREATE TRIGGER refuse_hash_insert BEFORE INSERT ON Avatar BEGIN SELECT RAISE(ABORT, 'database is full'); END;");

        var refused = await rig.SignInAsync(id, Typed, sync);

        refused.IsError.Should().BeTrue();
        refused.Result.Should().BeNull();
        refused.Message.Should().Contain("try again");
        (await rig.StoredPasswordAsync(id)).Should().Be(Typed);

        await rig.ExecuteAsync("DROP TRIGGER refuse_hash; DROP TRIGGER refuse_hash_insert;");
        var signedIn = await rig.SignInAsync(id, Typed, sync);

        signedIn.IsError.Should().BeFalse(signedIn.Message);
        PasswordEncryptionHelper.IsAlreadyHashed(await rig.StoredPasswordAsync(id)).Should().BeTrue();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ASignInWhoseSessionSaveFailsHandsOutNoAccount(bool sync) => WithStoreAsync("bcrypt", async rig =>
    {
        Guid id = await rig.SaveThroughManagerAsync(Typed, sync);
        await rig.ExecuteAsync("CREATE TRIGGER refuse_session BEFORE UPDATE ON Avatar BEGIN SELECT RAISE(ABORT, 'database is full'); END; " +
            "CREATE TRIGGER refuse_session_insert BEFORE INSERT ON Avatar BEGIN SELECT RAISE(ABORT, 'database is full'); END;");

        var refused = await rig.SignInAsync(id, Typed, sync);

        refused.IsError.Should().BeTrue();
        refused.Result.Should().BeNull();
    });

    private static OASISDNA Dna(string configuration)
    {
        static string Key() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        return new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                HyperDriveMode = HyperDriveModes.V2,
                StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false, AutoFailOverProvidersForAvatarLogin = "SQLLiteDBOASIS" },
                Email = new EmailSettings { DisableAllEmails = true },
                Security = new SecuritySettings
                {
                    SecretKey = Key() + Key(),
                    AvatarPassword = configuration switch
                    {
                        "none" => null,
                        "off" => new EncryptionSettings(),
                        "bcrypt" => new EncryptionSettings { BCryptEncryptionEnabled = true },
                        "keyless" => new EncryptionSettings { BCryptEncryptionEnabled = true, Rijndael256EncryptionEnabled = true, Rijndael256Key = Key(), QuantumEncryptionEnabled = true, QuantumEncryptionKey = "" },
                        _ => new EncryptionSettings { BCryptEncryptionEnabled = true, Rijndael256EncryptionEnabled = true, Rijndael256Key = Key(), QuantumEncryptionEnabled = true, QuantumEncryptionKey = Key() }
                    }
                }
            } };
    }

    private static async Task WithStoreAsync(string configuration, Func<Rig, Task> verify)
    {
        var folder = Directory.CreateTempSubdirectory("oasis-password-storage-");
        SQLLiteDBOASIS? provider = null;
        try
        {
            provider = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "avatars.db")};Pooling=False");
            var activated = await provider.ActivateProviderAsync();
            activated.IsError.Should().BeFalse(activated.Message);
            var dna = Dna(configuration);
            var runtime = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
            runtime.RegisterProvider(provider);
            runtime.SetAndActivateCurrentStorageProvider(provider).IsError.Should().BeFalse();
            var signInProviders = new[] { new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS) };
            runtime.SetAndReplaceAutoFailOverListForProviders(signInProviders).IsError.Should().BeFalse();
            runtime.SetAndReplaceAutoFailOverListForProvidersForAvatarLogin(signInProviders).IsError.Should().BeFalse();
            await verify(new Rig(provider, new AvatarManager(provider, dna, runtime), Path.Combine(folder.FullName, "avatars.db")));
            await provider.DeActivateProviderAsync();
        }
        finally
        {
            (provider as IDisposable)?.Dispose();
            folder.Delete(recursive: true);
        }
    }

    private sealed record Rig(SQLLiteDBOASIS Provider, AvatarManager Avatars, string Database)
    {
        public async Task ExecuteAsync(string sql)
        {
            await using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Database};Pooling=False");
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync();
        }

        private static Avatar New(string password)
        {
            var id = Guid.NewGuid();
            return new Avatar
            {
                Id = id, Username = "owner-" + id.ToString("N"), Email = id.ToString("N") + "@example.test", IsActive = true, CreatedDate = DateTime.UtcNow,
                Verified = DateTime.UtcNow, Version = 1, VersionId = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(AvatarType.User), Password = password
            };
        }

        /// <summary>Writes straight to the database, as an account saved without hashing is held.</summary>
        public async Task<Guid> SeedAsync(string storedPassword)
        {
            var saved = await Provider.SaveAvatarAsync(New(storedPassword));
            saved.IsError.Should().BeFalse(saved.Message);
            return saved.Result.Id;
        }

        public async Task<Guid> SaveThroughManagerAsync(string password, bool sync)
        {
            Avatar avatar = New(password);
            var saved = sync ? Avatars.SaveAvatar(avatar) : await Avatars.SaveAvatarAsync(avatar);
            saved.IsError.Should().BeFalse(saved.Message);
            return avatar.Id;
        }

        public async Task<string> StoredPasswordAsync(Guid id)
        {
            var stored = await Provider.LoadAvatarAsync(id);
            stored.IsError.Should().BeFalse(stored.Message);
            return stored.Result.Password;
        }

        public async Task<NextGenSoftware.OASIS.Common.OASISResult<IAvatar>> SignInAsync(Guid id, string password, bool sync)
        {
            string email = id.ToString("N") + "@example.test";
            return sync ? Avatars.Authenticate(email, password, "127.0.0.1") : await Avatars.AuthenticateAsync(email, password, "127.0.0.1");
        }
    }
}

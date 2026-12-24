using FluentAssertions;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using BootLoader = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;

namespace NextGenSoftware.OASIS.OASISBootLoader.IntegrationTests;

/// <summary>Boots the OASIS twice on one SQLite database that starts empty. The boot loader is process-wide, so this is
/// the only test in the project that boots it.</summary>
public sealed class FirstBootTests
{
    [Fact]
    public async Task AnEmptyDatabaseGetsOneSystemAccountAndASecondBootKeepsIt()
    {
        var folder = Directory.CreateTempSubdirectory("oasis-first-boot-");
        try
        {
            var dna = JsonConvert.DeserializeObject<OASISDNA>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "DefaultDNA.json")))!;
            string connection = $"Data Source={Path.Combine(folder.FullName, "oasis.db")};Pooling=False";
            var storage = dna.OASIS.StorageProviders;
            storage.OASISProviderBootType = "Warm";
            storage.SQLLiteDBOASIS.ConnectionString = connection;
            storage.AutoFailOverProviders = storage.AutoLoadBalanceProviders = "SQLLiteDBOASIS";
            storage.AutoFailOverProvidersForAvatarLogin = storage.AutoFailOverProvidersForCheckIfEmailAlreadyInUse = "SQLLiteDBOASIS";
            storage.AutoFailOverProvidersForCheckIfUsernameAlreadyInUse = storage.AutoFailOverProvidersForCheckIfOASISSystemAccountExists = "SQLLiteDBOASIS";
            storage.AutoFailOverLocalProviders = "SQLLiteDBOASIS";
            storage.AutoReplicationProviders = "";
            storage.AutoReplicationEnabled = false;
            dna.OASIS.Email.DisableAllEmails = true;
            // The live switches: a layer is on without its key, which must not stop the server starting.
            var password = dna.OASIS.Security.AvatarPassword;
            password.BCryptEncryptionEnabled = password.Rijndael256EncryptionEnabled = password.QuantumEncryptionEnabled = true;
            password.Rijndael256Key = "first-boot-rijndael-key";
            password.QuantumEncryptionKey = "";
            BootLoader.OASISDNAPath = Path.Combine(folder.FullName, "OASIS_DNA.json");

            var first = await BootLoader.BootOASISAsync(dna);
            first.IsError.Should().BeFalse(first.Message);
            string systemAccountId = dna.OASIS.OASISSystemAccountId;
            systemAccountId.Should().NotBeNullOrEmpty();
            string storedPassword = await OnlyAvatarsPasswordAsync(connection, systemAccountId);
            PasswordEncryptionHelper.IsAlreadyHashed(storedPassword).Should().BeTrue();

            await BootLoader.ShutdownOASISAsync();
            var second = await BootLoader.BootOASISAsync(dna);

            second.IsError.Should().BeFalse(second.Message);
            dna.OASIS.OASISSystemAccountId.Should().Be(systemAccountId);
            (await OnlyAvatarsPasswordAsync(connection, systemAccountId)).Should().Be(storedPassword);
            await BootLoader.ShutdownOASISAsync();
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { folder.Delete(recursive: true); } catch (IOException) { }
        }
    }

    private static async Task<string> OnlyAvatarsPasswordAsync(string connection, string expectedId)
    {
        var reader = new SQLLiteDBOASIS(connection);
        (await reader.ActivateProviderAsync()).IsError.Should().BeFalse();
        var all = await reader.LoadAllAvatarsAsync();
        all.IsError.Should().BeFalse(all.Message);
        var account = all.Result.Should().ContainSingle().Subject;
        account.Id.ToString().Should().Be(expectedId);
        account.AvatarType.Value.Should().Be(AvatarType.System);
        await reader.DeActivateProviderAsync();
        return account.Password;
    }
}

using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Native.EndPoint;

namespace NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.IntegrationTests;

/// <summary>Boots the native endpoint with only the local file provider configured and stores a holon through it.</summary>
[TestClass]
public class BootAndStoreIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task The_booted_endpoint_saves_and_loads_a_holon_in_the_local_file_provider()
    {
        var directory = Directory.CreateTempSubdirectory("oasis-native-it-");
        try
        {
            var dna = new OASISDNA();
            dna.OASIS.Logging = new LoggingSettings { LoggingFramework = "Default", LogPath = directory.FullName, LogFileName = "oasis.log" };
            dna.OASIS.ErrorHandling = new ErrorHandlingSettings();
            dna.OASIS.Security = new SecuritySettings { SecretKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48)) };
            dna.OASIS.Email = new EmailSettings();
            dna.OASIS.OASISHyperDriveConfig = new OASISHyperDriveConfig();
            dna.OASIS.StorageProviders = new StorageProviderSettings
            {
                AutoFailOverProviders = "LocalFileOASIS",
                AutoLoadBalanceProviders = "LocalFileOASIS",
                AutoReplicationProviders = "LocalFileOASIS",
                OASISProviderBootType = "Hot",
                LocalFileOASIS = new LocalFileOASISSettings
                {
                    StorageDirectory = directory.FullName, FilePath = Path.Combine(directory.FullName, "wallets.json")
                }
            };

            var api = new OASISAPI();
            var booted = await api.BootOASISAsync(dna, startApolloServer: false);
            Assert.IsFalse(booted.IsError, booted.Message);

            var holon = new Holon { Id = Guid.NewGuid(), Name = "native endpoint" };
            var saved = await api.Data.SaveHolonAsync(holon);
            Assert.IsFalse(saved.IsError, saved.Message);
            var loaded = await api.Data.LoadHolonAsync(holon.Id);
            Assert.IsFalse(loaded.IsError, loaded.Message);
            Assert.AreEqual("native endpoint", loaded.Result.Name);
            Assert.IsTrue(Directory.EnumerateFiles(directory.FullName, "*", SearchOption.AllDirectories).Any());
        }
        finally
        {
            await OASISAPI.ShutdownOASISAsync();
            directory.Delete(true);
        }
    }
}

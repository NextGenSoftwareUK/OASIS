using System.IO;
using System;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;
using FluentAssertions;

namespace NextGenSoftware.OASIS.API.DNA.UnitTests
{
    public class DNATests
    {
        private const string OldStores = "\"StorageProviders\":{\"AutoFailOverEnabled\":true,\"AutoFailOverProviders\":\"MongoDBOASIS, LocalFileOASIS, SQLLiteDBOASIS\"," +
            "\"AutoLoadBalanceEnabled\":true,\"AutoLoadBalanceProviders\":\"MongoDBOASIS\",\"AutoReplicationEnabled\":true,\"AutoReplicationProviders\":\"SQLLiteDBOASIS\"}";

        private static OASISDNA Load(string oasis)
        {
            var path = Path.Combine(Path.GetTempPath(), $"oasis-dna-{Guid.NewGuid():N}.json");
            try
            {
                File.WriteAllText(path, "{\"OASIS\":{" + oasis + "}}");
                var result = OASISDNAManager.LoadDNA(path);
                result.IsError.Should().BeFalse(result.Message);
                return result.Result!;
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [Theory]
        [InlineData("")]
        [InlineData("\"HyperDriveMode\":\"\",")]
        [InlineData("\"OASISHyperDriveConfig\":{\"IsEnabled\":true,\"AutoFailoverProviders\":[]},")]
        public void FileWithoutAHyperDriveModeKeepsItsStores(string extra)
        {
            var oasis = Load(extra + OldStores).OASIS;

            oasis.HyperDriveMode.Should().Be(HyperDriveModes.V2);
            oasis.OASISHyperDriveConfig.AutoFailoverProviders.Should().Equal("MongoDBOASIS", "LocalFileOASIS", "SQLLiteDBOASIS");
            oasis.OASISHyperDriveConfig.AutoFailoverEnabled.Should().BeTrue();
            oasis.OASISHyperDriveConfig.LoadBalancingProviders.Should().Equal("MongoDBOASIS");
            oasis.OASISHyperDriveConfig.AutoReplicationProviders.Should().Equal("SQLLiteDBOASIS");
            oasis.OASISHyperDriveConfig.AutoReplicationEnabled.Should().BeTrue();
            foreach (var store in oasis.OASISHyperDriveConfig.AutoFailoverProviders)
                oasis.StorageProviders.AutoFailOverProvidersForAvatarLogin.Should().Contain(store);
        }

        [Theory]
        [InlineData("MongoDBOASIS, ArbitrumOASIS, LocalFileOASIS, SQLLiteDBOASIS, Neo4jOASIS, IPFSOASIS, PinataOASIS, HoloOASIS, SolanaOASIS, TelosOASIS, EOSIOOASIS, EthereumOASIS, ThreeFoldOASIS",
            "MongoDBOASIS", "MongoDBOASIS, LocalFileOASIS, SQLLiteDBOASIS")]
        [InlineData("Neo4jOASIS, ArbitrumOASIS, SQLLiteDBOASIS", "MongoDBOASIS", "Neo4jOASIS, SQLLiteDBOASIS, MongoDBOASIS")]
        [InlineData("MongoDBOASIS, Neo4jOASIS, IPFSOASIS", "MongoDBOASIS", "MongoDBOASIS")]
        public void UpgradedSignInListNamesOnlyDatabaseStores(string failover, string signIn, string expected)
        {
            var oasis = Load($"\"StorageProviders\":{{\"AutoFailOverEnabled\":true,\"AutoFailOverProviders\":\"{failover}\"," +
                $"\"AutoFailOverProvidersForAvatarLogin\":\"{signIn}\"}}").OASIS;

            oasis.StorageProviders.AutoFailOverProvidersForAvatarLogin.Should().Be(expected);
        }

        [Theory]
        [InlineData("")]
        [InlineData(",\"SubscriptionConfig\":{\"PlanType\":\"Free\"}")]
        public void UpgradedFileHasNoPlanLimit(string subscription)
        {
            Load(OldStores + subscription).OASIS.SubscriptionConfig?.PlanType.Should().BeNullOrEmpty();
        }

        [Fact]
        public void FileThatNamesAModeKeepsItsPlan()
        {
            var oasis = Load("\"HyperDriveMode\":\"OASISHyperDrive2\",\"SubscriptionConfig\":{\"PlanType\":\"Free\"}," + OldStores).OASIS;

            oasis.SubscriptionConfig.PlanType.Should().Be("Free");
        }

        [Theory]
        [InlineData(HyperDriveModes.Legacy)]
        [InlineData(HyperDriveModes.V2)]
        public void FileThatNamesAHyperDriveModeKeepsItsOwnV2Lists(string mode)
        {
            var config = Load($"\"HyperDriveMode\":\"{mode}\"," + OldStores).OASIS.OASISHyperDriveConfig;

            config?.AutoFailoverProviders.Should().NotContain("MongoDBOASIS");
        }

        [Theory]
        [InlineData("{}", false)]
        [InlineData("{\"IsVersionControlEnabled\":false}", false)]
        [InlineData("{\"IsVersionControlEnabled\":true}", true)]
        public void CosmosHistorySettingDeserializesWithoutChangingDefault(string json, bool expected)
        {
            var settings = Newtonsoft.Json.JsonConvert.DeserializeObject<AzureOASISProviderSettings>(json);
            settings.Should().NotBeNull();
            settings!.IsVersionControlEnabled.Should().Be(expected);
        }

        [Fact]
        public void OASISDNA_DefaultConstructor_ShouldInitializeCorrectly()
        {
            // Act
            var dna = new OASISDNA();

            // Assert
            dna.Should().NotBeNull();
            dna.OASIS.Should().NotBeNull("a default DNA object must be safe for configuration consumers");
        }

        [Fact]
        public void OASISDNA_WithOASISProperty_ShouldSetPropertyCorrectly()
        {
            // Arrange
            var expectedOASIS = new OASIS();

            // Act
            var dna = new OASISDNA
            {
                OASIS = expectedOASIS
            };

            // Assert
            dna.OASIS.Should().Be(expectedOASIS);
        }

        [Fact]
        public void OASISDNA_ShouldHaveOASISProperty()
        {
            // Act
            var dna = new OASISDNA();
            var prop = typeof(OASISDNA).GetProperty("OASIS");

            // Assert
            prop.Should().NotBeNull();
            prop!.GetValue(dna).Should().Be(dna.OASIS);
        }

        [Fact]
        public void OASIS_DefaultConstructor_ShouldInitializeCorrectly()
        {
            // Act
            var oasis = new OASIS();

            // Assert
            oasis.Should().NotBeNull();
        }

        [Fact]
        public void HyperDriveOfflineSync_ShouldBeEnabledByDefault()
        {
            new NextGenSoftware.OASIS.API.Core.Configuration.OASISHyperDriveConfig()
                .OfflineSyncEnabled.Should().BeTrue();
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void LoadDNA_ShouldHonorExplicitOfflineSyncSetting(bool enabled)
        {
            var path = Path.Combine(Path.GetTempPath(), $"oasis-dna-{Guid.NewGuid():N}.json");
            try
            {
                File.WriteAllText(path,
                    $"{{\"OASIS\":{{\"OASISHyperDriveConfig\":{{\"OfflineSyncEnabled\":{enabled.ToString().ToLowerInvariant()}}}}}}}");

                var result = OASISDNAManager.LoadDNA(path);

                result.IsError.Should().BeFalse(result.Message);
                result.Result!.OASIS.OASISHyperDriveConfig.OfflineSyncEnabled.Should().Be(enabled);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [Fact]
        public void LoadDNA_ShouldRejectUnknownHyperDriveMode()
        {
            var path = Path.Combine(Path.GetTempPath(), $"oasis-dna-{Guid.NewGuid():N}.json");
            try
            {
                File.WriteAllText(path, "{\"OASIS\":{\"HyperDriveMode\":\"TypoMode\"}}");

                var result = OASISDNAManager.LoadDNA(path);

                result.IsError.Should().BeTrue();
                result.Message.Should().Contain("Unsupported HyperDriveMode");
                OASISDNAManager.OASISDNA.Should().BeNull();
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [Theory]
        [InlineData(HyperDriveModes.Legacy)]
        [InlineData(HyperDriveModes.V2)]
        public void LoadDNA_ShouldAcceptDocumentedHyperDriveModes(string mode)
        {
            var path = Path.Combine(Path.GetTempPath(), $"oasis-dna-{Guid.NewGuid():N}.json");
            try
            {
                File.WriteAllText(path, $"{{\"OASIS\":{{\"HyperDriveMode\":\"{mode}\"}}}}");

                var result = OASISDNAManager.LoadDNA(path);

                result.IsError.Should().BeFalse(result.Message);
                result.Result!.OASIS.HyperDriveMode.Should().Be(mode);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        // WEB4's JwtMiddleware accepts only session-bound tokens, and AvatarManager issues and validates those only in
        // HyperDrive V2 (LoadAvatarForAccessSessionAsync returns ACCESS_SESSION_MODE_UNSUPPORTED otherwise). If the default
        // mode ever goes back to Legacy, an install with the shipped DNA cannot sign in (staging had this from 23 Nov 2026).
        [Fact]
        public void DefaultHyperDriveMode_IsV2_SoSessionBoundSignInWorks()
        {
            new OASIS().HyperDriveMode.Should().Be(HyperDriveModes.V2);

            var path = Path.Combine(Path.GetTempPath(), $"oasis-dna-{Guid.NewGuid():N}.json");
            try
            {
                File.WriteAllText(path, "{\"OASIS\":{\"HyperDriveMode\":\"\"}}");
                var result = OASISDNAManager.LoadDNA(path);
                result.IsError.Should().BeFalse(result.Message);
                result.Result!.OASIS.HyperDriveMode.Should().Be(HyperDriveModes.V2);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }

            var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "NextGenSoftware.OASIS.API.DNA", "Default", "OASIS_DNA.json")))
                directory = directory.Parent;
            directory.Should().NotBeNull("the default DNA file must be reachable from the test output");
            var shipped = Newtonsoft.Json.JsonConvert.DeserializeObject<OASISDNA>(
                File.ReadAllText(Path.Combine(directory!.FullName, "NextGenSoftware.OASIS.API.DNA", "Default", "OASIS_DNA.json")));
            shipped!.OASIS.HyperDriveMode.Should().Be(HyperDriveModes.V2);
        }

        [Fact]
        public void LoadDNA_ShouldRejectCapabilityRegistryQuorumLargerThanRegistrySet()
        {
            var path = Path.Combine(Path.GetTempPath(), $"oasis-dna-{Guid.NewGuid():N}.json");
            try
            {
                File.WriteAllText(path, "{\"OASIS\":{\"ONET\":{\"CapabilityRegistryNodeIds\":[\"registry-a\"],\"CapabilityRegistryQuorum\":2}}}");
                var result = OASISDNAManager.LoadDNA(path);
                result.IsError.Should().BeTrue();
                result.Message.Should().Contain("CapabilityRegistryQuorum");
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }

        [Fact]
        public void LoadDNA_ShouldRejectLocalNodeInPeerCapabilityRegistrySet()
        {
            var path = Path.Combine(Path.GetTempPath(), $"oasis-dna-{Guid.NewGuid():N}.json");
            try
            {
                File.WriteAllText(path,
                    "{\"OASIS\":{\"ONET\":{\"NodeId\":\"local-node\",\"CapabilityRegistryNodeIds\":[\"peer-a\",\"local-node\"],\"CapabilityRegistryQuorum\":2}}}");

                var result = OASISDNAManager.LoadDNA(path);

                result.IsError.Should().BeTrue();
                result.Message.Should().Contain("own NodeId");
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }
    }
}

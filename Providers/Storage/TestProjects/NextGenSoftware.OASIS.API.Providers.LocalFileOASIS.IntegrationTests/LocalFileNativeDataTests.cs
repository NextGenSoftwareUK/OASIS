using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.LocalFileOASIS.IntegrationTests;

[TestClass]
public class LocalFileNativeDataTests
{
    [TestMethod]
    public async Task DiscoversPagesAndQueriesAnApplicationJsonFileWithoutChangingIt()
    {
        const string json = """
            [
              {"id":"a","name":"Tea","stock":2,"extra":{"organic":true}},
              {"id":"b","name":"Coffee","stock":4},
              {"id":"c","name":"Coffee","stock":8}
            ]
            """;
        var directory = Directory.CreateTempSubdirectory("oasis-localfile-native-");
        try
        {
            var file = Path.Combine(directory.FullName, "inventory.json");
            await File.WriteAllTextAsync(file, json);
            var original = await File.ReadAllBytesAsync(file);
            var connection = new NativeConnection
            {
                ["fileName"] = Path.GetFileName(file),
                ["fileBase64"] = Convert.ToBase64String(original)
            };
            var provider = new LocalFileOASIS(storageDirectory: directory.FullName);

            var sources = await provider.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(sources.IsError, sources.Message);
            var source = sources.Result.Single();
            Assert.AreEqual("inventory.json", source.Name);
            Assert.AreEqual(3L, source.EstimatedRecordCount);

            var first = await provider.ReadNativeRecordsAsync(source.Name, null, 1, connection);
            Assert.IsFalse(first.IsError, first.Message);
            var tea = first.Result.Records.Single();
            Assert.AreEqual("a", tea.NativeKey);
            Assert.AreEqual("{\"organic\":true}", tea.Fields["extra"]);
            Assert.IsNotNull(first.Result.ContinuationToken);

            var remaining = await provider.ReadNativeRecordsAsync(source.Name, first.Result.ContinuationToken, 2, connection);
            Assert.IsFalse(remaining.IsError, remaining.Message);
            CollectionAssert.AreEqual(new[] { "b", "c" }, remaining.Result.Records.Select(record => record.NativeKey).ToArray());
            Assert.IsNull(remaining.Result.ContinuationToken);

            var query = await provider.QueryNativeRecordsAsync(source.Name, "name", "Coffee", new[] { "stock" }, 1, connection);
            Assert.IsFalse(query.IsError, query.Message);
            var row = query.Result.Single();
            Assert.AreEqual("b", row.NativeKey);
            Assert.AreEqual(4L, row.Fields.Single().Value);
            CollectionAssert.AreEqual(original, await File.ReadAllBytesAsync(file));
            Assert.AreEqual(1, directory.EnumerateFileSystemInfos().Count());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public async Task RefusesDuplicateNativeIdentityAndServerPaths()
    {
        var provider = new LocalFileOASIS();
        var connection = new NativeConnection
        {
            ["fileName"] = "inventory.json",
            ["fileBase64"] = Convert.ToBase64String("""[{"id":"a"},{"id":"a"}]"""u8)
        };
        var duplicate = await provider.ListNativeDataSourcesAsync(connection);
        Assert.IsTrue(duplicate.IsError);
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", duplicate.ErrorCode);
        connection["fileName"] = "../inventory.json";
        var path = await provider.ListNativeDataSourcesAsync(connection);
        Assert.IsTrue(path.IsError);
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", path.ErrorCode);
    }

    [TestMethod]
    public async Task ImportCreatesAndUpdatesTheSameOwnedHolon()
    {
        var root = Directory.CreateTempSubdirectory("oasis-localfile-holon-import-");
        var provider = new LocalFileOASIS(storageDirectory: Path.Combine(root.FullName, "holons"));
        const string fileName = "items.json";
        var avatar = Guid.NewGuid();
        try
        {
            var activated = await provider.ActivateProviderAsync();
            Assert.IsFalse(activated.IsError, activated.Message);

            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                HyperDriveMode = HyperDriveModes.V2,
                StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false }
            } };
            dna.OASIS.SubscriptionConfig.PlanType = "Gold";
            var registry = new ProviderManager(null, dna)
            {
                IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false
            };
            registry.RegisterProvider(provider);
            var manager = new HolonManager(provider, dna, registry);
            var importer = new NativeDataImportManager(manager);

            var sourceFile = Path.Combine(root.FullName, fileName);
            async Task<NativeConnection> UploadAsync(string json)
            {
                await File.WriteAllTextAsync(sourceFile, json);
                return new NativeConnection
                {
                    ["fileName"] = fileName,
                    ["fileBase64"] = Convert.ToBase64String(await File.ReadAllBytesAsync(sourceFile))
                };
            }
            var connection = await UploadAsync("""[{"id":"b","name":"Coffee","stock":4}]""");

            async Task<NativeDataImportReport> ImportAsync(NativeConnection source)
            {
                var result = await importer.ImportSourceAsync(provider, fileName, avatar,
                    NativeDataMapping.ForSource(fileName), pageSize: 1, maximumRecords: 10, connection: source);
                Assert.IsFalse(result.IsError, result.Message);
                Assert.AreEqual(0, result.Result.RecordsFailed);
                return result.Result;
            }

            Assert.AreEqual(1, (await ImportAsync(connection)).HolonsCreated);
            Assert.AreEqual(1, (await ImportAsync(connection)).HolonsUnchanged);
            var updated = await UploadAsync("""[{"id":"b","name":"Roasted Coffee","stock":8}]""");
            Assert.AreEqual(1, (await ImportAsync(updated)).HolonsUpdated);
            var stableId = NativeRecordHolonMapper.StableHolonId(avatar, ProviderType.LocalFileOASIS, fileName, "b",
                provider.DescribeNativeConnection(updated));
            var saved = await manager.LoadHolonAsync(stableId, providerType: ProviderType.LocalFileOASIS);
            Assert.IsFalse(saved.IsError, saved.Message);
            Assert.AreEqual(stableId, saved.Result.Id);
            Assert.AreEqual(avatar, saved.Result.CreatedByAvatarId);
            Assert.AreEqual("Roasted Coffee", saved.Result.Name);
            Assert.AreEqual("b", saved.Result.MetaData[NativeRecordHolonMapper.KeyMetaDataKey]);
            Assert.AreEqual(8L, Convert.ToInt64(saved.Result.MetaData["stock"]));
        }
        finally
        {
            try
            {
                var stopped = await provider.DeActivateProviderAsync();
                Assert.IsFalse(stopped.IsError, stopped.Message);
            }
            finally
            {
                root.Delete(recursive: true);
            }
        }
    }
}

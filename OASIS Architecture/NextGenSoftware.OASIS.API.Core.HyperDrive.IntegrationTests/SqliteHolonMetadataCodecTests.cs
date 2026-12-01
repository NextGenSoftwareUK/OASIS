using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

public sealed class SqliteHolonMetadataCodecTests
{
    [Fact]
    public async Task CanonicalHolonMetadataSurvivesProviderRestart()
    {
        var directory = Directory.CreateTempSubdirectory("oasis-sqlite-metadata-");
        try
        {
            var connection = $"Data Source={Path.Combine(directory.FullName, "metadata.db")};Pooling=False";
            var id = Guid.NewGuid();
            using (var writer = new SQLLiteDBOASIS(connection))
            {
                var activated = await writer.ActivateProviderAsync();
                Assert.False(activated.IsError, activated.Message);
                var saved = await writer.SaveHolonAsync(new Holon
                {
                    Id = id,
                    Name = "Canonical metadata",
                    MetaData = new Dictionary<string, object>
                    {
                        ["total"] = 9007199254740993L,
                        ["timestamp"] = 202603011200000000000m * 10000m + 360m,
                        ["label"] = "Our World",
                        ["history"] = new List<Dictionary<string, object>>
                        {
                            new() { ["amount"] = 100L, ["first"] = true }
                        }
                    }
                }, saveChildren: false);
                Assert.True(saved.IsSaved && !saved.IsError, saved.Message);
            }

            using var reader = new SQLLiteDBOASIS(connection);
            var ready = await reader.ActivateProviderAsync();
            Assert.False(ready.IsError, ready.Message);
            var loaded = await reader.LoadHolonAsync(id, loadChildren: false);
            Assert.False(loaded.IsError, loaded.Message);
            var metadata = loaded.Result.MetaData;
            Assert.Equal(9007199254740993L, Assert.IsType<long>(metadata["total"]));
            Assert.Equal("Our World", Assert.IsType<string>(metadata["label"]));
            Assert.Equal(202603011200000000000m * 10000m + 360m, Assert.IsType<decimal>(metadata["timestamp"]));
            var row = Assert.Single(Assert.IsType<List<Dictionary<string, object>>>(metadata["history"]));
            Assert.Equal(100L, Assert.IsType<long>(row["amount"]));
            Assert.True(Assert.IsType<bool>(row["first"]));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}

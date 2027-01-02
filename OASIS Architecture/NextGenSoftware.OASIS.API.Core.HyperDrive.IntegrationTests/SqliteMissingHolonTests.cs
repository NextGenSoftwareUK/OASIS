using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

public sealed class SqliteMissingHolonTests
{
    [Fact]
    public async Task EveryLoadReportsAMissingHolonAsRecordNotFound()
    {
        var directory = Directory.CreateTempSubdirectory("oasis-missing-holon-");
        try
        {
            using var provider = new SQLLiteDBOASIS($"Data Source={Path.Combine(directory.FullName, "missing.db")};Pooling=False");
            var activation = await provider.ActivateProviderAsync();
            Assert.False(activation.IsError, activation.Message);

            var id = Guid.NewGuid();
            var key = "missing-" + Guid.NewGuid().ToString("N");
            foreach (var result in new[] { provider.LoadHolon(id), await provider.LoadHolonAsync(id),
                         provider.LoadHolon(key), await provider.LoadHolonAsync(key) })
            {
                Assert.True(result.IsError, result.Message);
                Assert.Equal(OASISResultErrorCodes.RecordNotFound, result.ErrorCode);
                Assert.Null(result.Result);
                Assert.Null(result.Exception);
                Assert.False(result.IsLoaded);
            }
        }
        finally { directory.Delete(recursive: true); }
    }
}

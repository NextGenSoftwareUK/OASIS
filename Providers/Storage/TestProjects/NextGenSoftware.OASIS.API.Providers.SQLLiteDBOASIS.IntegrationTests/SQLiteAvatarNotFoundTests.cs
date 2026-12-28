using FluentAssertions;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.IntegrationTests;

/// <summary>Sign-in relies on this code to answer an unknown account like a wrong password.</summary>
public class SQLiteAvatarNotFoundTests
{
    [Fact]
    public async Task UnknownAvatar_IsReportedAsRecordNotFound()
    {
        var database = Path.Combine(Path.GetTempPath(), "oasis-not-found-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            using var provider = new SQLLiteDBOASIS($"Data Source={database};Pooling=False");
            (await provider.ActivateProviderAsync()).IsError.Should().BeFalse();

            var unknown = "nobody-" + Guid.NewGuid().ToString("N");

            foreach (var result in new[]
            {
                await provider.LoadAvatarByUsernameAsync(unknown),
                provider.LoadAvatarByUsername(unknown),
                await provider.LoadAvatarByEmailAsync(unknown + "@example.invalid"),
                provider.LoadAvatarByEmail(unknown + "@example.invalid")
            })
            {
                result.Result.Should().BeNull(result.Message);
                result.ErrorCode.Should().Be(OASISResultErrorCodes.RecordNotFound, result.Message);
            }
        }
        finally
        {
            File.Delete(database);
        }
    }
}

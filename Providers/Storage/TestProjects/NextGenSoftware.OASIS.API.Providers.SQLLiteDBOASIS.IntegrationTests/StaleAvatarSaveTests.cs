using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.IntegrationTests;

public partial class SQLLiteDBOASISIntegrationTests
{
    private static IAvatar Successor(IAvatar loaded, string firstName)
    {
        loaded.PreviousVersionId = loaded.VersionId;
        loaded.VersionId = Guid.NewGuid();
        loaded.Version++;
        loaded.FirstName = firstName;
        return loaded;
    }

    private async Task<SQLLiteDBOASIS> ActivatedProvider()
    {
        var provider = new SQLLiteDBOASIS(TestConnectionString);
        (await provider.ActivateProviderAsync()).IsError.Should().BeFalse();
        return provider;
    }

    // Two requests each load the account, then each saves the revision that follows the one it loaded.
    [Fact]
    public async Task ASaveMadeFromAnOlderRevisionIsRefusedAndKeepsTheNewerAccount()
    {
        using var first = await ActivatedProvider();
        using var second = await ActivatedProvider();
        var created = new Avatar
        {
            Id = Guid.NewGuid(), Username = "stale", Email = "stale@example.invalid",
            FirstName = "Name", LastName = "Stale", Password = "hashed"
        };
        created.CreatedDate = DateTime.UtcNow.AddDays(-1);
        created.VersionId = Guid.NewGuid();
        created.Version = 1;
        (await first.SaveAvatarAsync(created)).IsError.Should().BeFalse();

        var loadedByFirst = (await first.LoadAvatarAsync(created.Id)).Result;
        var loadedBySecond = (await second.LoadAvatarAsync(created.Id)).Result;

        (await first.SaveAvatarAsync(Successor(loadedByFirst, "First"))).IsError.Should().BeFalse();
        var refused = await second.SaveAvatarAsync(Successor(loadedBySecond, "Second"));

        refused.IsError.Should().BeTrue();
        refused.ErrorCode.Should().Be(StorageLifecycleConflictException.ErrorCode);
        (await first.LoadAvatarAsync(created.Id)).Result.FirstName.Should().Be("First");

        // Loading again and saving the next revision works.
        var reloaded = (await second.LoadAvatarAsync(created.Id)).Result;
        (await second.SaveAvatarAsync(Successor(reloaded, "Second"))).IsError.Should().BeFalse();
        (await first.LoadAvatarAsync(created.Id)).Result.FirstName.Should().Be("Second");
    }
}

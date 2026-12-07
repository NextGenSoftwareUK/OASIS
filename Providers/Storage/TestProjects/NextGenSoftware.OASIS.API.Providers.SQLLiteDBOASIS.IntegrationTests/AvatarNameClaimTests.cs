using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.IntegrationTests;

public partial class SQLLiteDBOASISIntegrationTests
{
    private static OASISDNA NameClaimDna(bool unique) => new()
    {
        OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { Security = new SecuritySettings { UniqueAvatarNames = unique } }
    };

    private async Task<SQLLiteDBOASIS> NameClaimProvider(bool unique)
    {
        var provider = new SQLLiteDBOASIS(TestConnectionString) { OASISDNA = NameClaimDna(unique) };
        (await provider.ActivateProviderAsync()).IsError.Should().BeFalse();
        return provider;
    }

    private static Avatar Named(string username, string email)
    {
        var id = Guid.NewGuid();
        return new Avatar { Id = id, Username = username, Email = email, FirstName = "Name", LastName = "Claim", Password = "hashed" };
    }

    // Each writer has its own provider and connection, as separate processes would. Names differ only in letter case,
    // which the older unique indexes on Avatar do not catch.
    [Theory]
    [InlineData("username")]
    [InlineData("email")]
    public async Task ParallelSignUpsWithOneNameCreateExactlyOneAvatar(string shared)
    {
        const int writers = 12;
        var providers = new List<SQLLiteDBOASIS>();
        for (var i = 0; i < writers; i++) providers.Add(await NameClaimProvider(true));

        for (var round = 0; round < 5; round++)
        {
            var name = $"claim{shared}{round}";
            var answers = await Task.WhenAll(providers.Select((provider, i) => Task.Run(() =>
            {
                var variant = i % 2 == 0 ? name : name.ToUpperInvariant();
                return provider.SaveAvatarAsync(shared == "username"
                    ? Named(variant, $"{name}.{i}@example.invalid")
                    : Named($"{name}.{i}", variant + "@example.invalid"));
            })));

            answers.Count(a => !a.IsError).Should().Be(1, string.Join(" | ", answers.Select(a => a.Message).Distinct()));
            answers.Where(a => a.IsError).Should().OnlyContain(a => a.ErrorCode == OASISResultErrorCodes.AvatarNameTaken
                && a.Result == null && a.Message.Contains("already in use"));
        }

        providers.ForEach(p => p.Dispose());
    }

    [Fact]
    public async Task ARenameCannotTakeAClaimedNameAndReleasesTheOldOne()
    {
        using var provider = await NameClaimProvider(true);
        var first = Named("holder", "holder@example.invalid");
        var second = Named("other", "other@example.invalid");
        (await provider.SaveAvatarAsync(first)).IsError.Should().BeFalse();
        (await provider.SaveAvatarAsync(second)).IsError.Should().BeFalse();

        var stolen = (await provider.LoadAvatarAsync(second.Id)).Result;
        stolen.Username = "HOLDER";
        stolen.PreviousVersionId = stolen.VersionId;
        stolen.VersionId = Guid.NewGuid();
        stolen.Version++;
        (await provider.SaveAvatarAsync(stolen)).ErrorCode.Should().Be(OASISResultErrorCodes.AvatarNameTaken);

        var renamed = (await provider.LoadAvatarAsync(first.Id)).Result;
        renamed.Username = "renamed";
        renamed.PreviousVersionId = renamed.VersionId;
        renamed.VersionId = Guid.NewGuid();
        renamed.Version++;
        var saved = await provider.SaveAvatarAsync(renamed);
        saved.IsError.Should().BeFalse(saved.Message);

        (await provider.SaveAvatarAsync(Named("Holder", "new@example.invalid"))).IsError.Should().BeFalse();
    }

    [Fact]
    public async Task AFailedSignUpLeavesNoClaimBehind()
    {
        using var provider = await NameClaimProvider(true);
        (await provider.SaveAvatarAsync(Named("kept", "kept@example.invalid"))).IsError.Should().BeFalse();
        // Refused on the email after the username was claimed: the username must be free again.
        (await provider.SaveAvatarAsync(Named("freed", "KEPT@example.invalid"))).ErrorCode.Should().Be(OASISResultErrorCodes.AvatarNameTaken);
        (await provider.SaveAvatarAsync(Named("freed", "freed@example.invalid"))).IsError.Should().BeFalse();
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task OnlyAPermanentDeleteFreesTheName(bool softDelete, bool free)
    {
        using var provider = await NameClaimProvider(true);
        var avatar = Named("gone", "gone@example.invalid");
        (await provider.SaveAvatarAsync(avatar)).IsError.Should().BeFalse();
        (await provider.SaveAvatarDetailAsync(new AvatarDetail { Id = avatar.Id, Username = "gone", Email = "gone@example.invalid" })).IsError.Should().BeFalse();
        var deleted = await provider.DeleteAvatarAsync(avatar.Id, softDelete);
        deleted.IsError.Should().BeFalse(deleted.Message);

        (await provider.SaveAvatarAsync(Named("Gone", "Gone@example.invalid"))).IsError.Should().Be(!free);
    }

    [Fact]
    public async Task WithTheClaimOffAnExactDuplicateIsStillRefusedAsTaken()
    {
        using var provider = await NameClaimProvider(false);
        (await provider.SaveAvatarAsync(Named("plain", "plain@example.invalid"))).IsError.Should().BeFalse();
        var again = await provider.SaveAvatarAsync(Named("plain", "second@example.invalid"));
        again.ErrorCode.Should().Be(OASISResultErrorCodes.AvatarNameTaken);
        again.Result.Should().BeNull();
    }
}

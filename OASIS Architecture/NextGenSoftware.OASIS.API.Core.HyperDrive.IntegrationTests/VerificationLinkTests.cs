using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>Email verification links lapse, against a real SQLite database.</summary>
public sealed class VerificationLinkTests
{
    [Fact]
    public void ATokenLapsesAfterItsLifetime()
    {
        var issued = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        string token = VerificationLink.Token("ABC", issued);

        VerificationLink.IsExpired(token, issued.Add(VerificationLink.Lifetime).AddSeconds(-1)).Should().BeFalse();
        VerificationLink.IsExpired(token, issued.Add(VerificationLink.Lifetime)).Should().BeTrue();
        VerificationLink.IsExpired("ABC", issued).Should().BeTrue();
        VerificationLink.IsExpired("ABC.never", issued).Should().BeTrue();
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(-30, false)]
    public async Task OnlyACurrentLinkVerifiesAndALapsedOneIsReplaced(int issuedDaysFromNow, bool verifies)
    {
        var folder = Directory.CreateTempSubdirectory("oasis-verification-link-");
        SQLLiteDBOASIS? provider = null;
        try
        {
            provider = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "avatars.db")};Pooling=False");
            var activated = await provider.ActivateProviderAsync();
            activated.IsError.Should().BeFalse(activated.Message);
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                HyperDriveMode = HyperDriveModes.V2,
                StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false },
                Email = new EmailSettings { DisableAllEmails = true },
                Security = new SecuritySettings { SecretKey = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N") }
            } };
            var runtime = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
            runtime.RegisterProvider(provider);
            runtime.SetAndActivateCurrentStorageProvider(provider).IsError.Should().BeFalse();

            var id = Guid.NewGuid();
            string token = VerificationLink.Token(Guid.NewGuid().ToString("N"), DateTime.UtcNow.AddDays(issuedDaysFromNow));
            var seeded = await provider.SaveAvatarAsync(new Avatar
            {
                Id = id, Username = "new-" + id.ToString("N"), Email = id.ToString("N") + "@example.test", CreatedDate = DateTime.UtcNow,
                Version = 1, VersionId = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(AvatarType.User), VerificationToken = token
            });
            seeded.IsError.Should().BeFalse(seeded.Message);
            var avatars = new AvatarManager(provider, dna, runtime);

            var result = avatars.VerifyEmail(token);

            var stored = (await provider.LoadAvatarAsync(id)).Result;
            result.Result.Should().Be(verifies, result.Message);
            (stored.Verified != null).Should().Be(verifies);
            if (verifies)
                stored.VerificationToken.Should().BeNullOrEmpty();
            else
            {
                stored.VerificationToken.Should().NotBe(token);
                VerificationLink.IsExpired(stored.VerificationToken, DateTime.UtcNow).Should().BeFalse();
                avatars.VerifyEmail(token).Result.Should().BeFalse("the lapsed link no longer matches anything");
                avatars.VerifyEmail(stored.VerificationToken).Result.Should().BeTrue();
            }
            await provider.DeActivateProviderAsync();
        }
        finally
        {
            (provider as IDisposable)?.Dispose();
            folder.Delete(recursive: true);
        }
    }
}

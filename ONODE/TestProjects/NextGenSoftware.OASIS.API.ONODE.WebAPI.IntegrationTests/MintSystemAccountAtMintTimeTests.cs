using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests;

// Live boots for admitted storage (PREPARED_STORAGE_ADMISSION_JSON), which skips the start-up lookup of the system account, so
// the DNA's id is empty when the first mint arrives. Runs against a real, throwaway MongoDB replica set; never the shared cluster.
[Collection("ProviderManager")]
public class MintSystemAccountAtMintTimeTests
{
    // One settings object for both modes: the shared HolonManager keeps the one it was first given.
    private static readonly OASISDNA Settings = new() { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
    {
        SubscriptionConfig = new SubscriptionConfig(), Security = new SecuritySettings { RecordIdKey = "mint-account-test-key" },
        StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false }
    } };

    [Theory]
    [InlineData(HyperDriveModes.Legacy)]
    [InlineData(HyperDriveModes.V2)]
    public async Task APaidUsersMintIsCountedAndTheLimitThenRefusesWhenStartUpNeverLookedTheSystemAccountUp(string mode)
    {
        var connection = Environment.GetEnvironmentVariable("OASIS_MONGO_CONFORMANCE_URI")
            ?? throw new InvalidOperationException("OASIS_MONGO_CONFORMANCE_URI must point at a throwaway replica set.");
        var database = "oasis_mint_" + Guid.NewGuid().ToString("N")[..12];
        var dna = Settings;
        dna.OASIS.HyperDriveMode = mode;
        // A live node has one database, so a found account is kept for its settings. Each mode here has a new database.
        ((System.Runtime.CompilerServices.ConditionalWeakTable<OASISDNA, System.Runtime.CompilerServices.StrongBox<Task<Guid>>>)
            typeof(SystemAccountId).GetField("Attempts", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
                .GetValue(null)!).Remove(dna);
        var previous = ProviderManager.Instance.OASISDNA;
        var provider = new MongoDBOASIS(connection, database) { OASISDNA = dna };
        try
        {
            // Before the managers are first used, so the shared HolonManager sees these settings.
            ProviderManager.Instance.OASISDNA = dna;
            ProviderManager.Instance.RegisterProvider(provider);
            var active = await ProviderManager.Instance.SetAndActivateCurrentStorageProviderAsync(provider.ProviderType.Value);
            active.IsError.Should().BeFalse(active.Message);
            var avatar = Guid.NewGuid();
            var subscriptions = new Mock<ISubscriptionService>();
            subscriptions.Setup(x => x.GetSubscriptionAsync(avatar.ToString("D"))).ReturnsAsync(
                new SubscriptionRecord { PlanId = "bronze", Status = "active", CurrentPeriodEnd = DateTime.UtcNow.AddDays(10) });
            MintLimitsRegistration.Apply(new ServiceCollection().AddSingleton(subscriptions.Object)
                .AddSingleton(new Services.Founders.FounderHoldings(new Services.Founders.HolonFounderRecords(() => dna, () => HolonManager.Instance),
                    new Services.Founders.DasNftOwners(() => dna))).BuildServiceProvider(), () => dna);

            // No account yet: refused, nothing counted, and the next mint looks again.
            var none = await NFTManager.MintAllowance.ReserveAsync(avatar, MintMeter.Normal, 1, "key-0", "request-0");
            none.ErrorCode.Should().Be(NFTManager.MintPlanUnavailableErrorCode);

            // An account under the fixed email that is not of type System is not trusted.
            // This namespace's own Avatar is a different, API-facing class.
            var record = new NextGenSoftware.OASIS.API.Core.Holons.Avatar
            {
                Id = Guid.NewGuid(), Username = "root", Email = "anorak@oasisomniverse.one", FirstName = "OASIS", LastName = "SYSTEM",
                Password = "hashed", AvatarType = new EnumValue<AvatarType>(AvatarType.User)
            };
            (await provider.SaveAvatarAsync(record)).IsError.Should().BeFalse();
            (await NFTManager.MintAllowance.ReserveAsync(avatar, MintMeter.Normal, 1, "key-0", "request-0")).IsError.Should().BeTrue();

            var account = (await provider.LoadAvatarAsync(record.Id)).Result;
            account.AvatarType = new EnumValue<AvatarType>(AvatarType.System);
            account.PreviousVersionId = account.VersionId;
            account.VersionId = Guid.NewGuid();
            account.Version++;
            var promoted = await provider.SaveAvatarAsync(account);
            promoted.IsError.Should().BeFalse(promoted.Message);

            for (var i = 0; i < 2; i++)
            {
                var held = await NFTManager.MintAllowance.ReserveAsync(avatar, MintMeter.Normal, 1, "key-" + i, "request-" + i);
                held.IsError.Should().BeFalse(held.Message);
                (await NFTManager.MintAllowance.SettleAsync(held.Result.Reservation, 1, 0, "done")).IsError.Should().BeFalse();
            }

            var third = await NFTManager.MintAllowance.ReserveAsync(avatar, MintMeter.Normal, 1, "key-2", "request-2");
            third.IsError.Should().BeTrue();
            (await NFTManager.MintAllowance.GetAsync(avatar, MintMeter.Normal)).Result.Used.Should().Be(2);
            dna.OASIS.OASISSystemAccountId.Should().BeNullOrEmpty();
        }
        finally
        {
            ProviderManager.Instance.UnRegisterProvider(provider);
            ProviderManager.Instance.OASISDNA = previous;
            await new MongoClient(connection).DropDatabaseAsync(database);
        }
    }

    [Fact]
    public async Task RequestsArrivingTogetherShareOneAttempt()
    {
        var attempts = 0;
        var release = new TaskCompletionSource<IMintAllowance>();
        var allowance = new MintLimitsRegistration.DeferredMintAllowance(() => { attempts++; return release.Task; });

        var first = allowance.GetAsync(Guid.NewGuid(), MintMeter.Normal);
        var second = allowance.GetAsync(Guid.NewGuid(), MintMeter.Normal);
        release.SetResult(null);

        (await first).Message.Should().Be("Minting is temporarily unavailable. Nothing was minted or counted. Please try again later.");
        (await second).IsError.Should().BeTrue();
        attempts.Should().Be(1);
    }
}

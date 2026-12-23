using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Seal;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

/// <summary>Which kinds keep their earlier versions.</summary>
public sealed class LedgerHistoryTests
{
    [Fact]
    public void OnlyTheListedTransientKindsAreCurrentOnly()
    {
        var kinds = typeof(LedgerKinds).Assembly.GetTypes()
            .SelectMany(type => type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            .Where(field => !field.DeclaringType.ContainsGenericParameters && typeof(ILedgerKind).IsAssignableFrom(field.FieldType))
            .Select(field => (ILedgerKind)field.GetValue(null)).ToList();
        kinds.Should().Contain(x => x.Name == "AvatarHolonSeal");

        kinds.Where(x => (bool)x.GetType().GetProperty("KeepsOnlyCurrentVersion").GetValue(x)).Select(x => x.Name).Distinct()
            .Should().BeSubsetOf(new[] { "subscription_usage_buckets", "subscription_usage_grant_buckets", "AvatarMfaChallenges", "AvatarMfa" });
    }

    [OurWorldNativeFact]
    public async Task ARewrittenRecordKeepsItsEarlierVersion()
    {
        await using var ledger = await TestLedger.Create("kept_history");
        var avatar = Guid.NewGuid();
        await ledger.Insert(LedgerKinds.AvatarHolonSeal, new AvatarHolonSealRecord { AvatarId = avatar, Enabled = false });
        await ledger.Update(LedgerKinds.AvatarHolonSeal, avatar.ToString("D"), x => x.Enabled = true);

        var current = await ledger.Provider.LoadHolonAsync(LedgerKinds.AvatarHolonSeal.IdOf(avatar.ToString("D")));
        current.IsError.Should().BeFalse(current.Message);
        var earlier = await ((ICosmicHistoricalVersionStorageProvider)ledger.Provider)
            .ReadCosmicHistoricalVersionsAsync(current.Result, 1, 1024 * 1024);
        earlier.IsError.Should().BeFalse(earlier.Message);
        earlier.Result.Should().ContainSingle();
    }
}

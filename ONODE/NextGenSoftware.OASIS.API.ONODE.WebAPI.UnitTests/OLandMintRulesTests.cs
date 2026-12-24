using System;
using System.Linq;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OLand;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class OLandMintRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    private static OLandOrder Started(params string[] parcels)
    {
        var order = new OLandOrder { State = "paid", ParcelIds = parcels.ToList() };
        OLandMintRules.Start(order, Now);
        return order;
    }

    private static void Send(OLandOrder order, string parcel, string state, string tx = null)
    {
        Assert.True(OLandMintRules.BeginParcel(order, order.MintAttempt, parcel, Now));
        Assert.True(OLandMintRules.SaveParcel(order, order.MintAttempt, parcel, state, tx, state));
    }

    [Fact]
    public void APartialFailureKeepsWhatWasMintedAndRetriesOnlyWhatWasNot()
    {
        var order = Started("a", "b", "c");
        Send(order, "a", "minted", "tx-a");
        Send(order, "b", "not_minted");
        Assert.True(OLandMintRules.Finish(order, order.MintAttempt));
        Assert.Equal("needs_reconciliation", order.MintState);

        Assert.True(OLandMintRules.Retry(order, Now));
        Assert.False(OLandMintRules.BeginParcel(order, order.MintAttempt, "a", Now));
        Send(order, "b", "minted", "tx-b");
        Send(order, "c", "minted", "tx-c");
        Assert.Equal("minted", order.MintState);
        Assert.Equal("tx-a", order.MintTransactionId);
    }

    [Fact]
    public void ACrashBetweenMintAndSaveIsUnknownUntilCheckedOnChain()
    {
        var order = Started("a", "b");
        Assert.True(OLandMintRules.BeginParcel(order, order.MintAttempt, "a", Now));
        Assert.False(OLandMintRules.Retry(order, Now)); // Still running.
        var later = Now + OLandMintRules.Stale + TimeSpan.FromSeconds(1);

        Assert.True(OLandMintRules.Retry(order, later));
        Assert.Equal("unknown", order.ParcelMints[0].State);
        Assert.False(OLandMintRules.BeginParcel(order, order.MintAttempt, "a", later));
        Send(order, "b", "minted", "tx-b");
        Assert.True(OLandMintRules.Finish(order, order.MintAttempt));

        Assert.False(OLandMintRules.Retry(order, later)); // Only an unknown parcel is left.
        Assert.True(OLandMintRules.RecordCheck(order, "a", "tx-a", later));
        Assert.Equal("minted", order.MintState);
    }

    [Fact]
    public void OnlyOneOfTwoRetriesWins()
    {
        var order = Started("a");
        Send(order, "a", "not_minted");
        Assert.True(OLandMintRules.Finish(order, order.MintAttempt));
        Assert.True(OLandMintRules.Retry(order, Now));
        Assert.False(OLandMintRules.Retry(order, Now));
    }

    [Fact]
    public void ATakenOverAttemptCanStillRecordAMintButNothingElse()
    {
        var order = Started("a", "b");
        var first = order.MintAttempt;
        Assert.True(OLandMintRules.BeginParcel(order, first, "a", Now));
        Assert.True(OLandMintRules.Retry(order, Now + OLandMintRules.Stale + TimeSpan.FromSeconds(1)));
        Assert.False(OLandMintRules.SaveParcel(order, first, "a", "not_minted", null, "late"));
        Assert.True(OLandMintRules.SaveParcel(order, first, "a", "minted", "tx-a", "late"));
        Assert.False(OLandMintRules.BeginParcel(order, first, "b", Now));
    }
}

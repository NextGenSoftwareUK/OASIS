using System.Text;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using Solnet.Wallet;

/// <summary>The end to end flows, shared by the integration tests and the harness. Each throws on a wrong result.</summary>
public static class MintScenarios
{
    private static void Check(bool passed, string what)
    {
        if (!passed) throw new InvalidOperationException(what);
    }

    public static async Task ParallelReservationsNeverPassTheLimit(LoopbackFounders world)
    {
        var limits = new MintLimitsConfig { Enabled = true };
        var allowance = world.Allowance(limits, "silver");
        var avatar = Guid.NewGuid();
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Task.Run(() =>
            allowance.ReserveAsync(avatar, MintMeter.Normal, 2, null, "f" + i))));
        int held = results.Count(r => !r.IsError) * 2;
        Check(held is > 0 and <= 7, $"{held} of 7 slots were held");
        var view = await allowance.GetAsync(avatar, MintMeter.Normal);
        Check(!view.IsError && view.Result.Reserved == held, "the stored counter matches what was held: " + view.Message);

        var first = results.First(r => !r.IsError).Result.Reservation;
        var settled = await allowance.SettleAsync(first, 1, 1, "done");
        Check(!settled.IsError, settled.Message);
        view = await allowance.GetAsync(avatar, MintMeter.Normal);
        Check(view.Result.Used == 1 && view.Result.Reserved == held - 2, "a minted slot is used and a failed one comes back");
    }

    public static async Task AFounderHoldingCountsAndOnlyTheShopPathCanWriteIt(LoopbackFounders world)
    {
        var avatar = Guid.NewGuid();
        var wallet = new Account();
        string mint = new Account().PublicKey.Key;
        world.Owner = wallet.PublicKey.Key;

        var sale = await world.Holdings.RecordSaleAsync("order-1", mint, FounderTier.CoreBuilder, "devnet");
        Check(!sale.IsError && sale.Result, "the sale is recorded: " + sale.Message);
        var challenge = await world.Holdings.ChallengeAsync(avatar);
        Check(!challenge.IsError, challenge.Message);
        var proof = await world.Holdings.ProveWalletAsync(avatar, wallet.PublicKey.Key,
            Convert.ToBase64String(wallet.Sign(Encoding.UTF8.GetBytes(challenge.Result))));
        Check(!proof.IsError, proof.Message);
        var claim = await world.Holdings.ClaimAsync(avatar, mint);
        Check(!claim.IsError, claim.Message);

        var limits = new MintLimitsConfig { Enabled = true };
        limits.Founders.Enabled = true;
        var view = await world.Allowance(limits, null).GetAsync(avatar, MintMeter.Compressed);
        Check(!view.IsError && view.Result.Left == 250, $"a Core Builder has 250 compressed mints: {view.Result?.Left} {view.Message}");

        world.Owner = new Account().PublicKey.Key;
        view = await world.Allowance(limits, null).GetAsync(avatar, MintMeter.Compressed);
        Check(!view.IsError && view.Result.Left == 0, "a sold NFT stops counting");

        var planted = new Holon { Id = Guid.NewGuid(), Name = "founderNft" };
        planted.MetaData["oasisEntityType"] = "founderNft";
        var saved = await world.Holons.SaveHolonAsync(planted, avatar);
        Check(saved.IsError, "an ordinary save must not write a Founder record");
    }
}

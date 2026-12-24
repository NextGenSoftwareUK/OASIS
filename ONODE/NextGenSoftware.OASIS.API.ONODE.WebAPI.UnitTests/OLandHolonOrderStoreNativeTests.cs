using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OLand;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>OLAND orders, parcel claims and payment receipts as holons on a real MongoDB replica set.</summary>
public sealed class OLandHolonOrderStoreNativeTests
{
    private static OLandOrder Order(string avatar, string[] parcels, DateTime? created = null, DateTime? expires = null) => new()
    {
        Id = Guid.NewGuid().ToString("D"), AvatarId = avatar, ActiveAvatar = avatar, RequestId = Guid.NewGuid().ToString("D"),
        Fingerprint = Guid.NewGuid().ToString("N"), ParcelIds = parcels.ToList(), AmountMinorUsd = 1234, AreaSquareMetres = parcels.Length,
        PaymentMethod = "stripe", ProviderType = "SolanaOASIS", ReceivingWallet = "wallet", Email = "buyer@example.test", IntendedUse = "garden",
        CreatedUtc = created ?? DateTime.UtcNow, ExpiresUtc = expires ?? DateTime.UtcNow.AddMinutes(15), NativeUsdPrice = 123.456789m, NativeDecimals = 9
    };
    private static string Avatar() => Guid.NewGuid().ToString("D");
    private static async Task<string> ConflictCode(Task task) => (await Assert.ThrowsAsync<OLandCommerceException>(() => task)).Code;

    [OurWorldNativeFact]
    public async Task QuoteIsIdempotentKeepsEveryFieldAndOneParcelHasOneClaimant()
    {
        await using var fixture = await OurWorldNativeFixture.Create("oland_quote");
        var store = new HolonOLandOrderStore(fixture.Store);
        string a = Avatar(), b = Avatar();
        string[] shared = { "p:" + Guid.NewGuid().ToString("N"), "p:" + Guid.NewGuid().ToString("N") };
        var first = Order(a, shared);
        var reserved = await store.Reserve(first, default);
        Assert.Equal(first.Id, reserved.Id);
        var loaded = await store.Get(first.Id, default);
        Assert.Equal(first.ParcelIds, loaded!.ParcelIds); Assert.Equal(123.456789m, loaded.NativeUsdPrice); Assert.Equal("quoted", loaded.State);
        Assert.Equal(first.ExpiresUtc, loaded.ExpiresUtc, TimeSpan.FromMilliseconds(5));
        // The same request again is a replay; the same key with other details is refused.
        Assert.Equal(first.Id, (await store.Reserve(new OLandOrder { Id = Guid.NewGuid().ToString("D"), AvatarId = a, RequestId = first.RequestId, Fingerprint = first.Fingerprint, ParcelIds = shared.ToList() }, default)).Id);
        Assert.Equal("OLAND_CONFLICT", await ConflictCode(store.Reserve(new OLandOrder { Id = Guid.NewGuid().ToString("D"), AvatarId = a, RequestId = first.RequestId, Fingerprint = "other", ParcelIds = shared.ToList() }, default)));
        // Another avatar cannot take a claimed parcel, and an open order blocks a second one for the same avatar.
        Assert.Equal("OLAND_CONFLICT", await ConflictCode(store.Reserve(Order(b, new[] { shared[0] }), default)));
        Assert.Equal("OLAND_CONFLICT", await ConflictCode(store.Reserve(Order(a, new[] { "p:" + Guid.NewGuid().ToString("N") }), default)));
        var claims = await store.Claims(shared, default);
        Assert.Equal(2, claims.Count); Assert.All(claims.Values, c => { Assert.Equal(first.Id, c.OrderId); Assert.False(c.Owned); });
        Assert.Equal(first.Id, (await store.FindRequest(a, first.RequestId, default))!.Id);
        Assert.Equal(first.Id, Assert.Single(await store.List(a, null, 10, default)).Id);
    }

    [OurWorldNativeFact]
    public async Task ConcurrentBuyersOfTheSameParcelProduceExactlyOneWinner()
    {
        await using var fixture = await OurWorldNativeFixture.Create("oland_race");
        var store = new HolonOLandOrderStore(fixture.Store);
        string parcel = "p:" + Guid.NewGuid().ToString("N");
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 6).Select(async _ =>
        {
            try { await store.Reserve(Order(Avatar(), new[] { parcel }), default); return true; }
            catch (OLandCommerceException ex) when (ex.Code == "OLAND_CONFLICT") { return false; }
        }));
        Assert.Equal(1, outcomes.Count(won => won));
        Assert.Single(await store.Claims(new[] { parcel }, default));
    }

    [OurWorldNativeFact]
    public async Task PaymentGrantsOwnershipOnceAndAReceiptPaysForOneOrderOnly()
    {
        await using var fixture = await OurWorldNativeFixture.Create("oland_pay");
        var store = new HolonOLandOrderStore(fixture.Store);
        string a = Avatar(), b = Avatar();
        string[] first = { "p:" + Guid.NewGuid().ToString("N") }, second = { "p:" + Guid.NewGuid().ToString("N"), "p:" + Guid.NewGuid().ToString("N") };
        var orderA = await store.Reserve(Order(a, first), default); var orderB = await store.Reserve(Order(b, second), default);
        Assert.Equal("OLAND_CONFLICT", await ConflictCode(store.GrantPaid(orderA.Id, "pay-1", DateTime.UtcNow, default))); // not yet in a payable state
        Assert.True(await store.Transition(orderA.Id, "quoted", "payment_pending", default));
        Assert.False(await store.Transition(orderA.Id, "quoted", "payment_pending", default));
        Assert.True(await store.Transition(orderB.Id, "quoted", "payment_pending", default));
        string payment = "pay-" + Guid.NewGuid().ToString("N");
        var paid = await store.GrantPaid(orderA.Id, payment, DateTime.UtcNow, default);
        Assert.Equal("paid", paid.State); Assert.Null(paid.ActiveAvatar);
        Assert.Equal(paid.PaidUtc, (await store.GrantPaid(orderA.Id, payment, DateTime.UtcNow, default)).PaidUtc); // replay
        Assert.Equal("OLAND_CONFLICT", await ConflictCode(store.GrantPaid(orderB.Id, payment, DateTime.UtcNow, default))); // the payment is spent
        Assert.Equal("OLAND_CONFLICT", await ConflictCode(store.GrantPaid(orderA.Id, "other-payment", DateTime.UtcNow, default)));
        Assert.True((await store.Claims(first, default)).Values.Single().Owned);
        Assert.False((await store.Claims(second, default)).Values.Any(c => c.Owned));
        // Ownership is permanent and the buyer may now start another order.
        Assert.Equal("OLAND_CONFLICT", await ConflictCode(store.Reserve(Order(b, first), default)));
        await store.Reserve(Order(a, new[] { "p:" + Guid.NewGuid().ToString("N") }), default);
        // Fulfilment outbox: one delivery attempt at a time, then a recorded outcome.
        Assert.Equal(orderA.Id, Assert.Single(await store.PendingMint(default)).Id);
        Assert.True(await store.BeginMint(orderA.Id, default)); Assert.False(await store.BeginMint(orderA.Id, default));
        var attempt = (await store.Get(orderA.Id, default))!.MintAttempt;
        Assert.True(await store.ChangeMint(orderA.Id, o => OLandMintRules.BeginParcel(o, attempt, first[0], DateTime.UtcNow), default));
        Assert.True(await store.ChangeMint(orderA.Id, o => OLandMintRules.SaveParcel(o, attempt, first[0], "minted", "tx-1", "minted"), default));
        var minted = await store.Get(orderA.Id, default);
        Assert.Equal("minted", minted!.MintState); Assert.Equal("tx-1", minted.MintTransactionId);
        Assert.Empty(await store.PendingMint(default));
    }

    [OurWorldNativeFact]
    public async Task ExpiredQuotesReleaseOrHandOverTheirParcelsButNeverAPaidOne()
    {
        await using var fixture = await OurWorldNativeFixture.Create("oland_expire");
        var store = new HolonOLandOrderStore(fixture.Store);
        string a = Avatar(), b = Avatar(), c = Avatar();
        string[] parcels = { "p:" + Guid.NewGuid().ToString("N"), "p:" + Guid.NewGuid().ToString("N") };
        var expired = await store.Reserve(Order(a, parcels, DateTime.UtcNow.AddMinutes(-30), DateTime.UtcNow.AddMinutes(-15)), default);
        // A later buyer takes one parcel over from the lapsed quote; the other is released.
        var next = await store.Reserve(Order(b, new[] { parcels[0] }), default);
        Assert.Equal("expired", (await store.Get(expired.Id, default))!.State);
        var claims = await store.Claims(parcels, default);
        Assert.Equal(next.Id, Assert.Single(claims).Value.OrderId);
        // An explicit expiry releases claims too; a paid order's claim cannot be expired.
        await store.Expire(next.Id, "quoted", default);
        Assert.Empty(await store.Claims(parcels, default));
        var paying = await store.Reserve(Order(c, new[] { parcels[1] }), default);
        await store.Transition(paying.Id, "quoted", "payment_pending", default);
        await store.GrantPaid(paying.Id, "pay-" + Guid.NewGuid().ToString("N"), DateTime.UtcNow, default);
        await store.Expire(paying.Id, "payment_pending", default);
        Assert.True((await store.Claims(new[] { parcels[1] }, default)).Values.Single().Owned);
    }

    [OurWorldNativeFact]
    public async Task HistoryPagesNewestFirstWithAnOwnCursor()
    {
        await using var fixture = await OurWorldNativeFixture.Create("oland_history");
        var store = new HolonOLandOrderStore(fixture.Store);
        string a = Avatar(), other = Avatar();
        var ids = new List<string>();
        var start = DateTime.UtcNow.AddHours(-2);
        for (int i = 0; i < 3; i++)
        {
            // Each quote lapses before the next one is made, so the avatar may open another.
            var created = start.AddMinutes(i * 2);
            var order = await store.Reserve(Order(a, new[] { "p:" + Guid.NewGuid().ToString("N") }, created, created.AddMinutes(1)), default);
            ids.Add(order.Id);
        }
        var foreign = await store.Reserve(Order(other, new[] { "p:" + Guid.NewGuid().ToString("N") }), default);
        var page = await store.List(a, null, 2, default);
        Assert.Equal(new[] { ids[2], ids[1] }, page.Select(o => o.Id));
        Assert.Equal(new[] { ids[0] }, (await store.List(a, page[^1].Id, 2, default)).Select(o => o.Id));
        Assert.Equal("OLAND_CONFLICT", await ConflictCode(store.List(a, foreign.Id, 2, default)));
    }

    private static async Task<OLandOrder> Paid(HolonOLandOrderStore store, string parcel)
    {
        var order = await store.Reserve(Order(Avatar(), new[] { parcel }), default);
        await store.Transition(order.Id, "quoted", "payment_pending", default);
        return await store.GrantPaid(order.Id, "pay-" + Guid.NewGuid().ToString("N"), DateTime.UtcNow, default);
    }

    [OurWorldNativeFact]
    public async Task RefundAfterMintKeepsTheParcelHeld()
    {
        await using var fixture = await OurWorldNativeFixture.Create("oland_refund_minted");
        var store = new HolonOLandOrderStore(fixture.Store);
        string parcel = "p:" + Guid.NewGuid().ToString("N");
        var order = await Paid(store, parcel);
        Assert.True(await store.BeginMint(order.Id, default));
        var attempt = (await store.Get(order.Id, default))!.MintAttempt;
        Assert.True(await store.ChangeMint(order.Id, o => OLandMintRules.BeginParcel(o, attempt, parcel, DateTime.UtcNow), default));
        Assert.True(await store.Reverse(order.Id, "paid", "refunded", true, default));
        // The mint finishes after the refund: its transaction id is still recorded, so the token can be revoked.
        Assert.True(await store.ChangeMint(order.Id, o => OLandMintRules.SaveParcel(o, attempt, parcel, "minted", "tx-late", "minted"), default));
        var refunded = await store.Get(order.Id, default);
        Assert.Equal("refunded", refunded!.State); Assert.Equal("minted", refunded.MintState); Assert.Equal("tx-late", refunded.MintTransactionId);
        Assert.True((await store.Claims(new[] { parcel }, default)).Values.Single().Owned);
        Assert.Equal("OLAND_CONFLICT", await ConflictCode(store.Reserve(Order(Avatar(), new[] { parcel }), default)));
    }

    [OurWorldNativeFact]
    public async Task RefundBeforeMintReleasesTheParcel()
    {
        await using var fixture = await OurWorldNativeFixture.Create("oland_refund");
        var store = new HolonOLandOrderStore(fixture.Store);
        string parcel = "p:" + Guid.NewGuid().ToString("N");
        var order = await Paid(store, parcel);
        Assert.False(await store.Reverse(order.Id, "payment_pending", "refunded", true, default));
        Assert.True(await store.Reverse(order.Id, "paid", "refunded", true, default));
        Assert.Equal("refunded", (await store.Get(order.Id, default))!.State);
        Assert.Empty(await store.Claims(new[] { parcel }, default));
        await store.Reserve(Order(Avatar(), new[] { parcel }), default);
    }

    [OurWorldNativeFact]
    public async Task ReleasingACheckoutAndAttachingItsSessionExcludeEachOther()
    {
        await using var fixture = await OurWorldNativeFixture.Create("oland_checkout");
        var store = new HolonOLandOrderStore(fixture.Store);
        string parcel = "p:" + Guid.NewGuid().ToString("N");
        var order = await store.Reserve(Order(Avatar(), new[] { parcel }), default);
        await store.Transition(order.Id, "quoted", "checkout_starting", default);
        Assert.False(await store.ExpireUnstarted(order.Id, DateTime.UtcNow, default)); // the quote has not lapsed
        Assert.True(await store.ExpireUnstarted(order.Id, DateTime.UtcNow.AddHours(1), default));
        Assert.Equal("OLAND_CONFLICT", await ConflictCode(store.AttachStripe(order.Id, "cs_1", "https://example.test/pay", default)));
        Assert.Empty(await store.Claims(new[] { parcel }, default));
    }
}

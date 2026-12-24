using System.Security.Cryptography;
using System.Text;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Gardens;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OLand;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OurWorld;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>What a signed-in user can do with the ordinary save calls (REST, WEB5 and MCP all end in these) must never
/// become a garden reward, an OLAND claim or a paid order.</summary>
public sealed class OurWorldForgeryNativeTests
{
    private static readonly string[] Kinds =
        { "garden.gardener", "garden.plant", "garden.care", "garden.reward", "garden.lease", "oland.order", "oland.claim", "oland.receipt" };

    private static Holon Forged(Guid attacker, string kind, Guid? id = null, params (string Key, object Value)[] data)
    {
        var holon = new Holon { Id = id ?? Guid.NewGuid(), Name = "forged " + kind, CreatedByAvatarId = attacker, IsPublic = true, IsActive = true,
            IsNewHolon = true, CreatedDate = DateTime.UtcNow, MetaData = new Dictionary<string, object> { ["kind"] = kind } };
        foreach (var (key, value) in data) holon.MetaData[key] = value;
        return holon;
    }

    private static OLandOrder Order(string avatar, string parcel) => new()
    {
        Id = Guid.NewGuid().ToString("D"), AvatarId = avatar, ActiveAvatar = avatar, RequestId = Guid.NewGuid().ToString("D"),
        Fingerprint = Guid.NewGuid().ToString("N"), ParcelIds = new List<string> { parcel }, AmountMinorUsd = 100, AreaSquareMetres = 1,
        PaymentMethod = "stripe", CreatedUtc = DateTime.UtcNow, ExpiresUtc = DateTime.UtcNow.AddMinutes(15)
    };

    [OurWorldNativeFact]
    public async Task OrdinarySavesCannotWriteAnyOurWorldRecordType()
    {
        await using var fixture = await OurWorldNativeFixture.Create("forge_refused");
        var attacker = Guid.NewGuid();
        foreach (string kind in Kinds)
        {
            var single = Forged(attacker, kind, data: ("oasisEntityType", OurWorldHolonStore.EntityType));
            var saved = await fixture.Manager.SaveHolonAsync(single, attacker);
            Assert.True(saved.IsError, kind + " was saved by an ordinary save");
            var batch = Forged(attacker, kind, data: ("oasisEntityType", OurWorldHolonStore.EntityType));
            var many = await fixture.Manager.SaveHolonsAsync(new IHolon[] { batch }, attacker);
            Assert.True(many.IsError, kind + " was saved by an ordinary batch save");
        }
    }

    [OurWorldNativeFact]
    public async Task ForgedRecordsWithoutTheProtectedTypeAreIgnored()
    {
        await using var fixture = await OurWorldNativeFixture.Create("forge_ignored");
        var attacker = Guid.NewGuid();
        string avatar = attacker.ToString("D"), parcel = "p:" + Guid.NewGuid().ToString("N");
        var forgedOrderId = Guid.NewGuid();
        var forged = new[]
        {
            Forged(attacker, "garden.reward", data: new (string, object)[] { ("avatar", avatar), ("state", "pending"), ("amount", 1000000),
                ("plant", Guid.NewGuid().ToString("D")), ("description", "free"), ("at", DateTime.UtcNow) }),
            Forged(attacker, "oland.order", forgedOrderId, ("AvatarId", avatar), ("State", "paid"), ("MintState", "not_started"),
                ("PaymentIdentity", "free"), ("ParcelIds", "[\"" + parcel + "\"]"), ("CreatedUtc", DateTime.UtcNow)),
            Forged(attacker, "oland.claim", data: new (string, object)[] { ("Id", parcel), ("OrderId", forgedOrderId.ToString("D")), ("AvatarId", avatar), ("Owned", true) })
        };
        foreach (var holon in forged)
        {
            var saved = await fixture.Manager.SaveHolonAsync(holon, attacker);
            Assert.False(saved.IsError, saved.Message);
        }

        var orders = new HolonOLandOrderStore(fixture.Store);
        Assert.Empty(await orders.PendingMint(default));
        Assert.Null(await orders.Get(forgedOrderId.ToString("D"), default));
        Assert.False(await orders.BeginMint(forgedOrderId.ToString("D"), default));
        Assert.Empty(await orders.Claims(new[] { parcel }, default));

        int credits = 0;
        var gardens = new GardenService(fixture.Store, (_, _, _, _) => throw new InvalidOperationException("No park is needed."),
            (_, _, _, _, _, _) => { credits++; return Task.FromResult(new OASISResult<long>()); });
        await gardens.Settle(attacker, default);
        await gardens.RetryPending(default);
        Assert.Equal(0, credits);

        // The parcel is still for sale.
        await orders.Reserve(Order(Guid.NewGuid().ToString("D"), parcel), default);
    }

    [OurWorldNativeFact]
    public async Task AHolonSavedAtAGuessedIdCannotBlockAParcel()
    {
        await using var fixture = await OurWorldNativeFixture.Create("forge_squat");
        var attacker = Guid.NewGuid();
        string parcel = "p:" + Guid.NewGuid().ToString("N");
        // The best a user can do without the record-id key: an unkeyed hash of the public parcel id.
        var guess = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes("ourworld:oland.claim:" + parcel)).AsSpan(0, 16));
        Assert.NotEqual(guess, fixture.Store.IdFor("oland.claim", parcel));
        var saved = await fixture.Manager.SaveHolonAsync(Forged(attacker, "anything", guess), attacker);
        Assert.False(saved.IsError, saved.Message);
        await new HolonOLandOrderStore(fixture.Store).Reserve(Order(Guid.NewGuid().ToString("D"), parcel), default);
    }

    [OurWorldNativeFact]
    public async Task AnOrderWithoutAReceiptAndOwnedParcelsIsNeverMinted()
    {
        await using var fixture = await OurWorldNativeFixture.Create("forge_unpaid");
        var orders = new HolonOLandOrderStore(fixture.Store);
        var order = await orders.Reserve(Order(Guid.NewGuid().ToString("D"), "p:" + Guid.NewGuid().ToString("N")), default);
        Assert.True(await orders.Transition(order.Id, "quoted", "paid", default));
        Assert.False(await orders.BeginMint(order.Id, default));
    }

    [OurWorldNativeFact]
    public async Task AnExpiredQuoteWhoseCheckoutStartsIsNotExpiredByTheBuyersNextQuote()
    {
        await using var fixture = await OurWorldNativeFixture.Create("forge_s1");
        var orders = new HolonOLandOrderStore(fixture.Store);
        for (int round = 0; round < 12; round++)
        {
            string buyer = Guid.NewGuid().ToString("D");
            var lapsed = Order(buyer, "p:" + Guid.NewGuid().ToString("N"));
            lapsed.CreatedUtc = DateTime.UtcNow.AddMinutes(-30); lapsed.ExpiresUtc = DateTime.UtcNow.AddMinutes(-15);
            await orders.Reserve(lapsed, default);
            var checkout = Task.Run(() => orders.Transition(lapsed.Id, "quoted", "checkout_starting", default));
            var next = Task.Run(async () =>
            {
                try { await orders.Reserve(Order(buyer, "p:" + Guid.NewGuid().ToString("N")), default); }
                catch (OLandCommerceException ex) when (ex.Code == "OLAND_CONFLICT") { }
            });
            await Task.WhenAll(checkout, next);
            var state = (await orders.Get(lapsed.Id, default))!.State;
            Assert.Equal(await checkout ? "checkout_starting" : "expired", state);
        }
    }
}

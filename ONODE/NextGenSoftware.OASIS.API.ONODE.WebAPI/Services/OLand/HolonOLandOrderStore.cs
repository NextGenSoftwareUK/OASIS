using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OurWorld;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OLand;

/// <summary>
/// OLAND orders, one-metre parcel claims and payment receipts, all held as holons. A parcel claim is a record with a unique key
/// per parcel, so a parcel has at most one claimant; a payment receipt carries a unique key per payment, so a payment can pay
/// for one order only. Claim, receipt and order changes of one purchase commit as a single native unit of work with revision
/// checks. Nothing deletes a paid or unresolved payment reservation on a timer.
/// </summary>
public sealed class HolonOLandOrderStore : IOLandOrderStore
{
    private const string OrderKind = "oland.order", ClaimKind = "oland.claim", ReceiptKind = "oland.receipt";
    private const int MembershipChunk = 100;
    private readonly OurWorldHolonStore store;

    private static readonly UniqueKeyRule[] Rules =
    {
        new("oland.order.request", OrderKind, h => h.Str(nameof(OLandOrder.AvatarId)) + ":" + h.Str(nameof(OLandOrder.RequestId))),
        // Set only while the order is unpaid and unexpired: at most one open order per avatar.
        new("oland.order.active", OrderKind, h => h.Str(nameof(OLandOrder.ActiveAvatar))),
        new("oland.claim.parcel", ClaimKind, h => h.Str(nameof(OLandParcelClaim.Id))),
        new("oland.receipt.payment", ReceiptKind, h => h.Str("PaymentIdentity")),
    };

    public HolonOLandOrderStore(OurWorldHolonStore store) { this.store = store ?? throw new ArgumentNullException(nameof(store)); }

    private static Guid OrderHolonId(string orderId) => Guid.TryParse(orderId, out var id) ? id : Guid.Empty;
    private Guid ClaimHolonId(string parcelId) => store.IdFor(ClaimKind, parcelId);
    private Guid ReceiptHolonId(string paymentIdentity) => store.IdFor(ReceiptKind, paymentIdentity);
    private static OLandCommerceException Conflict(string message) => new("OLAND_CONFLICT", message);

    private static OLandOrder ToOrder(Holon holon)
    {
        var order = holon.ReadAs<OLandOrder>();
        order.Id = holon.Id.ToString("D");
        return order;
    }
    private static OLandParcelClaim ToClaim(Holon holon) => holon.ReadAs<OLandParcelClaim>();
    private static void WriteOrder(Holon holon, OLandOrder order)
    {
        holon.WriteFrom(order);
        holon.MetaData.Remove(nameof(OLandOrder.Id)); // The holon identity is the order id.
    }
    private static void WriteClaim(Holon holon, OLandParcelClaim claim) => holon.WriteFrom(claim);

    private async Task<Holon> FindOrder(OurWorldHolonStore.HolonUnit unit, string id, CancellationToken token)
    {
        var holonId = OrderHolonId(id);
        return holonId == Guid.Empty ? null : await unit.Find(holonId, OrderKind, token);
    }

    private static async Task<IReadOnlyList<Holon>> OrdersOf(OurWorldHolonStore.HolonUnit unit, string avatar, CancellationToken token, bool track = false)
        => await unit.Query(row => CosmicQueryMetadata.Value<string>(row, OurWorldHolonStore.KindKey) == OrderKind
            && CosmicQueryMetadata.Value<string>(row, nameof(OLandOrder.AvatarId)) == avatar, token, track: track);

    private static async Task<List<Holon>> ClaimsOfOrder(OurWorldHolonStore.HolonUnit unit, string orderId, CancellationToken token, bool track = false)
        => (await unit.Query(row => CosmicQueryMetadata.Value<string>(row, OurWorldHolonStore.KindKey) == ClaimKind
            && CosmicQueryMetadata.Value<string>(row, nameof(OLandParcelClaim.OrderId)) == orderId, token, track: track)).ToList();

    public async Task<List<OLandOrder>> List(string avatar, string beforeOrderId, int limit, CancellationToken token)
    {
        if (limit < 1 || limit > 100) throw new ArgumentOutOfRangeException(nameof(limit));
        using var unit = store.Begin();
        var orders = (await OrdersOf(unit, avatar, token)).Select(ToOrder).ToList();
        IEnumerable<OLandOrder> rows = orders;
        if (beforeOrderId != null)
        {
            var anchor = orders.FirstOrDefault(o => o.Id == beforeOrderId);
            if (anchor == null) throw Conflict("Invalid purchase-history cursor.");
            rows = rows.Where(o => o.CreatedUtc < anchor.CreatedUtc
                || (o.CreatedUtc == anchor.CreatedUtc && string.CompareOrdinal(o.Id, anchor.Id) < 0));
        }
        return rows.OrderByDescending(o => o.CreatedUtc).ThenByDescending(o => o.Id, StringComparer.Ordinal).Take(limit).ToList();
    }

    public async Task<List<OLandOrder>> PendingMint(CancellationToken token)
    {
        using var unit = store.Begin();
        var rows = await unit.Query(row => CosmicQueryMetadata.Value<string>(row, OurWorldHolonStore.KindKey) == OrderKind
            && CosmicQueryMetadata.Value<string>(row, nameof(OLandOrder.State)) == "paid"
            && CosmicQueryMetadata.Value<string>(row, nameof(OLandOrder.MintState)) == "not_started", token);
        return rows.Select(ToOrder).OrderBy(o => o.CreatedUtc).Take(25).ToList();
    }

    public async Task<OLandOrder> Get(string id, CancellationToken token)
    {
        using var unit = store.Begin();
        var holon = await FindOrder(unit, id, token);
        return holon == null ? null : ToOrder(holon);
    }

    public async Task<OLandOrder> FindRequest(string avatar, string request, CancellationToken token)
    {
        using var unit = store.Begin();
        return await FindRequest(unit, avatar, request, token);
    }

    private static async Task<OLandOrder> FindRequest(OurWorldHolonStore.HolonUnit unit, string avatar, string request, CancellationToken token)
    {
        var rows = await unit.Query(row => CosmicQueryMetadata.Value<string>(row, OurWorldHolonStore.KindKey) == OrderKind
            && CosmicQueryMetadata.Value<string>(row, nameof(OLandOrder.AvatarId)) == avatar
            && CosmicQueryMetadata.Value<string>(row, nameof(OLandOrder.RequestId)) == request, token);
        return rows.Count == 0 ? null : ToOrder(rows[0]);
    }

    public async Task<Dictionary<string, OLandParcelClaim>> Claims(IReadOnlyList<string> parcels, CancellationToken token)
    {
        using var unit = store.Begin();
        return (await ClaimRows(unit, parcels, token, false)).ToDictionary(row => row.Str(nameof(OLandParcelClaim.Id)), ToClaim);
    }

    private async Task<List<Holon>> ClaimRows(OurWorldHolonStore.HolonUnit unit, IEnumerable<string> parcels, CancellationToken token, bool track)
    {
        var found = new List<Holon>();
        foreach (var chunk in parcels.Distinct(StringComparer.Ordinal).Chunk(MembershipChunk))
        {
            var ids = chunk.Select(ClaimHolonId).ToArray();
            found.AddRange(await unit.Query(row => ids.Contains(row.Id), token, track: track));
        }
        return found.Where(row => row.IsLoadedKind(ClaimKind)).ToList();
    }

    public async Task<OLandOrder> Reserve(OLandOrder order, CancellationToken token)
    {
        var orderHolonId = OrderHolonId(order.Id);
        if (orderHolonId == Guid.Empty) throw new ArgumentException("An OLAND order needs a UUID identity.", nameof(order));
        try
        {
            return await store.Run(async unit =>
            {
                var existing = await FindRequest(unit, order.AvatarId, order.RequestId, token);
                if (existing != null)
                {
                    if (existing.Fingerprint != order.Fingerprint) throw Conflict("Idempotency key belongs to different purchase details.");
                    return existing;
                }
                // Only untouched quotes can time out without a payment-provider reconciliation.
                // Read once without tracking; a record is tracked (loaded again by identity) only where this unit changes it.
                var parcelRows = await ClaimRows(unit, order.ParcelIds, token, track: false);
                var related = parcelRows.Select(c => c.Str(nameof(OLandParcelClaim.OrderId))).Distinct(StringComparer.Ordinal).ToList();
                var candidates = new Dictionary<string, Holon>(StringComparer.Ordinal);
                foreach (var row in await OrdersOf(unit, order.AvatarId, token, track: false)) candidates[row.Id.ToString("D")] = row;
                foreach (var orderId in related)
                    if (!candidates.ContainsKey(orderId) && await FindOrder(unit, orderId, token) is { } other) candidates[orderId] = other;

                var released = new HashSet<string>(StringComparer.Ordinal);
                var takenOver = new HashSet<string>(order.ParcelIds, StringComparer.Ordinal);
                foreach (var row in candidates.Values.ToArray())
                {
                    var candidate = ToOrder(row);
                    if (candidate.State != "quoted" || candidate.ExpiresUtc > order.CreatedUtc) continue;
                    var holon = await unit.Find(row.Id, OrderKind, token) ?? throw Conflict("Order not found.");
                    // Decide again on the record this unit changes: a checkout may have started since the untracked read.
                    candidate = ToOrder(holon);
                    if (candidate.State != "quoted" || candidate.ExpiresUtc > order.CreatedUtc) continue;
                    candidate.State = "expired"; candidate.ActiveAvatar = null;
                    WriteOrder(holon, candidate);
                    unit.Update(holon);
                    released.Add(candidate.Id);
                }
                // An unpaid, unexpired order of this avatar blocks another reservation (one open order per avatar).
                if (candidates.Values.Any(h => h.Str(nameof(OLandOrder.AvatarId)) == order.AvatarId && !released.Contains(h.Id.ToString("D"))
                    && !string.IsNullOrEmpty(h.Str(nameof(OLandOrder.ActiveAvatar)))))
                    throw Conflict("A selected parcel is reserved/owned, or you already have an unpaid OLAND order.");

                var current = parcelRows.ToDictionary(c => c.Str(nameof(OLandParcelClaim.Id)), StringComparer.Ordinal);
                foreach (var parcel in order.ParcelIds)
                {
                    if (!current.TryGetValue(parcel, out var claimHolon))
                    {
                        var created = unit.New(ClaimKind, ClaimHolonId(parcel));
                        WriteClaim(created, new OLandParcelClaim { Id = parcel, OrderId = order.Id, AvatarId = order.AvatarId });
                        unit.Add(created);
                        continue;
                    }
                    var claim = ToClaim(claimHolon);
                    // A claim of an expired, unpaid quote passes to the new order in place (its unique key stays held, one claimant).
                    if (claim.Owned || !released.Contains(claim.OrderId))
                        throw Conflict("A selected parcel is reserved/owned, or you already have an unpaid OLAND order.");
                    var tracked = await unit.Find(claimHolon.Id, ClaimKind, token) ?? throw Conflict("A selected parcel is reserved/owned, or you already have an unpaid OLAND order.");
                    claim = ToClaim(tracked);
                    if (claim.Owned || !released.Contains(claim.OrderId))
                        throw Conflict("A selected parcel is reserved/owned, or you already have an unpaid OLAND order.");
                    claim.OrderId = order.Id; claim.AvatarId = order.AvatarId;
                    WriteClaim(tracked, claim);
                    unit.Update(tracked);
                }
                // Claims of an expired quote that this order does not reuse are released.
                foreach (string expired in released)
                    foreach (var stale in await ClaimsOfOrder(unit, expired, token, track: false))
                        if (!stale.Bool(nameof(OLandParcelClaim.Owned)) && !takenOver.Contains(stale.Str(nameof(OLandParcelClaim.Id))))
                        {
                            var stillHeld = await unit.Find(stale.Id, ClaimKind, token) ?? throw Conflict("A selected parcel is reserved/owned, or you already have an unpaid OLAND order.");
                            if (!stillHeld.Bool(nameof(OLandParcelClaim.Owned)) && stillHeld.Str(nameof(OLandParcelClaim.OrderId)) == expired) unit.Remove(stillHeld);
                        }

                var holonForOrder = unit.New(OrderKind, orderHolonId);
                WriteOrder(holonForOrder, order);
                unit.Add(holonForOrder);
                await unit.Commit(token);
                return order;
            }, token, Rules);
        }
        catch (HolonConflictException)
        {
            var replay = await FindRequest(order.AvatarId, order.RequestId, token);
            if (replay != null && replay.Fingerprint == order.Fingerprint) return replay;
            throw Conflict("A selected parcel is reserved/owned, or you already have an unpaid OLAND order.");
        }
    }

    public Task<bool> Transition(string id, string from, string to, CancellationToken token)
        => Change(id, token, o => o.State == from, o => o.State = to);

    public async Task AttachStripe(string id, string session, string url, CancellationToken token)
    {
        if (!await Change(id, token, o => o.State == "checkout_starting" && (o.StripeSessionId == null || o.StripeSessionId == session),
            o => { o.StripeSessionId = session; o.CheckoutUrl = url; }))
            throw Conflict("Checkout session identity changed.");
    }

    /// <summary>Claims the one mint submission, and only for an order whose payment receipt and every parcel's ownership
    /// are on record.</summary>
    public Task<bool> BeginMint(string id, CancellationToken token)
        => store.Run(async unit =>
        {
            var holon = await FindOrder(unit, id, token);
            if (holon == null) return false;
            var order = ToOrder(holon);
            if (order.State != "paid" || order.MintState != "not_started" || string.IsNullOrEmpty(order.PaymentIdentity)) return false;
            var receipt = await unit.Find(ReceiptHolonId(order.PaymentIdentity), ReceiptKind, token);
            if (receipt == null || receipt.Str("OrderId") != id) return false;
            var owned = (await ClaimsOfOrder(unit, id, token)).Where(c => c.Bool(nameof(OLandParcelClaim.Owned)))
                .Select(c => c.Str(nameof(OLandParcelClaim.Id))).ToHashSet(StringComparer.Ordinal);
            if (order.ParcelIds.Count == 0 || !order.ParcelIds.All(owned.Contains)) return false;
            OLandMintRules.Start(order, DateTime.UtcNow);
            WriteOrder(holon, order);
            unit.Update(holon);
            await unit.Commit(token);
            return true;
        }, token, Rules);

    public Task<bool> ChangeMint(string id, Func<OLandOrder, bool> change, CancellationToken token)
        => store.Run(async unit =>
        {
            var holon = await FindOrder(unit, id, token);
            if (holon == null) return false;
            var order = ToOrder(holon);
            if (!change(order)) return false;
            WriteOrder(holon, order);
            unit.Update(holon);
            await unit.Commit(token);
            return true;
        }, token, Rules);

    /// <summary>A revision-checked change of one order when its current state satisfies <paramref name="when"/>; false when it does not.</summary>
    private Task<bool> Change(string id, CancellationToken token, Func<OLandOrder, bool> when, Action<OLandOrder> change)
        => store.Run(async unit =>
        {
            var holon = await FindOrder(unit, id, token);
            if (holon == null) return false;
            var order = ToOrder(holon);
            if (!when(order)) return false;
            change(order);
            WriteOrder(holon, order);
            unit.Update(holon);
            await unit.Commit(token);
            return true;
        }, token, Rules);

    public Task<OLandOrder> GrantPaid(string id, string paymentIdentity, DateTime paidUtc, CancellationToken token)
        => store.Run(async unit =>
        {
            var holon = await FindOrder(unit, id, token) ?? throw Conflict("Order not found.");
            var order = ToOrder(holon);
            if (order.State == "paid")
            {
                if (order.PaymentIdentity != paymentIdentity) throw Conflict("Order already has another payment.");
                return order;
            }
            if (order.State is not ("checkout_starting" or "payment_pending")) throw Conflict("Order cannot receive this payment in its current state.");
            var held = (await ClaimsOfOrder(unit, id, token, track: true)).Where(c => !c.Bool(nameof(OLandParcelClaim.Owned))).ToList();
            if (held.Count != order.ParcelIds.Count
                || !held.Select(c => c.Str(nameof(OLandParcelClaim.Id))).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(order.ParcelIds.OrderBy(x => x, StringComparer.Ordinal)))
                throw Conflict("The order no longer holds every selected parcel; payment requires reconciliation.");
            var receipt = await unit.Find(ReceiptHolonId(paymentIdentity), ReceiptKind, token);
            if (receipt != null && receipt.Str("OrderId") != id) throw Conflict("Payment has already been used for another order.");
            if (receipt == null)
            {
                receipt = unit.New(ReceiptKind, ReceiptHolonId(paymentIdentity));
                receipt.Set("PaymentIdentity", paymentIdentity); receipt.Set("OrderId", id); receipt.Set("PaidUtc", paidUtc);
                unit.Add(receipt);
            }
            foreach (var claimHolon in held)
            {
                var claim = ToClaim(claimHolon);
                claim.Owned = true;
                WriteClaim(claimHolon, claim);
                unit.Update(claimHolon);
            }
            order.State = "paid"; order.PaymentIdentity = paymentIdentity; order.PaidUtc = paidUtc; order.ActiveAvatar = null;
            WriteOrder(holon, order);
            unit.Update(holon);
            await unit.Commit(token);
            return order;
        }, token, Rules);

    public Task<bool> ExpireUnstarted(string id, DateTime nowUtc, CancellationToken token)
        => store.Run(async unit =>
        {
            var holon = await FindOrder(unit, id, token);
            if (holon == null) return false;
            var order = ToOrder(holon);
            if (order.State != "checkout_starting" || order.StripeSessionId != null || order.ExpiresUtc > nowUtc) return false;
            order.State = "expired"; order.ActiveAvatar = null;
            WriteOrder(holon, order);
            unit.Update(holon);
            foreach (var claim in await ClaimsOfOrder(unit, id, token, track: true))
                if (!claim.Bool(nameof(OLandParcelClaim.Owned))) unit.Remove(claim);
            await unit.Commit(token);
            return true;
        }, token, Rules);

    public Task<bool> Reverse(string id, string from, string to, bool releaseParcels, CancellationToken token)
        => store.Run(async unit =>
        {
            var holon = await FindOrder(unit, id, token);
            if (holon == null) return false;
            var order = ToOrder(holon);
            if (order.State != from) return false;
            // A parcel whose NFT was minted (or is being minted) stays held after a refund: the token still exists on chain until an
            // administrator revokes it, and releasing the parcel now would let someone else buy land that already has an owner.
            var release = releaseParcels && !OLandOrder.HoldsMintedToken(order.MintState);
            order.State = to;
            if (release)
            {
                order.ActiveAvatar = null;
                foreach (var claim in await ClaimsOfOrder(unit, id, token, track: true)) unit.Remove(claim);
            }
            WriteOrder(holon, order);
            unit.Update(holon);
            await unit.Commit(token);
            return true;
        }, token, Rules);

    public Task Expire(string id, string expectedState, CancellationToken token)
        => store.Run(async unit =>
        {
            var holon = await FindOrder(unit, id, token);
            if (holon == null) return true;
            var order = ToOrder(holon);
            if (order.State != expectedState) return true;
            order.State = "expired"; order.ActiveAvatar = null;
            WriteOrder(holon, order);
            unit.Update(holon);
            foreach (var claim in await ClaimsOfOrder(unit, id, token, track: true))
                if (!claim.Bool(nameof(OLandParcelClaim.Owned))) unit.Remove(claim);
            await unit.Commit(token);
            return true;
        }, token, Rules);
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.OLand;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OLand;

/// <summary>The shared Unity/web commerce boundary. Clients never decide area, price, payment status or ownership.</summary>
public sealed class OLandCommerceService
{
    private readonly OLandCommerceSettings settings;
    private readonly IOLandOrderStore store;
    private readonly IOLandPaymentGateway payments;
    private readonly IOLandNftIssuer issuer;
    private readonly Func<int, Task<int>> price;
    private readonly Func<IEnumerable<IOASISProvider>> providers;
    private readonly Func<DateTime> now;
    public OLandCommerceService(OLandCommerceSettings settings, IOLandOrderStore store, IOLandPaymentGateway payments,
        IOLandNftIssuer issuer, Func<int, Task<int>> price, Func<IEnumerable<IOASISProvider>> providers, Func<DateTime> now = null)
    {
        this.settings = settings; this.store = store; this.payments = payments; this.issuer = issuer;
        this.price = price; this.providers = providers; this.now = now ?? (() => DateTime.UtcNow);
    }
    public object Options() => new
    {
        Enabled = settings.Enabled, ParcelWidthMetres = 1, ParcelHeightMetres = 1, Currency = "usd",
        MaximumParcelsPerOrder = settings.MaximumParcelsPerOrder,
        PaymentMethods = new[] { new { Id = "stripe", Name = "Stripe / Card", Available = settings.Enabled && payments.StripeAvailable },
            new { Id = "blockchain", Name = "Blockchain wallet", Available = settings.Enabled && Chains().Any(c => NativeEnabled(c.ProviderType)) } },
        Chains = Chains(), DefaultProvider = "SolanaOASIS"
    };
    public sealed record ChainOption(string ProviderType, string Name, string ChainId, bool NativePaymentAvailable);
    public List<ChainOption> Chains() => providers().OfType<IOASISNFTProvider>()
        .Where(p => p.ProviderCapabilities?.Any(c => c.Value is ProviderCategory.Blockchain or ProviderCategory.EVMBlockchain) == true)
        .Select(p => p.ProviderType.Value.ToString()).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal)
        .Where(p => settings.Chains.ContainsKey(p))
        .Select(p => new ChainOption(p, p.EndsWith("OASIS", StringComparison.Ordinal) ? p[..^5] : p,
            settings.Chains[p].ChainId, NativeEnabled(p))).ToList();
    private bool NativeEnabled(string provider) => settings.Chains.TryGetValue(provider, out var chain) &&
        chain.NativePaymentEvidenceEnabled && providers().Any(p => p.ProviderType.Value.ToString() == provider && p is IOASISPaymentReceiptProvider) && !string.IsNullOrWhiteSpace(chain.TreasuryAddress) &&
        !string.IsNullOrWhiteSpace(chain.NativeSymbol) && !string.IsNullOrWhiteSpace(chain.NativeAmountUnit) &&
        chain.NativeDecimals >= 0 && chain.NativeDecimals <= 18;

    public async Task<object> Grid(double latitude, double longitude, int width, CancellationToken token)
    {
        var cells = OLandParcelGrid.Around(latitude, longitude, width);
        var claims = settings.Enabled ? await store.Claims(cells.Select(c => c.Id).ToArray(), token) : new Dictionary<string, OLandParcelClaim>();
        if (await ReleaseStaleHolds(claims.Values.Where(c => !c.Owned).Select(c => c.OrderId).Distinct().ToArray(), token))
            claims = await store.Claims(cells.Select(c => c.Id).ToArray(), token);
        return new { ParcelWidthMetres = 1, ParcelHeightMetres = 1, Parcels = cells.Select(c => new
        {
            c.Id, c.Boundary, c.WidthMetres, c.HeightMetres, c.AreaSquareMetres,
            Availability = !settings.Enabled ? "unavailable" : !claims.TryGetValue(c.Id, out var claim) ? "available" : claim.Owned ? "owned" : "reserved"
        }).ToArray() };
    }

    public async Task<OLandOrder> Quote(Guid actor, string idempotencyKey, OLandQuoteRequest request, CancellationToken token)
    {
        Enabled();
        if (actor == Guid.Empty || !Guid.TryParseExact(idempotencyKey, "D", out var requestId) || requestId == Guid.Empty)
            throw Error("OLAND_REQUEST_INVALID", "Authenticated avatar and UUID Idempotency-Key required.");
        if (settings.MaximumParcelsPerOrder < 1 || settings.MaximumParcelsPerOrder > 1024 || settings.QuoteMinutes < 1 || settings.QuoteMinutes > 60)
            throw Error("OLAND_CONFIGURATION_INVALID", "OLAND quote limits are invalid.");
        if (request?.ParcelIds == null || request.ParcelIds.Count < 1 || request.ParcelIds.Count > settings.MaximumParcelsPerOrder ||
            request.ParcelIds.Distinct(StringComparer.Ordinal).Count() != request.ParcelIds.Count)
            throw Error("OLAND_SELECTION_INVALID", "Select distinct parcels within the order limit.");
        foreach (string parcel in request.ParcelIds) OLandParcelGrid.Parse(parcel);
        if (request.PaymentMethod is not ("stripe" or "blockchain") || !Chains().Any(c => c.ProviderType == request.ProviderType))
            throw Error("OLAND_METHOD_UNAVAILABLE", "Choose an available payment method and ownership chain.");
        Bounded(request.ReceivingWallet, 256, "Receiving wallet");
        Bounded(request.Email, 254, "Email");
        if (!MailAddress.TryCreate(request.Email, out var email) || email.Address != request.Email)
            throw Error("OLAND_FORM_INVALID", "Enter a valid email address.");
        Bounded(request.IntendedUse, 2000, "Intended land use");
        if (request.PaymentMethod == "stripe" && !payments.StripeAvailable) throw Error("OLAND_STRIPE_UNAVAILABLE", "Card checkout is not configured.");
        if (request.PaymentMethod == "blockchain")
        {
            if (!NativeEnabled(request.ProviderType)) throw Error("OLAND_CHAIN_PAYMENT_UNAVAILABLE", "Verified native payments are unavailable for this chain; use card checkout if offered.");
            Bounded(request.PayingWallet, 256, "Paying wallet");
        }
        if (!Enum.TryParse<NFTStandardType>(settings.Chains[request.ProviderType].NftStandard, false, out var nftStandard) ||
            !Uri.TryCreate(settings.PublicApiBaseUrl, UriKind.Absolute, out var publicApi) || publicApi.Scheme != "https")
            throw Error("OLAND_CONFIGURATION_INVALID", "The ownership chain NFT standard and public metadata API must be configured before accepting payment.");
        var standardCheck = new NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager(actor)
            .IsNFTStandardTypeValid(nftStandard, Enum.Parse<ProviderType>(request.ProviderType));
        if (standardCheck.IsError) throw Error("OLAND_CONFIGURATION_INVALID", standardCheck.Message);
        string[] ids = request.ParcelIds.OrderBy(p => p, StringComparer.Ordinal).ToArray();
        string fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        { Actor = actor, ParcelIds = ids, request.PaymentMethod, request.ProviderType, request.ReceivingWallet, request.PayingWallet, request.Email, request.IntendedUse }))));
        var replay = await store.FindRequest(actor.ToString("D"), requestId.ToString("D"), token);
        if (replay != null)
        {
            if (replay.Fingerprint != fingerprint) throw Error("OLAND_CONFLICT", "Idempotency-Key belongs to different purchase details.");
            return replay;
        }
        int amountUsd = await price(ids.Length);
        if (amountUsd <= 0) throw Error("OLAND_PRICE_UNAVAILABLE", "A positive OLAND price is required.");
        var order = new OLandOrder
        {
            Id = Guid.NewGuid().ToString("D"), AvatarId = actor.ToString("D"), ActiveAvatar = actor.ToString("D"), RequestId = requestId.ToString("D"),
            Fingerprint = fingerprint, ParcelIds = ids.ToList(), AmountMinorUsd = checked((long)amountUsd * 100), AreaSquareMetres = ids.Length,
            PaymentMethod = request.PaymentMethod, ProviderType = request.ProviderType, ReceivingWallet = request.ReceivingWallet,
            PayingWallet = request.PayingWallet, Email = request.Email, IntendedUse = request.IntendedUse,
            NftStandard = nftStandard.ToString(), CreatedUtc = now(), ExpiresUtc = now().AddMinutes(settings.QuoteMinutes), ChainId = settings.Chains[request.ProviderType].ChainId
        };
        if (request.PaymentMethod == "blockchain") await payments.PrepareNative(order, token);
        // Unpaid holds that ran out of time must not block this quote: the buyer's own earlier order and the orders holding these parcels.
        var held = await store.Claims(ids, token);
        var candidates = held.Values.Where(c => !c.Owned).Select(c => c.OrderId).Concat((await store.List(order.AvatarId, null, 100, token)).Where(o => o.State is "quoted" or "checkout_starting" or "payment_pending").Select(o => o.Id)).Distinct().ToArray();
        await ReleaseStaleHolds(candidates, token);
        return await store.Reserve(order, token);
    }

    public async Task<object> PublicNftMetadata(string id, CancellationToken token)
    {
        var order = await store.Get(id, token);
        // An order that was paid and minted keeps serving its metadata while a dispute is open, and after a refund, so a token that exists on
        // chain never points at a missing document.
        if (order == null || !(order.State == "paid" || order.MintState == "minted" || (order.State is "disputed" or "refunded" && order.PaymentIdentity != null)))
            throw Error("OLAND_ORDER_NOT_FOUND", "Paid OLAND ownership metadata not found.");
        return new { name = "OLAND " + order.Id, symbol = "OLAND",
            description = order.ParcelIds.Count + " OLAND parcels, each 1 by 1 projected metre.",
            attributes = new[] { new { trait_type = "Area (square metres)", value = (object)order.AreaSquareMetres },
                new { trait_type = "Status", value = (object)(order.State is "refunded" or "disputed" ? order.State : "active") } },
            properties = new { grid = "WGS84 UTM v1", parcelIds = order.ParcelIds,
                boundaries = order.ParcelIds.Select(p => OLandParcelGrid.Parse(p).Boundary).ToArray() } };
    }

    public async Task<object> History(Guid actor, string beforeOrderId, int limit, CancellationToken token)
    {
        if (actor == Guid.Empty) throw Error("OLAND_ORDER_NOT_FOUND", "Authenticated avatar required.");
        var orders = await store.List(actor.ToString("D"), beforeOrderId, limit, token);
        return new { Orders = orders, NextCursor = orders.Count == limit ? orders.Last().Id : null };
    }

    public async Task<OLandOrder> BeginCheckout(Guid actor, string orderId, CancellationToken token)
    {
        Enabled();
        var order = await OwnedOrder(actor, orderId, token);
        if (order.State == "paid") return order;
        if (order.State == "quoted")
        {
            if (string.IsNullOrWhiteSpace(order.NftStandard)) throw Error("OLAND_QUOTE_REFRESH_REQUIRED", "Cancel this older quote and request a new one before payment.");
            if (order.ExpiresUtc <= now()) throw Error("OLAND_QUOTE_EXPIRED", "The quote expired. Request a new quote before paying.");
            if (!await store.Transition(order.Id, "quoted", order.PaymentMethod == "stripe" ? "checkout_starting" : "payment_pending", token))
                return await OwnedOrder(actor, orderId, token);
            order.State = order.PaymentMethod == "stripe" ? "checkout_starting" : "payment_pending";
        }
        if (order.PaymentMethod == "stripe" && order.State == "checkout_starting")
        {
            // A checkout that never got a session cannot start once its quote time has passed: it is released, not extended.
            if (order.StripeSessionId == null && order.ExpiresUtc <= now())
            {
                await store.ExpireUnstarted(order.Id, now(), token);
                throw Error("OLAND_QUOTE_EXPIRED", "The quote expired. Request a new quote before paying.");
            }
            var session = await payments.CreateStripe(order, token);
            try { await store.AttachStripe(order.Id, session.SessionId, session.Url, token); }
            catch (OLandCommerceException)
            {
                // The hold was released while the session was being created: close the session so it cannot be paid, then refuse.
                await payments.ExpireStripe(session.SessionId, CancellationToken.None);
                throw Error("OLAND_ORDER_CLOSED", "This order was released while its checkout was starting. Request a new quote.");
            }
            order.StripeSessionId = session.SessionId; order.CheckoutUrl = session.Url;
        }
        if (order.State is not ("checkout_starting" or "payment_pending")) throw Error("OLAND_ORDER_CLOSED", "This order cannot start checkout.");
        return order;
    }
    public async Task<OLandOrder> Status(Guid actor, string orderId, CancellationToken token)
    {
        var order = await OwnedOrder(actor, orderId, token);
        await ReleaseStaleHolds(new[] { order.Id }, token);
        return await store.Get(order.Id, token);
    }
    public async Task<OLandOrder> ConfirmNative(Guid actor, string orderId, string transaction, CancellationToken token)
    {
        Enabled();
        var order = await OwnedOrder(actor, orderId, token);
        if (order.State == "paid") return order;
        if (order.State != "payment_pending" || order.PaymentMethod != "blockchain") throw Error("OLAND_PAYMENT_NOT_EXPECTED", "This order is not awaiting a blockchain payment.");
        Bounded(transaction, 256, "Payment transaction ID");
        var payment = await payments.VerifyNative(order, transaction, token);
        return await store.GrantPaid(order.Id, payment.PaymentIdentity, payment.PaidUtc, token);
    }
    public async Task<OLandOrder> StripeNotification(string orderId, string sessionId, CancellationToken token)
    {
        var order = await store.Get(orderId, token) ?? throw Error("OLAND_ORDER_NOT_FOUND", "OLAND order not found.");
        if (order.PaymentMethod != "stripe" || (order.StripeSessionId != null && order.StripeSessionId != sessionId)) throw Error("OLAND_PAYMENT_IDENTITY_MISMATCH", "Stripe session does not match the order.");
        if (order.StripeSessionId == null) { await store.AttachStripe(order.Id, sessionId, null, token); order.StripeSessionId = sessionId; }
        var payment = await payments.VerifyStripe(order, token);
        if (payment.Status == "paid") return await store.GrantPaid(order.Id, payment.PaymentIdentity, payment.PaidUtc, token);
        if (payment.Status == "expired") await store.Expire(order.Id, "checkout_starting", token);
        else if (payment.Status is "refunded" or "disputed") await ApplyReversalBeforeGrant(order.Id, payment.Status, token);
        return await store.Get(order.Id, token);
    }
    /// <summary>
    /// A refunded or disputed card payment is recorded on its order. The order leaves "paid", so no further NFT is minted for it, and the
    /// parcels stay held by the order until an administrator decides whether to revoke the NFT. Returns null when the payment is not an OLAND payment.
    /// </summary>
    public async Task<OLandOrder> PaymentReversed(string paymentIntentId, string reason, CancellationToken token)
    {
        if (reason is not ("refunded" or "disputed" or "dispute_won")) throw Error("OLAND_REQUEST_INVALID", "Unknown payment reversal.");
        string orderId = await payments.OrderIdForPayment(paymentIntentId, token);
        if (orderId == null) return null;
        var order = await store.Get(orderId, token);
        if (order == null) return null;
        switch (reason)
        {
            // A full refund or a lost dispute releases the parcels; a dispute that is only open keeps them held. A partial refund never reaches
            // here: the order stays paid.
            case "refunded":
                if (!await store.Reverse(order.Id, "paid", "refunded", true, token) && !await store.Reverse(order.Id, "disputed", "refunded", true, token))
                    await ApplyReversalBeforeGrant(order.Id, "refunded", token);
                break;
            case "disputed":
                if (!await store.Reverse(order.Id, "paid", "disputed", false, token))
                    await ApplyReversalBeforeGrant(order.Id, "disputed", token);
                break;
            case "dispute_won":
                // A dispute the merchant won restores the order: paid again if it had been granted, otherwise back to waiting for its payment to
                // be verified (which grants it).
                if (order.State == "disputed")
                    await store.Reverse(order.Id, "disputed", order.PaymentIdentity != null ? "paid" : "checkout_starting", false, token);
                break;
        }
        return await store.Get(order.Id, token);
    }

    // A refund or dispute that arrives before the payment was granted (a late or failed completion delivery) is recorded on the order, so a
    // later read that sees the session as paid cannot grant it.
    private async Task ApplyReversalBeforeGrant(string orderId, string reason, CancellationToken token)
    {
        foreach (string from in new[] { "checkout_starting", "payment_pending" })
            if (await store.Reverse(orderId, from, reason, reason == "refunded", token)) return;
    }
    public async Task<OLandOrder> Fulfil(Guid actor, string id, CancellationToken token)
    {
        var order = await OwnedOrder(actor, id, token);
        if (order.State != "paid") throw Error("OLAND_PAYMENT_REQUIRED", "Verified payment is required before NFT issuance.");
        if (await store.BeginMint(id, token)) await DeliverParcels(id, token);
        return await store.Get(id, token);
    }

    /// <summary>For an administrator: sends only the parcels never sent or proven not minted.</summary>
    public async Task<OLandOrder> RetryMint(string id, CancellationToken token)
    {
        var order = await store.Get(id, token) ?? throw Error("OLAND_ORDER_NOT_FOUND", "Order not found.");
        if (!await store.ChangeMint(id, o => OLandMintRules.Retry(o, DateTime.UtcNow), token))
            throw Error("OLAND_MINT_NOTHING_TO_RETRY", "No parcel of this order can be sent again. Record the on-chain result of any unknown parcel first.");
        using (OASISCallerIdentity.ActFor(Guid.Parse(order.AvatarId)))
            await DeliverParcels(id, token);
        return await store.Get(id, token);
    }

    /// <summary>For an administrator: records what a check on chain found for an unknown parcel.</summary>
    public async Task<OLandOrder> RecordMintCheck(string id, string parcelId, string transactionId, CancellationToken token)
    {
        if (!string.IsNullOrWhiteSpace(transactionId)) Bounded(transactionId, 256, "Mint transaction ID");
        if (!await store.ChangeMint(id, o => OLandMintRules.RecordCheck(o, parcelId, transactionId, DateTime.UtcNow), token))
            throw Error("OLAND_MINT_CHECK_NOT_EXPECTED", "This parcel is not waiting for a check on chain.");
        return await store.Get(id, token);
    }

    // One parcel at a time, its result saved before the next, so a failure or crash never loses a mint that happened.
    private async Task DeliverParcels(string id, CancellationToken token)
    {
        var order = await store.Get(id, token);
        var attempt = order.MintAttempt;
        foreach (var parcel in order.ParcelMints.Where(p => p.State is "pending" or "not_minted").Select(p => p.ParcelId).ToList())
        {
            if (!await store.ChangeMint(id, o => OLandMintRules.BeginParcel(o, attempt, parcel, DateTime.UtcNow), token)) break;
            (string State, string TransactionId, string Message) result;
            try { result = await issuer.Mint(order, parcel, token); }
            catch (Exception ex)
            {
                await store.ChangeMint(id, o => OLandMintRules.SaveParcel(o, attempt, parcel, "unknown", null, ex.Message), CancellationToken.None);
                await store.ChangeMint(id, o => OLandMintRules.Finish(o, attempt), CancellationToken.None);
                throw;
            }
            // The chain may have accepted the mint: recording it must not depend on the caller still being connected.
            await store.ChangeMint(id, o => OLandMintRules.SaveParcel(o, attempt, parcel, result.State, result.TransactionId, result.Message), CancellationToken.None);
            if (result.State != "minted") break;
        }
        await store.ChangeMint(id, o => OLandMintRules.Finish(o, attempt), CancellationToken.None);
    }
    public async Task CancelQuote(Guid actor, string id, CancellationToken token)
    {
        var order = await OwnedOrder(actor, id, token);
        if (order.State != "quoted") throw Error("OLAND_PAYMENT_RECONCILIATION_REQUIRED", "An initiated payment must be reconciled before its reservation can be released.");
        await store.Expire(id, "quoted", token);
    }
    /// <summary>How long after a quote's deadline a native payment may still be confirmed before the held parcels are released.</summary>
    public static readonly TimeSpan NativeVerificationGrace = TimeSpan.FromHours(2);

    /// <summary>
    /// Every unpaid state has a deadline: a quote at its expiry, a card checkout with no session at the quote expiry, a native payment at
    /// expiry plus the verification window. A card checkout that has a session is released only after Stripe confirms the session is
    /// expired, and is granted instead when Stripe says it was paid. Returns true when any hold was released or settled.
    /// </summary>
    private async Task<bool> ReleaseStaleHolds(IReadOnlyCollection<string> orderIds, CancellationToken token)
    {
        bool changed = false;
        foreach (string orderId in orderIds)
        {
            var order = await store.Get(orderId, token);
            if (order == null) continue;
            var at = now();
            switch (order.State)
            {
                case "quoted" when order.ExpiresUtc <= at:
                    await store.Expire(order.Id, "quoted", token); changed = true; break;
                case "checkout_starting" when order.PaymentMethod == "stripe" && order.StripeSessionId == null && order.ExpiresUtc <= at:
                    changed |= await store.ExpireUnstarted(order.Id, at, token); break;
                case "checkout_starting" when order.PaymentMethod == "stripe" && order.StripeSessionId != null:
                    try
                    {
                        var payment = await payments.VerifyStripe(order, token);
                        if (payment.Status == "paid") { await store.GrantPaid(order.Id, payment.PaymentIdentity, payment.PaidUtc, token); changed = true; }
                        else if (payment.Status == "expired") { await store.Expire(order.Id, "checkout_starting", token); changed = true; }
                        else if (payment.Status is "refunded" or "disputed") { await ApplyReversalBeforeGrant(order.Id, payment.Status, token); changed = true; }
                    }
                    // Without a verified answer from Stripe the hold stays: it is never released on a guess.
                    catch (OLandCommerceException) { }
                    break;
                case "payment_pending" when order.ExpiresUtc + NativeVerificationGrace <= at:
                    await store.Expire(order.Id, "payment_pending", token); changed = true; break;
            }
        }
        return changed;
    }
    private async Task<OLandOrder> OwnedOrder(Guid actor, string id, CancellationToken token)
    {
        if (actor == Guid.Empty || !Guid.TryParseExact(id, "D", out _)) throw Error("OLAND_ORDER_NOT_FOUND", "Order not found.");
        var order = await store.Get(id, token);
        if (order == null || order.AvatarId != actor.ToString("D")) throw Error("OLAND_ORDER_NOT_FOUND", "Order not found.");
        return order;
    }
    private void Enabled() { if (!settings.Enabled) throw Error("OLAND_CHECKOUT_UNAVAILABLE", "OLAND checkout is not enabled on this service."); }
    private static void Bounded(string value, int maximum, string name)
    { if (string.IsNullOrWhiteSpace(value) || value.Length > maximum || value.Any(char.IsControl)) throw Error("OLAND_FORM_INVALID", name + " is required and must be within its supported length."); }
    private static OLandCommerceException Error(string code, string message) => new(code, message);
}

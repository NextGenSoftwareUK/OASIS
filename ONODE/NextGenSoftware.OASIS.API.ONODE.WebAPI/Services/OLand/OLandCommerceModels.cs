using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OLand;

public sealed class OLandQuoteRequest
{
    public List<string> ParcelIds { get; set; } = new();
    public string PaymentMethod { get; set; }
    public string ProviderType { get; set; }
    public string ReceivingWallet { get; set; }
    public string PayingWallet { get; set; }
    public string Email { get; set; }
    public string IntendedUse { get; set; }
}
public sealed class OLandPaymentRequest { public string TransactionId { get; set; } }
public sealed class OLandMintCheckRequest { public string TransactionId { get; set; } }
public sealed class OLandOrder
{
    public string Id { get; set; }
    public string AvatarId { get; set; }
    public string RequestId { get; set; }
    public string Fingerprint { get; set; }
    public string ActiveAvatar { get; set; }
    public List<string> ParcelIds { get; set; } = new();
    public long AmountMinorUsd { get; set; }
    public string Currency { get; set; } = "usd";
    public double AreaSquareMetres { get; set; }
    public string PaymentMethod { get; set; }
    public string ProviderType { get; set; }
    public string ReceivingWallet { get; set; }
    public string PayingWallet { get; set; }
    public string Email { get; set; }
    public string IntendedUse { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime ExpiresUtc { get; set; }
    public string State { get; set; } = "quoted";
    public string StripeSessionId { get; set; }
    public string CheckoutUrl { get; set; }
    public string PaymentIdentity { get; set; }
    public string TreasuryAddress { get; set; }
    public string NativeAmountRaw { get; set; }
    public string NativeSymbol { get; set; }
    public decimal? NativeUsdPrice { get; set; }
    public string NativePriceAssetId { get; set; }
    public string NativePriceSource { get; set; }
    public string NativePriceVersion { get; set; }
    public DateTime? NativePricePublishedUtc { get; set; }
    public DateTime? NativePriceFetchedUtc { get; set; }
    public string NativeAmountUnit { get; set; }
    public int NativeDecimals { get; set; }
    public string NftStandard { get; set; }
    public string ChainId { get; set; }
    public string PaymentMemo { get; set; }
    public DateTime? PaidUtc { get; set; }
    public string MintState { get; set; } = "not_started";
    /// <summary>True when a token exists, or may exist, for the order: its parcels must stay held after a refund until the token is revoked.</summary>
    public static bool HoldsMintedToken(string mintState) => mintState is "submitting" or "minted" or "needs_reconciliation";
    public string MintTransactionId { get; set; }
    public string MintMessage { get; set; }
    public string MintAttempt { get; set; }
    public DateTime? MintStartedUtc { get; set; }
    public List<OLandParcelMint> ParcelMints { get; set; }
}
public sealed class OLandParcelClaim
{
    public string Id { get; set; }
    public string OrderId { get; set; }
    public string AvatarId { get; set; }
    public bool Owned { get; set; }
}
public sealed class OLandCommerceException : Exception
{
    public string Code { get; }
    public OLandCommerceException(string code, string message) : base(message) { Code = code; }
}
public interface IOLandOrderStore
{
    Task<OLandOrder> Get(string id, CancellationToken token);
    Task<List<OLandOrder>> List(string avatar, string beforeOrderId, int limit, CancellationToken token);
    Task<List<OLandOrder>> PendingMint(CancellationToken token);
    Task<OLandOrder> FindRequest(string avatar, string request, CancellationToken token);
    Task<Dictionary<string, OLandParcelClaim>> Claims(IReadOnlyList<string> parcels, CancellationToken token);
    Task<OLandOrder> Reserve(OLandOrder order, CancellationToken token);
    Task<bool> Transition(string id, string from, string to, CancellationToken token);
    Task AttachStripe(string id, string session, string url, CancellationToken token);
    Task<OLandOrder> GrantPaid(string id, string paymentIdentity, DateTime paidUtc, CancellationToken token);
    Task Expire(string id, string expectedState, CancellationToken token);
    /// <summary>Releases a card checkout that never got a Stripe session, only while it is still "checkout_starting", has no session and its
    /// quote time has passed. Attaching a session and releasing are exclusive on the order record. Returns whether the hold was released.</summary>
    Task<bool> ExpireUnstarted(string id, DateTime nowUtc, CancellationToken token);
    /// <summary>Moves an order from one state to a reversed state (refunded, disputed) in one step; <paramref name="releaseParcels"/> also frees its
    /// parcel claims. Returns false when the order was not in the expected state.</summary>
    Task<bool> Reverse(string id, string from, string to, bool releaseParcels, CancellationToken token);
    Task<bool> BeginMint(string id, CancellationToken token);
    /// <summary>A revision-checked change of an order's delivery (see OLandMintRules); false when the rule refused it.</summary>
    Task<bool> ChangeMint(string id, Func<OLandOrder, bool> change, CancellationToken token);
}
public interface IOLandPaymentGateway
{
    bool StripeAvailable { get; }
    Task<(string SessionId, string Url)> CreateStripe(OLandOrder order, CancellationToken token);
    /// <summary>The state of the order's card payment: "paid", "pending", "expired", or after a payment was taken "refunded" or "disputed".
    /// Provider transport failures are reported as OLAND_PAYMENT_UNAVAILABLE.</summary>
    Task<(string Status, string PaymentIdentity, DateTime PaidUtc)> VerifyStripe(OLandOrder order, CancellationToken token);
    /// <summary>Expires a Stripe session that was created for an order that can no longer use it. Best effort.</summary>
    Task ExpireStripe(string sessionId, CancellationToken token);
    /// <summary>The OLAND order a card payment (Stripe payment intent) was taken for, or null when it is not an OLAND payment.</summary>
    Task<string> OrderIdForPayment(string paymentIntentId, CancellationToken token);
    Task PrepareNative(OLandOrder order, CancellationToken token);
    Task<(string PaymentIdentity, DateTime PaidUtc)> VerifyNative(OLandOrder order, string transaction, CancellationToken token);
}
public interface IOLandNftIssuer
{
    /// <summary>Mints one parcel. State is "minted", "not_minted" (refused before any provider call) or "unknown".</summary>
    Task<(string State, string TransactionId, string Message)> Mint(OLandOrder order, string parcelId, CancellationToken token);
}

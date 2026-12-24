using System;
using System.Collections.Generic;
using System.Linq;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OLand;

/// <summary>One parcel's delivery. State: pending (never sent), submitting, minted, not_minted (proven) or unknown.</summary>
public sealed class OLandParcelMint
{
    public string ParcelId { get; set; }
    public string State { get; set; } = "pending";
    public string TransactionId { get; set; }
    public string Message { get; set; }
}

/// <summary>Rules for changing an order's delivery. Each returns false to leave the order as it is. A parcel is only ever
/// sent when it was never sent or is proven not minted.</summary>
public static class OLandMintRules
{
    /// <summary>After this long a "submitting" order is treated as interrupted.</summary>
    public static readonly TimeSpan Stale = TimeSpan.FromMinutes(15);

    public static void Start(OLandOrder order, DateTime nowUtc)
    {
        order.MintState = "submitting";
        order.MintAttempt = Guid.NewGuid().ToString("N");
        order.MintStartedUtc = nowUtc;
        // An order delivered before parcels were recorded has an unknown result for every parcel.
        order.ParcelMints ??= new List<OLandParcelMint>();
        if (order.ParcelMints.Count == 0)
            order.ParcelMints = order.ParcelIds.Select(id => new OLandParcelMint { ParcelId = id }).ToList();
    }

    public static bool Interrupted(OLandOrder order, DateTime nowUtc) =>
        order.MintState == "submitting" && (order.MintStartedUtc == null || nowUtc - order.MintStartedUtc > Stale);

    private static bool Reconcilable(OLandOrder order, DateTime nowUtc) =>
        order.State == "paid" && (order.MintState == "needs_reconciliation" || Interrupted(order, nowUtc));

    private static void Recover(OLandOrder order)
    {
        if (order.ParcelMints == null || order.ParcelMints.Count == 0)
            order.ParcelMints = order.ParcelIds.Select(id => new OLandParcelMint { ParcelId = id, State = "unknown" }).ToList();
        foreach (var parcel in order.ParcelMints.Where(p => p.State == "submitting")) parcel.State = "unknown";
    }

    public static bool Retry(OLandOrder order, DateTime nowUtc)
    {
        if (!Reconcilable(order, nowUtc)) return false;
        Recover(order);
        if (!order.ParcelMints.Any(p => p.State is "pending" or "not_minted")) return false;
        Start(order, nowUtc);
        return true;
    }

    public static bool BeginParcel(OLandOrder order, string attempt, string parcelId, DateTime nowUtc)
    {
        var parcel = order.ParcelMints?.FirstOrDefault(p => p.ParcelId == parcelId);
        if (order.State != "paid" || order.MintState != "submitting" || order.MintAttempt != attempt || parcel == null || parcel.State is not ("pending" or "not_minted"))
            return false;
        parcel.State = "submitting";
        order.MintStartedUtc = nowUtc; // A long delivery is not an interrupted one.
        return true;
    }

    public static bool SaveParcel(OLandOrder order, string attempt, string parcelId, string state, string transactionId, string message)
    {
        var parcel = order.ParcelMints?.FirstOrDefault(p => p.ParcelId == parcelId);
        // A transaction id is always worth recording, even from an attempt that has since been taken over.
        if (parcel == null || parcel.State == "minted" || (state != "minted" && order.MintAttempt != attempt)) return false;
        parcel.State = state; parcel.TransactionId = transactionId; parcel.Message = message;
        Summarise(order);
        return true;
    }

    public static bool Finish(OLandOrder order, string attempt)
    {
        if (order.MintAttempt != attempt || order.MintState != "submitting") return false;
        order.MintState = "needs_reconciliation";
        Summarise(order);
        return true;
    }

    /// <summary>Records what a check on chain found for an unknown parcel: its transaction id, or that nothing was minted.</summary>
    public static bool RecordCheck(OLandOrder order, string parcelId, string transactionId, DateTime nowUtc)
    {
        if (!Reconcilable(order, nowUtc)) return false;
        Recover(order);
        var parcel = order.ParcelMints.FirstOrDefault(p => p.ParcelId == parcelId);
        if (parcel == null || parcel.State != "unknown") return false;
        parcel.State = string.IsNullOrWhiteSpace(transactionId) ? "not_minted" : "minted";
        parcel.TransactionId = string.IsNullOrWhiteSpace(transactionId) ? null : transactionId.Trim();
        parcel.Message = "Recorded after a check on chain.";
        order.MintState = "needs_reconciliation";
        Summarise(order);
        return true;
    }

    private static void Summarise(OLandOrder order)
    {
        if (order.ParcelMints.All(p => p.State == "minted"))
        {
            order.MintState = "minted";
            order.MintTransactionId = order.ParcelMints[0].TransactionId;
            order.MintMessage = "OLAND NFTs issued for the paid parcel order.";
        }
        else if (order.MintState == "needs_reconciliation")
            order.MintMessage = "Land ownership is paid; NFT delivery needs reconciliation. " +
                order.ParcelMints.Count(p => p.State == "minted") + " of " + order.ParcelMints.Count + " parcels minted.";
    }
}

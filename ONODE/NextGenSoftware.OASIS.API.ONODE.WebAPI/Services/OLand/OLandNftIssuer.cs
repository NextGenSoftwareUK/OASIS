using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.Utilities;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OLand;

public sealed class OLandNftIssuer(OLandCommerceSettings settings) : IOLandNftIssuer
{
    public async Task<(string State, string TransactionId, string Message)> Mint(OLandOrder order, string parcelId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (order.State != "paid" || order.PaidUtc == null || string.IsNullOrWhiteSpace(order.PaymentIdentity))
            throw new OLandCommerceException("OLAND_PAYMENT_REQUIRED", "Only a verified paid order can issue land NFTs.");
        var result = await new NFTManager(Guid.Parse(order.AvatarId)).MintPaidOrderNftAsync(new MintWeb4NFTRequest
        {
            NumberToMint = 1,
            NFTStandardType = new EnumValue<NFTStandardType>(Enum.Parse<NFTStandardType>(order.NftStandard)),
            NFTOffChainMetaType = new EnumValue<NFTOffChainMetaType>(NFTOffChainMetaType.ExternalJSONURL),
            JSONMetaDataURL = settings.PublicApiBaseUrl.TrimEnd('/') + "/oland/nft-metadata/" + order.Id,
            Title = "OLAND " + order.Id, Description = "Parcel " + parcelId + ", 1x1 metre.", Symbol = "OLAND",
            MintedByAvatarId = Guid.Parse(order.AvatarId), SendToAddressAfterMinting = order.ReceivingWallet,
            OnChainProvider = new EnumValue<ProviderType>(Enum.Parse<ProviderType>(order.ProviderType)),
            OffChainProvider = new EnumValue<ProviderType>(ProviderManager.Instance.CurrentStorageProviderType.Value),
            MemoText = "oland:" + order.Id + ":" + parcelId,
            MetaData = new Dictionary<string, string> { { "olandOrderId", order.Id }, { "olandParcelIds", JsonSerializer.Serialize(new[] { parcelId }) },
                { "olandParcelAreaSquareMetres", "1" }, { "olandPaymentIdentity", order.PaymentIdentity } }
        });
        string transaction = result.Result?.Web3NFTs?.FirstOrDefault()?.MintTransactionHash;
        if (!result.IsError && !string.IsNullOrWhiteSpace(transaction)) return ("minted", transaction, "Minted.");
        // Only refusals raised before any provider call prove nothing was minted; anything else needs a check on chain.
        bool refused = result.ErrorCode is NFTManager.MintRequiresWizardErrorCode or NFTManager.MintQuantityOutOfRangeErrorCode;
        return (refused ? "not_minted" : "unknown", null, result.Message);
    }
}

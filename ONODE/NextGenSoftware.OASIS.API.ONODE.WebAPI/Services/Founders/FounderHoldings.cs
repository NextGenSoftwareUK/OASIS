using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Common;
using Solnet.Wallet;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Founders;

/// <summary>One Founders NFT the shop sold. Only the shop's server-to-server call creates these.</summary>
public sealed class FounderNft
{
    public string MintAddress { get; set; }
    public Subscription.FounderTier Tier { get; set; }
    public string Network { get; set; }
    public string OrderId { get; set; }
    /// <summary>The one avatar this NFT gives its allowance to.</summary>
    public Guid HolderAvatarId { get; set; }
    public Guid UsedByAvatarId { get; set; }
    public string UsedMonth { get; set; }
}

/// <summary>The mint addresses sold in one tier on one network, so no tier can be sold past its supply.</summary>
public sealed class FounderSold
{
    public List<string> Mints { get; set; } = new();
}

/// <summary>An avatar's proven wallets and the Founders NFTs it has claimed with them.</summary>
public sealed class FounderHolder
{
    public string Nonce { get; set; }
    public DateTime NonceExpiresUtc { get; set; }
    public List<string> Wallets { get; set; } = new();
    public List<string> Mints { get; set; } = new();
}

/// <summary>Records changed one at a time under a revision check. A null record to save leaves the stored one as it is.</summary>
public interface IFounderRecords
{
    Task<OASISResult<TResult>> UpdateAsync<TRecord, TResult>(string kind, string key,
        Func<TRecord, (TRecord Save, OASISResult<TResult> Answer)> decide) where TRecord : class;
}

/// <summary>Who owns an NFT on chain now; null when it is burnt. Throws when the chain cannot be asked.</summary>
public interface INftOwners
{
    Task<string> OwnerOfAsync(string mintAddress);
}

/// <summary>
/// Founders holdings: an avatar holds one when it has proven control of a wallet by signing our challenge, that wallet owns
/// an NFT on chain now, and the NFT is on the list of those the shop sold. Names, images and metadata prove nothing.
/// </summary>
public sealed class FounderHoldings
{
    private const string NftKind = "founderNft";
    private const string HolderKind = "founderHolder";
    private const string SoldKind = "founderSold";
    private static readonly TimeSpan ChallengeLifetime = TimeSpan.FromMinutes(5);

    /// <summary>The sale itself is wrong (bad input, or it conflicts with the recorded one); sending it again cannot work.</summary>
    public const string SaleRefusedCode = "FOUNDER_SALE_REFUSED";

    public const string CannotCheckMessage =
        "We couldn't check your Founders NFT on chain, so your Founders allowance wasn't used. Please try again.";

    private readonly IFounderRecords records;
    private readonly INftOwners owners;
    private readonly Func<DateTime> clock;

    public FounderHoldings(IFounderRecords records, INftOwners owners, Func<DateTime> utcNow = null)
    {
        this.records = records ?? throw new ArgumentNullException(nameof(records));
        this.owners = owners ?? throw new ArgumentNullException(nameof(owners));
        clock = utcNow ?? (() => DateTime.UtcNow);
    }

    /// <summary>The published supply of each tier.</summary>
    public static int Supply(Subscription.FounderTier tier) => tier switch
    {
        Subscription.FounderTier.Genesis => 20,
        Subscription.FounderTier.CoreBuilder => 50,
        _ => 100
    };

    public async Task<OASISResult<bool>> RecordSaleAsync(string orderId, string mintAddress, Subscription.FounderTier tier, string network)
    {
        if (string.IsNullOrWhiteSpace(orderId) || !IsAddress(mintAddress) || !Enum.IsDefined(tier) || network is not ("mainnet" or "devnet"))
            return RefuseSale("An orderId, a mint address, a known tier and a network (mainnet or devnet) are required.");

        // A mint already on the list takes no new place; a new one must fit in its tier first.
        var known = await ReadAsync<FounderNft>(NftKind, mintAddress);
        if (known.IsError)
            return Refuse<bool>(known.Message);
        if (known.Result == null)
        {
            var place = await records.UpdateAsync<FounderSold, bool>(SoldKind, $"{network}:{tier}", sold =>
            {
                sold ??= new FounderSold();
                if (sold.Mints.Contains(mintAddress))
                    return (null, new OASISResult<bool>(true));
                if (sold.Mints.Count >= Supply(tier))
                    return (null, RefuseSale($"All {Supply(tier)} places in this tier are already recorded."));
                sold.Mints.Add(mintAddress);
                return (sold, new OASISResult<bool>(true));
            });
            if (place.IsError)
                return place;
        }

        return await records.UpdateAsync<FounderNft, bool>(NftKind, mintAddress, stored =>
        {
            if (stored == null)
                return (new FounderNft { MintAddress = mintAddress, Tier = tier, Network = network, OrderId = orderId }, new OASISResult<bool>(true));
            return stored.OrderId == orderId && stored.Tier == tier && stored.Network == network
                ? (null, new OASISResult<bool>(false))
                : (null, RefuseSale("This mint address is already recorded with a different order, tier or network."));
        });
    }

    private static OASISResult<bool> RefuseSale(string message)
    {
        var refused = Refuse<bool>(message);
        refused.ErrorCode = SaleRefusedCode;
        return refused;
    }

    /// <summary>The message a wallet must sign. It names the avatar, works once and expires.</summary>
    public async Task<OASISResult<string>> ChallengeAsync(Guid avatarId)
    {
        string nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        return await records.UpdateAsync<FounderHolder, string>(HolderKind, avatarId.ToString("D"), stored =>
        {
            var holder = stored ?? new FounderHolder();
            holder.Nonce = nonce;
            holder.NonceExpiresUtc = clock() + ChallengeLifetime;
            return (holder, new OASISResult<string>(Message(avatarId, nonce)));
        });
    }

    public Task<OASISResult<bool>> ProveWalletAsync(Guid avatarId, string address, string signatureBase64)
    {
        if (!IsAddress(address) || string.IsNullOrWhiteSpace(signatureBase64))
            return Task.FromResult(Refuse<bool>("A wallet address and its signature of the challenge are required."));

        return records.UpdateAsync<FounderHolder, bool>(HolderKind, avatarId.ToString("D"), holder =>
        {
            if (holder?.Nonce == null || holder.NonceExpiresUtc <= clock())
                return (null, Refuse<bool>("Ask for a new challenge: there is none, or it has expired."));

            byte[] signature = new byte[64];
            if (!Convert.TryFromBase64String(signatureBase64, signature, out int length) || length != 64
                || !new PublicKey(address).Verify(Encoding.UTF8.GetBytes(Message(avatarId, holder.Nonce)), signature))
                return (null, Refuse<bool>("The signature does not match this wallet and challenge."));

            holder.Nonce = null;
            if (!holder.Wallets.Contains(address))
                holder.Wallets.Add(address);
            return (holder, new OASISResult<bool>(true));
        });
    }

    /// <summary>Gives the allowance of a sold NFT to this avatar, if one of its proven wallets owns it now.</summary>
    public async Task<OASISResult<Subscription.FounderTier>> ClaimAsync(Guid avatarId, string mintAddress)
    {
        var holder = await ReadAsync<FounderHolder>(HolderKind, avatarId.ToString("D"));
        if (holder.IsError)
            return Refuse<Subscription.FounderTier>(holder.Message);
        var nft = await ReadAsync<FounderNft>(NftKind, mintAddress);
        if (nft.IsError)
            return Refuse<Subscription.FounderTier>(nft.Message);
        if (nft.Result == null)
            return Refuse<Subscription.FounderTier>("This NFT is not one the Founders shop sold.");

        string owner;
        try { owner = await owners.OwnerOfAsync(mintAddress); }
        catch (Exception) { return Refuse<Subscription.FounderTier>(CannotCheckMessage); }
        if (owner == null || holder.Result == null || !holder.Result.Wallets.Contains(owner))
            return Refuse<Subscription.FounderTier>("None of the wallets you have proven owns this NFT now.");

        var taken = await records.UpdateAsync<FounderNft, Subscription.FounderTier>(NftKind, mintAddress, stored =>
        {
            stored.HolderAvatarId = avatarId;
            return (stored, new OASISResult<Subscription.FounderTier>(stored.Tier));
        });
        if (taken.IsError)
            return taken;

        var listed = await records.UpdateAsync<FounderHolder, bool>(HolderKind, avatarId.ToString("D"), stored =>
        {
            if (stored.Mints.Contains(mintAddress))
                return (null, new OASISResult<bool>(true));
            stored.Mints.Add(mintAddress);
            return (stored, new OASISResult<bool>(true));
        });
        return listed.IsError ? Refuse<Subscription.FounderTier>(listed.Message) : taken;
    }

    /// <summary>The best tier this avatar holds now, or null. Ownership is asked of the chain every time, so a sold NFT stops
    /// counting. An NFT another avatar has already used this month counts for its new holder from next month.</summary>
    public async Task<OASISResult<Subscription.FounderTier?>> TierAsync(Guid avatarId)
    {
        var holder = await ReadAsync<FounderHolder>(HolderKind, avatarId.ToString("D"));
        if (holder.IsError)
            return Refuse<Subscription.FounderTier?>(CannotCheckMessage);
        if (holder.Result == null || holder.Result.Mints.Count == 0)
            return new OASISResult<Subscription.FounderTier?>((Subscription.FounderTier?)null);

        string month = clock().ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var claimed = new List<FounderNft>();
        foreach (string mint in holder.Result.Mints)
        {
            var nft = await ReadAsync<FounderNft>(NftKind, mint);
            if (nft.IsError)
                return Refuse<Subscription.FounderTier?>(CannotCheckMessage);
            if (nft.Result != null && CountsFor(nft.Result, avatarId, month))
                claimed.Add(nft.Result);
        }

        bool unchecked_ = false;
        // FounderTier is declared best first.
        foreach (FounderNft nft in claimed.OrderBy(item => item.Tier))
        {
            string owner;
            try { owner = await owners.OwnerOfAsync(nft.MintAddress); }
            catch (Exception) { unchecked_ = true; continue; }
            if (owner == null || !holder.Result.Wallets.Contains(owner))
                continue;

            var used = await records.UpdateAsync<FounderNft, bool>(NftKind, nft.MintAddress, stored =>
            {
                if (!CountsFor(stored, avatarId, month))
                    return (null, new OASISResult<bool>(false));
                if (stored.UsedByAvatarId == avatarId && stored.UsedMonth == month)
                    return (null, new OASISResult<bool>(true));
                stored.UsedByAvatarId = avatarId;
                stored.UsedMonth = month;
                return (stored, new OASISResult<bool>(true));
            });
            if (used.IsError)
                return Refuse<Subscription.FounderTier?>(CannotCheckMessage);
            if (used.Result)
                return new OASISResult<Subscription.FounderTier?>(nft.Tier);
        }

        return unchecked_
            ? Refuse<Subscription.FounderTier?>(CannotCheckMessage)
            : new OASISResult<Subscription.FounderTier?>((Subscription.FounderTier?)null);
    }

    private static bool CountsFor(FounderNft nft, Guid avatarId, string month) =>
        nft.HolderAvatarId == avatarId && !(nft.UsedMonth == month && nft.UsedByAvatarId != avatarId);

    public static string Message(Guid avatarId, string nonce) =>
        $"OASIS Founders wallet proof. Sign to show this wallet is yours.\nAvatar: {avatarId:D}\nNonce: {nonce}";

    private Task<OASISResult<T>> ReadAsync<T>(string kind, string key) where T : class =>
        records.UpdateAsync<T, T>(kind, key, stored => (null, new OASISResult<T>(stored)));

    private static bool IsAddress(string value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length is >= 32 and <= 44
        && value.All(c => "123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz".Contains(c));

    private static OASISResult<T> Refuse<T>(string message) => new() { IsError = true, ErrorCount = 1, Message = message };
}

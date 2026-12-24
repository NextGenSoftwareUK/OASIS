using System;
using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;

/// <summary>A wallet's private key and recovery phrase, encrypted or not, go only to the avatar who owns the wallet.
/// Wizards are no exception. Every transport asks here.</summary>
public static class WalletSecrets
{
    /// <summary>Set on a request once it has been shown to be about the caller's own wallets.</summary>
    public const string OwnWalletsItem = "OASIS.OwnWallets";

    private static readonly IHttpContextAccessor Http = new HttpContextAccessor();

    public static Guid CallerId => Http.HttpContext?.Items["Avatar"] is IAvatar caller ? caller.Id : Guid.Empty;

    public static bool OwnWallets => Http.HttpContext?.Items.ContainsKey(OwnWalletsItem) == true;

    public static bool IsSecret(string property) =>
        string.Equals(property, nameof(IProviderWallet.PrivateKey), StringComparison.OrdinalIgnoreCase) ||
        string.Equals(property, nameof(IProviderWallet.SecretRecoveryPhrase), StringComparison.OrdinalIgnoreCase);

    public static bool IsCaller(Guid avatarId) =>
        Http.HttpContext?.Items["Avatar"] is IAvatar caller && caller.Id != Guid.Empty && caller.Id == avatarId;

    public static bool MayShow(IProviderWallet wallet)
    {
        var context = Http.HttpContext;
        if (context == null) return false;
        if (context.Items.ContainsKey(OwnWalletsItem)) return true;
        return context.Items["Avatar"] is IAvatar caller && caller.Id != Guid.Empty && wallet.AvatarId == caller.Id;
    }
}

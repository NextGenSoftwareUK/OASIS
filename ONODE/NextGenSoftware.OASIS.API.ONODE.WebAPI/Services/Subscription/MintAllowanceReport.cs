using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

/// <summary>What the signed-in avatar may still mint this month. Wizards are not limited.</summary>
public sealed class MintAllowanceReport
{
    public bool Unlimited { get; init; }
    public MintAllowanceView Normal { get; init; }
    public MintAllowanceView Compressed { get; init; }

    public static async Task<OASISResult<MintAllowanceReport>> ForAsync(IAvatar avatar)
    {
        if (avatar == null || avatar.Id == Guid.Empty)
            return Refuse("Unauthorized. Send a valid JWT in the Authorization: Bearer header (authenticate first).");
        if (avatar.AvatarType?.Value == AvatarType.Wizard)
            return new OASISResult<MintAllowanceReport>(new MintAllowanceReport { Unlimited = true });
        if (NFTManager.MintAllowance == null)
            return Refuse("Mint allowances are not available on this server.");

        var normal = await NFTManager.MintAllowance.GetAsync(avatar.Id, MintMeter.Normal);
        if (normal.IsError)
            return Refuse(normal.Message);
        var compressed = await NFTManager.MintAllowance.GetAsync(avatar.Id, MintMeter.Compressed);
        if (compressed.IsError)
            return Refuse(compressed.Message);
        return new OASISResult<MintAllowanceReport>(new MintAllowanceReport { Normal = normal.Result, Compressed = compressed.Result });
    }

    private static OASISResult<MintAllowanceReport> Refuse(string message) => new() { IsError = true, ErrorCount = 1, Message = message };
}

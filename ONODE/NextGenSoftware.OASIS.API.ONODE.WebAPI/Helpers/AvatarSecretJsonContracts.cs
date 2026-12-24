using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Helpers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;

/// <summary>Applies <see cref="ReplySecrets"/> to the JSON this host writes. The verification token is not covered on
/// purpose: AvatarManager hides it (and the password, refresh tokens and key material) from every avatar it returns unless a
/// caller asks for it, and only the register route asks, for a Wizard or a permitted programmatic sign-up.</summary>
public static class AvatarSecretJsonContracts
{
    public static void Configure(JsonSerializerOptions options) => ReplySecrets.ConfigureJson(options, WalletSecrets.MayShow);
}

using System;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;

/// <summary>Never write an avatar's stored password hash or its reset token into a JSON response. Only serialization is
/// suppressed: request binding, storage and authentication still see the full avatar. The verification token is not in
/// this list on purpose: AvatarManager hides it (and the password, refresh tokens and key material) from every avatar it
/// returns unless a caller asks for it, and only the register route asks, for a Wizard or a permitted programmatic
/// sign-up. So the avatar's own verificationToken property is how that route returns it. Saved AI provider keys
/// (<see cref="SavedProviderKeys"/>) are left out of every MetaData written, whoever is asking.</summary>
public static class AvatarSecretJsonContracts
{
    private static readonly string[] SecretProperties = { "Password", "ResetToken" };

    public static void Configure(JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.TypeInfoResolver = (options.TypeInfoResolver ?? new DefaultJsonTypeInfoResolver())
            .WithAddedModifier(type =>
            {
                if (type.Kind != JsonTypeInfoKind.Object) return;

                foreach (var property in type.Properties)
                {
                    if (string.Equals(property.Name, "MetaData", StringComparison.OrdinalIgnoreCase) && property.Get is { } get)
                        property.Get = value => SavedProviderKeys.Without(get(value));
                }

                if (typeof(IProviderWallet).IsAssignableFrom(type.Type))
                    foreach (var property in type.Properties)
                        if (WalletSecrets.IsSecret(property.Name))
                            property.ShouldSerialize = static (wallet, _) => WalletSecrets.MayShow((IProviderWallet)wallet);

                if (!typeof(IAvatar).IsAssignableFrom(type.Type)) return;
                foreach (var property in type.Properties)
                {
                    foreach (var secret in SecretProperties)
                    {
                        if (string.Equals(property.Name, secret, StringComparison.OrdinalIgnoreCase))
                            property.ShouldSerialize = static (_, _) => false;
                    }
                }
            });
    }
}

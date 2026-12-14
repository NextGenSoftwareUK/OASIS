using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Helpers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;

/// <summary>WEB4 JSON responses follow the Core avatar contract (<see cref="AvatarJsonContracts"/>), whoever reads them,
/// the avatar themselves and Wizards included: an avatar never carries its password hash, reset or verification token,
/// stored refresh credentials or wallet key material, and the JWT and refresh token appear only on the sign-in or refresh
/// response that issued them. Only serialization is affected: request binding, storage and authentication still see the
/// full avatar.</summary>
public static class AvatarSecretJsonContracts
{
    public static void Configure(JsonSerializerOptions options) => AvatarJsonContracts.Configure(options);

    /// <summary>For WEB4 code that writes JSON itself (the gRPC lookups that answer with a JSON avatar).</summary>
    public static JsonSerializerOptions Options { get; } = AvatarJsonContracts.CreateOptions();
}

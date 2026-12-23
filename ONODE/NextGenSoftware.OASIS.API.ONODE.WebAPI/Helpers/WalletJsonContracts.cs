using System;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;

/// <summary>Binds the wallet wire contract (<see cref="IProviderWallet"/>) in request bodies, such as the
/// "save wallets" routes' <c>Dictionary&lt;ProviderType, List&lt;IProviderWallet&gt;&gt;</c>. Without it System.Text.Json
/// cannot create an interface and those requests fail before the action runs. Payloads never select a CLR type:
/// every wallet binds as a <see cref="ProviderWallet"/> through the interface's own properties, so serialization of
/// responses is unchanged.</summary>
public static class WalletJsonContracts
{
    public static void Configure(JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.TypeInfoResolver = (options.TypeInfoResolver ?? new DefaultJsonTypeInfoResolver())
            .WithAddedModifier(static type =>
            {
                if (type.Type == typeof(IProviderWallet) && type.Kind == JsonTypeInfoKind.Object)
                    type.CreateObject = static () => new ProviderWallet();
            });
    }
}

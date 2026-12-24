using System.Threading.Tasks;
using Google.Protobuf;
using HotChocolate.Resolvers;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Security
{
    /// <summary>Applies <see cref="ReplySecrets"/> to every gRPC reply. REST is handled by
    /// <see cref="Helpers.AvatarSecretJsonContracts"/>.</summary>
    public static class SavedProviderKeyReplies
    {
        public static void Remove(IMessage message) =>
            ReplySecrets.CleanMessage(message, Helpers.WalletSecrets.CallerId, Helpers.WalletSecrets.OwnWallets);
    }

    /// <summary>Applies <see cref="ReplySecrets"/> to every GraphQL field: text and dictionaries it resolves to, and the
    /// password and wallet key fields of the objects it walks.</summary>
    public sealed class SavedProviderKeyFieldMiddleware
    {
        private readonly FieldDelegate _next;

        public SavedProviderKeyFieldMiddleware(FieldDelegate next) => _next = next;

        public async Task InvokeAsync(IMiddlewareContext context)
        {
            await _next(context);
            context.Result = ReplySecrets.CleanValue(context.Result, Helpers.WalletSecrets.CallerId, Helpers.WalletSecrets.OwnWallets);

            if (context.Parent<object>() is IAvatar && ReplySecrets.IsNeverReturned(context.Selection.Field.Name))
                context.Result = null;

            if (Helpers.WalletSecrets.IsSecret(context.Selection.Field.Name) &&
                context.Parent<object>() is IProviderWallet wallet && !Helpers.WalletSecrets.MayShow(wallet))
                context.Result = null;
        }
    }
}

using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using Google.Protobuf;
using HotChocolate.Resolvers;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Security
{
    /// <summary>Takes saved AI provider keys out of gRPC replies, whether they sit in a map or in JSON text.
    /// REST is handled by <see cref="Helpers.AvatarSecretJsonContracts"/>.</summary>
    public static class SavedProviderKeyReplies
    {
        public static void Remove(IMessage message)
        {
            foreach (var field in message.Descriptor.Fields.InFieldNumberOrder())
            {
                var value = field.Accessor.GetValue(message);

                if (field.IsMap && value is IDictionary map)
                {
                    foreach (var key in map.Keys.Cast<object>().ToList())
                    {
                        if (key is string name && SavedProviderKeys.IsSavedKey(name)) map.Remove(key);
                        else if (map[key] is IMessage child) Remove(child);
                        else if (map[key] is string text) map[key] = SavedProviderKeys.RemoveFromJson(text);
                    }
                }
                else if (field.IsRepeated && value is IList list)
                {
                    for (var i = 0; i < list.Count; i++)
                    {
                        if (list[i] is IMessage child) Remove(child);
                        else if (list[i] is string text) list[i] = SavedProviderKeys.RemoveFromJson(text);
                    }
                }
                else if (value is string text)
                {
                    var clean = SavedProviderKeys.RemoveFromJson(text);
                    if (!ReferenceEquals(clean, text)) field.Accessor.SetValue(message, clean);
                }
                else if (value is IMessage child)
                {
                    Remove(child);
                }
            }
        }
    }

    /// <summary>Takes saved AI provider keys out of any GraphQL field that resolves to a dictionary, and another avatar's
    /// wallet keys out of any wallet field.</summary>
    public sealed class SavedProviderKeyFieldMiddleware
    {
        private readonly FieldDelegate _next;

        public SavedProviderKeyFieldMiddleware(FieldDelegate next) => _next = next;

        public async Task InvokeAsync(IMiddlewareContext context)
        {
            await _next(context);
            context.Result = SavedProviderKeys.Without(context.Result);

            if (Helpers.WalletSecrets.IsSecret(context.Selection.Field.Name) &&
                context.Parent<object>() is IProviderWallet wallet && !Helpers.WalletSecrets.MayShow(wallet))
                context.Result = null;
        }
    }
}

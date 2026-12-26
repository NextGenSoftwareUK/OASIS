using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Messaging;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Messaging
{
    /// <summary>Keeps push subscriptions as holons on the active storage providers, found by an owner meta key.</summary>
    public sealed class HolonPushSubscriptionStore : IPushSubscriptionStore
    {
        internal const string EntityTypeKey = OwnedRecordTypes.EntityTypeKey;
        internal const string EntityValue = OwnedRecordTypes.MessagingPushSubscription;
        internal const string PayloadKey = "messagingPushSubscriptionPayload";
        internal const string OwnerPrefix = "messagingPushSubscriptionOwner:";

        private readonly Func<HolonManager> _holonsFactory;
        /// <summary>The manager is resolved on use: it needs the booted storage providers, which do not exist yet at startup.</summary>
        public HolonPushSubscriptionStore(Func<HolonManager> holons) => _holonsFactory = holons ?? throw new ArgumentNullException(nameof(holons));
        private HolonManager _holons => _holonsFactory();

        public async Task<OASISResult<MessagingPushSubscription>> SaveAsync(MessagingPushSubscription s)
        {
            var result = new OASISResult<MessagingPushSubscription>();
            var holon = new Holon { Id = s.Id, Name = $"Messaging push subscription {s.Id}" };
            holon.MetaData ??= new Dictionary<string, object>();
            holon.MetaData[EntityTypeKey] = EntityValue;
            holon.MetaData[OwnerPrefix + s.AvatarId] = "1";
            holon.MetaData[PayloadKey] = JsonConvert.SerializeObject(s);
            var save = await _holons.SaveSystemRecordAsync(holon, s.AvatarId);
            if (save == null || save.IsError)
            {
                OASISErrorHandling.HandleError(ref result, $"Could not save the push subscription: {save?.Message}", save?.Exception);
                return result;
            }
            result.Result = s;
            return result;
        }

        public async Task<OASISResult<List<MessagingPushSubscription>>> ListAsync(Guid avatarId)
        {
            var result = new OASISResult<List<MessagingPushSubscription>>();
            var load = await _holons.LoadHolonsByMetaDataAsync(OwnerPrefix + avatarId, "1", loadChildren: false, recursive: false, systemRead: true);
            if (load == null || load.IsError || load.Result == null)
            {
                OASISErrorHandling.HandleError(ref result, $"Could not load push subscriptions: {load?.Message ?? "No load result was returned."}", load?.Exception);
                return result;
            }
            try
            {
                result.Result = load.Result.Where(h => !h.IsDeleted && IsSubscription(h)).Select(Deserialize)
                    .Where(s => s.AvatarId == avatarId).OrderBy(s => s.CreatedAt).ToList();
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"A stored push subscription is invalid: {ex.Message}", ex);
            }
            return result;
        }

        public async Task<OASISResult<bool>> DeleteAsync(Guid avatarId, Guid subscriptionId)
        {
            var result = new OASISResult<bool>();
            var load = await _holons.LoadHolonAsync(subscriptionId, loadChildren: false, recursive: false);
            var found = load != null && !load.IsError && load.Result != null && IsSubscription(load.Result) && Deserialize(load.Result).AvatarId == avatarId;
            if (!found)
            {
                OASISErrorHandling.HandleError(ref result, $"Push subscription {subscriptionId} was not found.");
                return result;
            }
            var delete = await _holons.DeleteSystemRecordAsync(subscriptionId, avatarId);
            if (delete == null || delete.IsError)
            {
                OASISErrorHandling.HandleError(ref result, $"Could not delete the push subscription: {delete?.Message}", delete?.Exception);
                return result;
            }
            result.Result = true;
            return result;
        }

        private static bool IsSubscription(IHolon h) => h?.MetaData != null && h.MetaData.TryGetValue(EntityTypeKey, out var v)
            && string.Equals(v?.ToString(), EntityValue, StringComparison.Ordinal);

        private static MessagingPushSubscription Deserialize(IHolon h) =>
            h.MetaData.TryGetValue(PayloadKey, out var v) && !string.IsNullOrWhiteSpace(v?.ToString())
                ? JsonConvert.DeserializeObject<MessagingPushSubscription>(v.ToString())
                : throw new InvalidOperationException($"Push subscription holon {h.Id} has no payload.");
    }
}

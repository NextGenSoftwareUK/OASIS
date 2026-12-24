using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Grpc.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Grpc;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.GrpcServices
{
    public class MessagingGrpcService : MessagingService.MessagingServiceBase
    {
        public override async Task<JsonResponse> GetMessages(GetMessagesRequest request, ServerCallContext context)
        {
            try
            {
                var avatarId = Helpers.AuthenticatedRequestAvatar.RequireId(context.GetHttpContext());
                var result = await MessagingManager.Instance.GetMessagesAsync(avatarId, request.Limit, request.Offset);
                return result.IsError
                    ? new JsonResponse { IsError = true, Message = result.Message }
                    : new JsonResponse { Json = JsonSerializer.Serialize(result.Result) };
            }
            catch (Exception ex) { return new JsonResponse { IsError = true, Message = ex.Message }; }
        }

        public override async Task<JsonResponse> GetConversation(GetConversationRequest request, ServerCallContext context)
        {
            try
            {
                var avatarId = Helpers.AuthenticatedRequestAvatar.RequireId(context.GetHttpContext());
                if (!Guid.TryParse(request.OtherAvatarId, out var otherAvatarId)) return new JsonResponse { IsError = true, Message = "Invalid other avatar ID." };
                var result = await MessagingManager.Instance.GetConversationAsync(avatarId, otherAvatarId, request.Limit, request.Offset);
                return result.IsError
                    ? new JsonResponse { IsError = true, Message = result.Message }
                    : new JsonResponse { Json = JsonSerializer.Serialize(result.Result) };
            }
            catch (Exception ex) { return new JsonResponse { IsError = true, Message = ex.Message }; }
        }

        public override async Task<JsonResponse> PublishDeviceKey(PublishDeviceKeyGrpcRequest request, ServerCallContext context)
        {
            try
            {
                if (!Guid.TryParse(request.DeviceId, out var deviceId))
                    return new JsonResponse { IsError = true, Message = "Invalid device ID." };
                // The key is published for the authenticated caller; the request has no avatar field.
                var avatarId = Helpers.AuthenticatedRequestAvatar.RequireId(context.GetHttpContext());
                var result = await MessagingManager.Instance.PublishDeviceKeyAsync(avatarId,
                    new PublishDeviceKeyRequest { DeviceId = deviceId, PublicKey = request.PublicKey });
                return result.IsError
                    ? new JsonResponse { IsError = true, Message = result.Message }
                    : new JsonResponse { Json = JsonSerializer.Serialize(result.Result) };
            }
            catch (Exception ex) { return new JsonResponse { IsError = true, Message = ex.Message }; }
        }

        public override async Task<JsonResponse> GetDeviceKeys(GetDeviceKeysRequest request, ServerCallContext context)
        {
            if (!Guid.TryParse(request.AvatarId, out var avatarId))
                return new JsonResponse { IsError = true, Message = "Invalid avatar ID." };
            var result = await MessagingManager.Instance.GetDeviceKeysAsync(avatarId);
            return result.IsError
                ? new JsonResponse { IsError = true, Message = result.Message }
                : new JsonResponse { Json = JsonSerializer.Serialize(result.Result) };
        }

        public override async Task<JsonResponse> LookupDeviceKeys(LookupDeviceKeysRequest request, ServerCallContext context)
        {
            var avatarIds = new System.Collections.Generic.List<Guid>();
            foreach (var value in request.AvatarIds)
            {
                if (!Guid.TryParse(value, out var avatarId))
                    return new JsonResponse { IsError = true, Message = "Invalid avatar ID." };
                avatarIds.Add(avatarId);
            }
            var result = await MessagingManager.Instance.GetDeviceKeysForAvatarsAsync(avatarIds);
            return result.IsError
                ? new JsonResponse { IsError = true, Message = result.Message }
                : new JsonResponse { Json = JsonSerializer.Serialize(result.Result) };
        }

        public override async Task<OASISGrpcResponse> RevokeDeviceKey(RevokeDeviceKeyRequest request, ServerCallContext context)
        {
            try
            {
                if (!Guid.TryParse(request.DeviceId, out var deviceId))
                    return new OASISGrpcResponse { IsError = true, Message = "Invalid device ID." };
                var avatarId = Helpers.AuthenticatedRequestAvatar.RequireId(context.GetHttpContext());
                var result = await MessagingManager.Instance.RevokeDeviceKeyAsync(avatarId, deviceId);
                return result.IsError ? new OASISGrpcResponse { IsError = true, Message = result.Message } : new OASISGrpcResponse();
            }
            catch (Exception ex) { return new OASISGrpcResponse { IsError = true, Message = ex.Message }; }
        }

        public override async Task<JsonResponse> GetNotifications(GetNotificationsRequest request, ServerCallContext context)
        {
            try
            {
                var avatarId = Helpers.AuthenticatedRequestAvatar.RequireId(context.GetHttpContext());
                var result = await MessagingManager.Instance.GetNotificationsAsync(avatarId, request.Limit, request.Offset);
                return result.IsError
                    ? new JsonResponse { IsError = true, Message = result.Message }
                    : new JsonResponse { Json = JsonSerializer.Serialize(result.Result) };
            }
            catch (Exception ex) { return new JsonResponse { IsError = true, Message = ex.Message }; }
        }

        public override async Task<OASISGrpcResponse> SendMessage(SendMessageRequest request, ServerCallContext context)
        {
            try
            {
                if (!Guid.TryParse(request.ToAvatarId, out var toId)) return new OASISGrpcResponse { IsError = true, Message = "Invalid to avatar ID." };
                // The sender is always the authenticated caller; the request has no sender field.
                var fromId = Helpers.AuthenticatedRequestAvatar.RequireId(context.GetHttpContext());
                NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Messaging.MessagingPushService.EnsureSubscribed(MessagingManager.Instance);
                var result = await MessagingManager.Instance.SendMessageToAvatarAsync(fromId, toId, request.Content);
                return result.IsError ? new OASISGrpcResponse { IsError = true, Message = result.Message } : new OASISGrpcResponse();
            }
            catch (Exception ex) { return new OASISGrpcResponse { IsError = true, Message = ex.Message }; }
        }

        public override async Task<OASISGrpcResponse> MarkMessagesAsRead(MarkMessagesAsReadRequest request, ServerCallContext context)
        {
            try
            {
                var avatarId = Helpers.AuthenticatedRequestAvatar.RequireId(context.GetHttpContext());
                var messageIds = new List<Guid>();
                foreach (var idStr in request.MessageIds)
                    if (Guid.TryParse(idStr, out var g)) messageIds.Add(g);
                var result = await MessagingManager.Instance.MarkMessagesAsReadAsync(avatarId, messageIds);
                return result.IsError ? new OASISGrpcResponse { IsError = true, Message = result.Message } : new OASISGrpcResponse();
            }
            catch (Exception ex) { return new OASISGrpcResponse { IsError = true, Message = ex.Message }; }
        }

        public override async Task<OASISGrpcResponse> MarkNotificationsAsRead(MarkNotificationsAsReadRequest request, ServerCallContext context)
        {
            try
            {
                var avatarId = Helpers.AuthenticatedRequestAvatar.RequireId(context.GetHttpContext());
                var notificationIds = new List<Guid>();
                foreach (var idStr in request.NotificationIds)
                    if (Guid.TryParse(idStr, out var g)) notificationIds.Add(g);
                var result = await MessagingManager.Instance.MarkNotificationsAsReadAsync(avatarId, notificationIds);
                return result.IsError ? new OASISGrpcResponse { IsError = true, Message = result.Message } : new OASISGrpcResponse();
            }
            catch (Exception ex) { return new OASISGrpcResponse { IsError = true, Message = ex.Message }; }
        }

        private static async Task ActivateProviderIfSpecifiedAsync(string providerType, bool setGlobally)
        {
            if (string.IsNullOrWhiteSpace(providerType)) return;
            if (!System.Enum.TryParse<ProviderType>(providerType, true, out var pt)) return;
            if (pt == ProviderType.Default || pt == ProviderType.None) return;
            await OASISBootLoader.OASISBootLoader.GetAndActivateStorageProviderAsync(pt, null, false, setGlobally);
        }

        private static T ParseEnum<T>(string value, T defaultValue) where T : struct, System.Enum
        {
            if (string.IsNullOrWhiteSpace(value)) return defaultValue;
            return System.Enum.TryParse<T>(value, true, out var result) ? result : defaultValue;
        }
    }
}

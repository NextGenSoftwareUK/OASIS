using System;
using System.Text.Json;
using System.Threading.Tasks;
using Grpc.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Grpc;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.GrpcServices
{
    public class EggsGrpcService : EggsService.EggsServiceBase
    {
        public override async Task<JsonResponse> GetAllEggs(GetAllEggsRequest request, ServerCallContext context)
        {
            try
            {
                if (!Guid.TryParse(request.AvatarId, out var avatarId))
                    return new JsonResponse { IsError = true, Message = "Invalid avatar ID." };
                if (!Helpers.AuthenticatedRequestAvatar.IsCaller(context.GetHttpContext(), avatarId))
                    return new JsonResponse { IsError = true, Message = "The avatar id must be the signed-in avatar." };
                var result = await EggsManager.Instance.GetAllEggsAsync(avatarId);
                return result.IsError
                    ? new JsonResponse { IsError = true, Message = result.Message }
                    : new JsonResponse { Json = JsonSerializer.Serialize(result.Result) };
            }
            catch (Exception ex) { return new JsonResponse { IsError = true, Message = ex.Message }; }
        }

        public override async Task<JsonResponse> GetCurrentEggQuests(GetCurrentEggQuestsRequest request, ServerCallContext context)
        {
            try
            {
                if (!Guid.TryParse(request.AvatarId, out var avatarId))
                    return new JsonResponse { IsError = true, Message = "Invalid avatar ID." };
                if (!Helpers.AuthenticatedRequestAvatar.IsCaller(context.GetHttpContext(), avatarId))
                    return new JsonResponse { IsError = true, Message = "The avatar id must be the signed-in avatar." };
                var result = await EggsManager.Instance.GetCurrentEggQuestsAsync(avatarId);
                return result.IsError
                    ? new JsonResponse { IsError = true, Message = result.Message }
                    : new JsonResponse { Json = JsonSerializer.Serialize(result.Result) };
            }
            catch (Exception ex) { return new JsonResponse { IsError = true, Message = ex.Message }; }
        }

        public override async Task<JsonResponse> GetEggQuestLeaderboard(GetEggQuestLeaderboardRequest request, ServerCallContext context)
        {
            try
            {
                if (!Guid.TryParse(request.AvatarId, out var avatarId))
                    return new JsonResponse { IsError = true, Message = "Invalid avatar ID." };
                if (!Helpers.AuthenticatedRequestAvatar.IsCaller(context.GetHttpContext(), avatarId))
                    return new JsonResponse { IsError = true, Message = "The avatar id must be the signed-in avatar." };
                var result = await EggsManager.Instance.GetCurrentEggQuestLeaderboardAsync(avatarId);
                return result.IsError
                    ? new JsonResponse { IsError = true, Message = result.Message }
                    : new JsonResponse { Json = JsonSerializer.Serialize(result.Result) };
            }
            catch (Exception ex) { return new JsonResponse { IsError = true, Message = ex.Message }; }
        }

        public override async Task<JsonResponse> HatchEgg(HatchEggRequest request, ServerCallContext context)
        {
            try
            {
                if (!Guid.TryParse(request.AvatarId, out var avatarId)) return new JsonResponse { IsError = true, Message = "Invalid avatar ID." };
                if (!Helpers.AuthenticatedRequestAvatar.IsCaller(context.GetHttpContext(), avatarId))
                    return new JsonResponse { IsError = true, Message = "The avatar id must be the signed-in avatar." };
                if (!Guid.TryParse(request.EggId, out var eggId)) return new JsonResponse { IsError = true, Message = "Invalid egg ID." };
                var result = await EggsManager.Instance.HatchEggAsync(avatarId, eggId);
                return result.IsError
                    ? new JsonResponse { IsError = true, Message = result.Message }
                    : new JsonResponse { Json = JsonSerializer.Serialize(result.Result) };
            }
            catch (Exception ex) { return new JsonResponse { IsError = true, Message = ex.Message }; }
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

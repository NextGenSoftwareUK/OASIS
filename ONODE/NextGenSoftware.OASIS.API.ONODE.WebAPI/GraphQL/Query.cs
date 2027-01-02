using System;
using System.Collections.Generic;
using System.Linq;
using HotChocolate;
using System.Threading;
using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Places;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Avatar;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.Core.Network;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL
{
    public class Query
    {
        [GraphQLName("placesNearby")]
        public async Task<PlacesGraphQlResult> PlacesNearby(string category, double latitude, double longitude,
            [Service] PlaceVisitService places, [Service] IHttpContextAccessor http, CancellationToken token)
        {
            Helpers.AuthenticatedRequestAvatar.RequireId(http.HttpContext);
            return PlacesGraphQlResult.From(await places.Nearby(category, latitude, longitude, token));
        }

        [GraphQLName("placesPresence")]
        public async Task<PlacesGraphQlResult> PlacesPresence([Service] PlaceVisitService places, [Service] IHttpContextAccessor http)
            => PlacesGraphQlResult.From(await places.Presence(Helpers.AuthenticatedRequestAvatar.RequireId(http.HttpContext)));

        [GraphQLName("placesVisits")]
        public async Task<PlacesGraphQlResult> PlacesVisits([Service] PlaceVisitService places, [Service] IHttpContextAccessor http,
            int offset = 0, int limit = 50)
            => PlacesGraphQlResult.From(await places.Visits(Helpers.AuthenticatedRequestAvatar.RequireId(http.HttpContext), offset, limit));

        private static AvatarManager AvatarManager => Program.AvatarManager;

        private static HolonManager CreateHolonManager()
        {
            var result = Task.Run(
                OASISBootLoader.OASISBootLoader.GetAndActivateDefaultStorageProviderAsync).Result;
            return new HolonManager(result.Result);
        }

        private static KeyManager CreateKeyManager()
        {
            var result = Task.Run(
                OASISBootLoader.OASISBootLoader.GetAndActivateDefaultStorageProviderAsync).Result;
            return new KeyManager(result.Result);
        }

        private static WalletManager CreateWalletManager()
        {
            var result = Task.Run(
                OASISBootLoader.OASISBootLoader.GetAndActivateDefaultStorageProviderAsync).Result;
            return new WalletManager(result.Result);
        }

        // ── Avatar ────────────────────────────────────────────────────────────────

        public async Task<IAvatar?> GetAvatarById(Guid id)
        {
            var result = await AvatarManager.LoadAvatarAsync(id);
            return result.IsError ? null : result.Result;
        }

        public async Task<IAvatar?> GetAvatarByUsername(string username)
        {
            var result = await AvatarManager.LoadAvatarAsync(username);
            return result.IsError ? null : result.Result;
        }

        public async Task<IAvatar?> GetAvatarByEmail(string email)
        {
            var result = await AvatarManager.LoadAvatarByEmailAsync(email);
            return result.IsError ? null : result.Result;
        }

        public async Task<IEnumerable<IAvatar>> GetAllAvatars()
        {
            var result = await AvatarManager.LoadAllAvatarsAsync();
            return result.IsError || result.Result == null
                ? Enumerable.Empty<IAvatar>()
                : result.Result;
        }

        public async Task<IEnumerable<string>> GetAllAvatarNames()
        {
            var result = await AvatarManager.LoadAllAvatarNamesAsync();
            return result.IsError || result.Result == null
                ? Enumerable.Empty<string>()
                : result.Result;
        }

        public async Task<IAvatarDetail?> GetAvatarDetailById(Guid id)
        {
            var result = await AvatarManager.LoadAvatarDetailAsync(id);
            return result.IsError ? null : result.Result;
        }

        public async Task<IAvatarDetail?> GetAvatarDetailByEmail(string email)
        {
            var result = await AvatarManager.LoadAvatarDetailByEmailAsync(email);
            return result.IsError ? null : result.Result;
        }

        public async Task<IAvatarDetail?> GetAvatarDetailByUsername(string username)
        {
            var result = await AvatarManager.LoadAvatarDetailByUsernameAsync(username);
            return result.IsError ? null : result.Result;
        }

        public async Task<IEnumerable<IAvatarDetail>> GetAllAvatarDetails()
        {
            var result = await AvatarManager.LoadAllAvatarDetailsAsync();
            return result.IsError || result.Result == null
                ? Enumerable.Empty<IAvatarDetail>()
                : result.Result;
        }

        // ── Karma ─────────────────────────────────────────────────────────────────

        public async Task<long> GetKarmaForAvatar(Guid avatarId)
        {
            var result = await AvatarManager.LoadAvatarDetailAsync(avatarId);
            return result.IsError ? 0 : (result.Result?.Karma ?? 0);
        }

        public IEnumerable<IKarmaAkashicRecord> GetKarmaAkashicRecords(Guid avatarId)
        {
            var result = AvatarManager.LoadAvatarDetail(avatarId);
            if (result.IsError || result.Result == null)
                return Enumerable.Empty<IKarmaAkashicRecord>();
            return result.Result.KarmaAkashicRecords ?? Enumerable.Empty<IKarmaAkashicRecord>();
        }

        public async Task<Dictionary<string, object>> GetKarmaStats(Guid avatarId)
        {
            var result = await KarmaManager.Instance.GetKarmaStatsAsync(avatarId);
            return result.IsError || result.Result == null ? new Dictionary<string, object>() : result.Result;
        }

        public async Task<IEnumerable<KarmaTransaction>> GetKarmaHistory(Guid avatarId, int limit = 50, int offset = 0)
        {
            var result = await KarmaManager.Instance.GetKarmaHistoryAsync(avatarId, limit, offset);
            return result.IsError || result.Result == null
                ? Enumerable.Empty<KarmaTransaction>()
                : result.Result;
        }

        // ── Holon ─────────────────────────────────────────────────────────────────

        public async Task<IHolon?> GetHolonById(Guid id)
        {
            var manager = CreateHolonManager();
            var result = await manager.LoadHolonAsync(id);
            return result.IsError ? null : result.Result;
        }

        // Wizard-only (ApiSurfaceAuthorization). The lists are read as the signed-in caller, like the REST data routes.
        public async Task<IEnumerable<IHolon>> GetAllHolons([Service] IHttpContextAccessor http, string holonType = "All")
        {
            var manager = CreateHolonManager();
            var ht = Enum.TryParse<HolonType>(holonType, true, out var parsed) ? parsed : HolonType.All;
            var result = await manager.LoadAllHolonsAsync(ht, avatarId: Helpers.AuthenticatedRequestAvatar.RequireId(http.HttpContext), includePublic: true);
            return result.IsError || result.Result == null
                ? Enumerable.Empty<IHolon>()
                : result.Result;
        }

        public async Task<IEnumerable<IHolon>> GetHolonsForParent([Service] IHttpContextAccessor http, Guid parentId, string holonType = "All")
        {
            var manager = CreateHolonManager();
            var ht = Enum.TryParse<HolonType>(holonType, true, out var parsed) ? parsed : HolonType.All;
            var result = await manager.LoadHolonsForParentAsync(parentId, ht, avatarId: Helpers.AuthenticatedRequestAvatar.RequireId(http.HttpContext), includePublic: true);
            return result.IsError || result.Result == null
                ? Enumerable.Empty<IHolon>()
                : result.Result;
        }

        // ── Search ────────────────────────────────────────────────────────────────

        public async Task<ISearchResults?> Search(Guid avatarId, bool searchOnlyForCurrentAvatar = false,
            [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor = null)
        {
            var parameters = new SearchParams
            {
                AvatarId = avatarId,
                SearchOnlyForCurrentAvatar = searchOnlyForCurrentAvatar
            };
            var result = await NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers.AuthenticatedSearchExecution
                .ExecuteAsync(httpContextAccessor?.HttpContext, parameters);
            if (result.IsError)
                throw new GraphQLException(ErrorBuilder.New().SetMessage(result.Message)
                    .SetCode(result.ErrorCode ?? "OASIS_SEARCH_FAILED").Build());
            return result.Result;
        }

        // ── Social ────────────────────────────────────────────────────────────────

        public async Task<IEnumerable<SocialPost>> GetSocialFeed(Guid avatarId, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
        {
            GraphQlCaller.Require(httpContextAccessor, avatarId);
            var result = await SocialManager.Instance.GetSocialFeedAsync(avatarId);
            return result.IsError || result.Result == null
                ? Enumerable.Empty<SocialPost>()
                : result.Result;
        }

        public async Task<IEnumerable<SocialProvider>> GetRegisteredSocialProviders(Guid avatarId, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
        {
            GraphQlCaller.Require(httpContextAccessor, avatarId);
            var result = await SocialManager.Instance.GetRegisteredProvidersAsync(avatarId);
            return result.IsError || result.Result == null
                ? Enumerable.Empty<SocialProvider>()
                : result.Result;
        }

        // ── Clan ──────────────────────────────────────────────────────────────────

        public async Task<IClan?> GetClan(Guid clanId)
        {
            var result = await ClanManager.Instance.LoadClanAsync(clanId);
            return result.IsError ? null : result.Result;
        }

        public async Task<IClan?> GetClanByName(string name)
        {
            var result = await ClanManager.Instance.LoadClanByNameAsync(name);
            return result.IsError ? null : result.Result;
        }

        public async Task<IEnumerable<IClan>> GetAllClans(Guid? ownerAvatarId = null)
        {
            var result = await ClanManager.Instance.ListClansAsync(ownerAvatarId);
            return result.IsError || result.Result == null
                ? Enumerable.Empty<IClan>()
                : result.Result;
        }

        public async Task<IEnumerable<Guid>> GetClanMembers(Guid clanId)
        {
            var result = await ClanManager.Instance.GetClanMembersAsync(clanId);
            return result.IsError || result.Result == null
                ? Enumerable.Empty<Guid>()
                : result.Result;
        }

        // ── Chat ──────────────────────────────────────────────────────────────────

        /// <summary>The authenticated caller's active sessions: there is no avatar argument to name anyone else.</summary>
        public async Task<IEnumerable<ChatSession>> GetActiveChatSessions([Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext)
        {
            var result = await ChatManager.Instance.GetActiveSessionsAsync(Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext));
            return result.IsError || result.Result == null
                ? Enumerable.Empty<ChatSession>()
                : result.Result;
        }

        /// <summary>History of a session the authenticated caller takes part in.</summary>
        public async Task<IEnumerable<ChatMessage>> GetChatHistory(string sessionId, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext, int limit = 50, int offset = 0)
        {
            var result = await ChatManager.Instance.GetChatHistoryAsync(sessionId, Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext), limit, offset);
            return result.IsError || result.Result == null
                ? Enumerable.Empty<ChatMessage>()
                : result.Result;
        }

        /// <summary>The authenticated caller's chat statistics.</summary>
        public async Task<Dictionary<string, object>> GetChatStats([Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext)
        {
            var result = await ChatManager.Instance.GetChatStatsAsync(Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext));
            return result.IsError || result.Result == null ? new Dictionary<string, object>() : result.Result;
        }

        // ── Messaging ─────────────────────────────────────────────────────────────

        /// <summary>The authenticated caller's messages: there is no avatar argument to name anyone else.</summary>
        public async Task<IEnumerable<Message>> GetMessages([Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext, int limit = 50, int offset = 0)
        {
            var result = await MessagingManager.Instance.GetMessagesAsync(Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext), limit, offset);
            return result.IsError || result.Result == null
                ? Enumerable.Empty<Message>()
                : result.Result;
        }

        /// <summary>The conversation between the authenticated caller and another avatar.</summary>
        public async Task<IEnumerable<Message>> GetConversation(Guid otherAvatarId, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext, int limit = 50, int offset = 0)
        {
            var result = await MessagingManager.Instance.GetConversationAsync(Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext), otherAvatarId, limit, offset);
            return result.IsError || result.Result == null
                ? Enumerable.Empty<Message>()
                : result.Result;
        }

        public async Task<IEnumerable<MessagingDeviceKey>> GetDeviceKeys(Guid avatarId)
        {
            var result = await MessagingManager.Instance.GetDeviceKeysAsync(avatarId);
            return result.IsError || result.Result == null
                ? Enumerable.Empty<MessagingDeviceKey>()
                : result.Result;
        }

        /// <summary>The authenticated caller's notifications: there is no avatar argument to name anyone else.</summary>
        public async Task<IEnumerable<Notification>> GetNotifications([Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext, int limit = 20, int offset = 0)
        {
            var result = await MessagingManager.Instance.GetNotificationsAsync(Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext), limit, offset);
            return result.IsError || result.Result == null
                ? Enumerable.Empty<Notification>()
                : result.Result;
        }

        // ── Files ─────────────────────────────────────────────────────────────────

        public async Task<IEnumerable<StoredFile>> GetAllFiles(Guid avatarId)
        {
            var result = await FilesManager.Instance.GetAllFilesForAvatarAsync(avatarId);
            return result.IsError || result.Result == null
                ? Enumerable.Empty<StoredFile>()
                : result.Result;
        }

        public async Task<StoredFile?> GetFileMetadata(Guid avatarId, Guid fileId)
        {
            var result = await FilesManager.Instance.GetFileMetadataAsync(avatarId, fileId);
            return result.IsError ? null : result.Result;
        }

        // ── Gifts ─────────────────────────────────────────────────────────────────

        public async Task<IEnumerable<Gift>> GetAllGifts(Guid avatarId)
        {
            var result = await GiftsManager.Instance.GetAllGiftsAsync(avatarId);
            return result.IsError || result.Result == null
                ? Enumerable.Empty<Gift>()
                : result.Result;
        }

        public async Task<IEnumerable<GiftTransaction>> GetGiftHistory(Guid avatarId, int limit = 50, int offset = 0)
        {
            var result = await GiftsManager.Instance.GetGiftHistoryAsync(avatarId, limit, offset);
            return result.IsError || result.Result == null
                ? Enumerable.Empty<GiftTransaction>()
                : result.Result;
        }

        public async Task<Dictionary<string, object>> GetGiftStats(Guid avatarId)
        {
            var result = await GiftsManager.Instance.GetGiftStatsAsync(avatarId);
            return result.IsError || result.Result == null ? new Dictionary<string, object>() : result.Result;
        }

        // ── Eggs ──────────────────────────────────────────────────────────────────

        public async Task<IEnumerable<Egg>> GetAllEggs(Guid avatarId, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
        {
            GraphQlCaller.Require(httpContextAccessor, avatarId);
            var result = await EggsManager.Instance.GetAllEggsAsync(avatarId);
            return result.IsError || result.Result == null
                ? Enumerable.Empty<Egg>()
                : result.Result;
        }

        public async Task<IEnumerable<EggQuest>> GetCurrentEggQuests(Guid avatarId, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
        {
            GraphQlCaller.Require(httpContextAccessor, avatarId);
            var result = await EggsManager.Instance.GetCurrentEggQuestsAsync(avatarId);
            return result.IsError || result.Result == null
                ? Enumerable.Empty<EggQuest>()
                : result.Result;
        }

        public async Task<IEnumerable<EggQuestLeaderboard>> GetEggQuestLeaderboard(Guid avatarId, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
        {
            GraphQlCaller.Require(httpContextAccessor, avatarId);
            var result = await EggsManager.Instance.GetCurrentEggQuestLeaderboardAsync(avatarId);
            return result.IsError || result.Result == null
                ? Enumerable.Empty<EggQuestLeaderboard>()
                : result.Result;
        }

        // ── Video ─────────────────────────────────────────────────────────────────

        public async Task<IEnumerable<VideoCall>> GetActiveCalls(Guid avatarId)
        {
            var result = await VideoManager.Instance.GetActiveCallsAsync(avatarId);
            return result.IsError || result.Result == null
                ? Enumerable.Empty<VideoCall>()
                : result.Result;
        }

        public async Task<IEnumerable<VideoParticipant>> GetCallParticipants(string callId)
        {
            var result = await VideoManager.Instance.GetCallParticipantsAsync(callId);
            return result.IsError || result.Result == null
                ? Enumerable.Empty<VideoParticipant>()
                : result.Result;
        }

        // ── Stats ─────────────────────────────────────────────────────────────────

        public async Task<Dictionary<string, object>> GetAvatarStats(Guid avatarId)
        {
            var result = await StatsManager.Instance.GetAvatarStatsAsync(avatarId);
            return result.IsError || result.Result == null ? new Dictionary<string, object>() : result.Result;
        }

        public async Task<Dictionary<string, object>> GetLeaderboardStats(Guid avatarId)
        {
            var result = await StatsManager.Instance.GetLeaderboardStatsAsync(avatarId);
            return result.IsError || result.Result == null ? new Dictionary<string, object>() : result.Result;
        }

        public async Task<Dictionary<string, object>> GetKeyStats(Guid avatarId)
        {
            var result = await StatsManager.Instance.GetKeyStatsAsync(avatarId);
            return result.IsError || result.Result == null ? new Dictionary<string, object>() : result.Result;
        }

        public async Task<Dictionary<string, object>> GetSystemStats()
        {
            var result = await StatsManager.Instance.GetSystemStatsAsync();
            return result.IsError || result.Result == null ? new Dictionary<string, object>() : result.Result;
        }

        // ── Keys ──────────────────────────────────────────────────────────────────

        public string? GetProviderUniqueStorageKey(Guid avatarId, string providerType = "Default")
        {
            var manager = CreateKeyManager();
            var pt = Enum.TryParse<ProviderType>(providerType, true, out var parsed) ? parsed : ProviderType.Default;
            var result = manager.GetProviderUniqueStorageKeyForAvatarById(avatarId, pt);
            return result.IsError ? null : result.Result;
        }

        public IEnumerable<string> GetProviderPublicKeys(Guid avatarId, string providerType = "Default")
        {
            var manager = CreateKeyManager();
            var pt = Enum.TryParse<ProviderType>(providerType, true, out var parsed) ? parsed : ProviderType.Default;
            var result = manager.GetProviderPublicKeysForAvatarById(avatarId, pt);
            return result.IsError || result.Result == null ? Enumerable.Empty<string>() : result.Result;
        }

        // ── Bridge ────────────────────────────────────────────────────────────────

        public async Task<decimal> GetExchangeRate(string fromToken, string toToken)
        {
            var result = await BridgeManager.Instance.GetExchangeRateAsync(fromToken, toToken);
            return result.IsError ? 0m : result.Result;
        }

        public async Task<BridgeOrderBalanceResponse?> GetBridgeOrderBalance(Guid orderId)
        {
            var result = await BridgeManager.Instance.CheckOrderBalanceAsync(orderId);
            return result.IsError ? null : result.Result;
        }

        // ── Competition ───────────────────────────────────────────────────────────

        public async Task<IEnumerable<LeaderboardEntry>> GetLeaderboard(string competitionType, string seasonType, int limit = 100, int offset = 0)
        {
            var ct = Enum.TryParse<CompetitionType>(competitionType, true, out var c) ? c : CompetitionType.Karma;
            var st = Enum.TryParse<SeasonType>(seasonType, true, out var s) ? s : SeasonType.Daily;
            var result = await CompetitionManager.Instance.GetLeaderboardAsync(ct, st, limit, offset);
            return result.IsError || result.Result == null ? Enumerable.Empty<LeaderboardEntry>() : result.Result;
        }

        public async Task<LeaderboardEntry?> GetAvatarRank(Guid avatarId, string competitionType, string seasonType)
        {
            var ct = Enum.TryParse<CompetitionType>(competitionType, true, out var c) ? c : CompetitionType.Karma;
            var st = Enum.TryParse<SeasonType>(seasonType, true, out var s) ? s : SeasonType.Daily;
            var result = await CompetitionManager.Instance.GetAvatarRankAsync(avatarId, ct, st);
            return result.IsError ? null : result.Result;
        }

        public async Task<IEnumerable<League>> GetLeagues(string competitionType, string seasonType)
        {
            var ct = Enum.TryParse<CompetitionType>(competitionType, true, out var c) ? c : CompetitionType.Karma;
            var st = Enum.TryParse<SeasonType>(seasonType, true, out var s) ? s : SeasonType.Daily;
            var result = await CompetitionManager.Instance.GetAvailableLeaguesAsync(ct, st);
            return result.IsError || result.Result == null ? Enumerable.Empty<League>() : result.Result;
        }

        public async Task<League?> GetAvatarLeague(Guid avatarId, string competitionType, string seasonType)
        {
            var ct = Enum.TryParse<CompetitionType>(competitionType, true, out var c) ? c : CompetitionType.Karma;
            var st = Enum.TryParse<SeasonType>(seasonType, true, out var s) ? s : SeasonType.Daily;
            var result = await CompetitionManager.Instance.GetAvatarLeagueAsync(avatarId, ct, st);
            return result.IsError ? null : result.Result;
        }

        public async Task<IEnumerable<Tournament>> GetActiveTournaments(string competitionType = "Karma")
        {
            var ct = Enum.TryParse<CompetitionType>(competitionType, true, out var c) ? c : CompetitionType.Karma;
            var result = await CompetitionManager.Instance.GetActiveTournamentsAsync(ct);
            return result.IsError || result.Result == null ? Enumerable.Empty<Tournament>() : result.Result;
        }

        // ── Settings ──────────────────────────────────────────────────────────────

        public async Task<Dictionary<string, object>> GetAllSettings(Guid avatarId)
        {
            var result = await SettingsManager.Instance.GetAllSettingsAsync(avatarId);
            return result.IsError || result.Result == null ? new Dictionary<string, object>() : result.Result;
        }

        public async Task<Dictionary<string, object>> GetHyperDriveSettings(Guid avatarId)
        {
            var result = await SettingsManager.Instance.GetHyperDriveSettingsAsync(avatarId);
            return result.IsError || result.Result == null ? new Dictionary<string, object>() : result.Result;
        }

        public async Task<Dictionary<string, object>> GetSystemSettings(Guid avatarId)
        {
            var result = await SettingsManager.Instance.GetSystemSettingsAsync(avatarId);
            return result.IsError || result.Result == null ? new Dictionary<string, object>() : result.Result;
        }

        public async Task<Dictionary<string, object>> GetSubscriptionSettings(Guid avatarId)
        {
            var result = await SettingsManager.Instance.GetSubscriptionSettingsAsync(avatarId);
            return result.IsError || result.Result == null ? new Dictionary<string, object>() : result.Result;
        }

        public async Task<Dictionary<string, object>> GetNotificationSettings(Guid avatarId)
        {
            var result = await SettingsManager.Instance.GetNotificationSettingsAsync(avatarId);
            return result.IsError || result.Result == null ? new Dictionary<string, object>() : result.Result;
        }

        public async Task<Dictionary<string, object>> GetPrivacySettings(Guid avatarId)
        {
            var result = await SettingsManager.Instance.GetPrivacySettingsAsync(avatarId);
            return result.IsError || result.Result == null ? new Dictionary<string, object>() : result.Result;
        }

        // ── HyperDrive ────────────────────────────────────────────────────────────

        public OASISHyperDriveConfig? GetHyperDriveConfig()
        {
            return OASISHyperDriveConfigManager.Instance.GetConfiguration();
        }

        public Dictionary<ProviderType, ProviderPerformanceMetrics> GetHyperDriveMetrics()
        {
            return ProviderManager.Instance.PerformanceMonitor.GetAllMetrics();
        }

        public ProviderPerformanceMetrics? GetHyperDriveProviderMetrics(string providerType)
        {
            var pt = Enum.TryParse<ProviderType>(providerType, true, out var parsed) ? parsed : ProviderType.Default;
            return ProviderManager.Instance.PerformanceMonitor.GetMetrics(pt);
        }

        public async Task<IEnumerable<OptimizationRecommendation>> GetHyperDriveAIRecommendations()
        {
            var result = await AIOptimizationEngine.Instance.GetSmartRecommendationsAsync();
            return result ?? Enumerable.Empty<OptimizationRecommendation>();
        }

        public async Task<AnalyticsReport?> GetHyperDriveAnalyticsReport(string? providerType = null, string timeRange = "Last24Hours")
        {
            ProviderType? pt = providerType != null && Enum.TryParse<ProviderType>(providerType, true, out var parsed) ? parsed : null;
            var tr = Enum.TryParse<TimeRange>(timeRange, true, out var tr2) ? tr2 : TimeRange.Last24Hours;
            return await AdvancedAnalyticsEngine.Instance.GetAnalyticsReportAsync(pt, tr);
        }

        public async Task<DashboardData?> GetHyperDriveDashboard()
        {
            return await AdvancedAnalyticsEngine.Instance.GetDashboardDataAsync();
        }

        public async Task<FailoverPrediction?> GetHyperDriveFailoverPredictions()
        {
            return await PredictiveFailoverEngine.Instance.PredictAndPreventFailuresAsync();
        }

        public async Task<IEnumerable<CostOptimizationRecommendation>> GetHyperDriveCostOptimizationRecommendations()
        {
            var result = await AdvancedAnalyticsEngine.Instance.GetCostOptimizationRecommendationsAsync();
            return result ?? Enumerable.Empty<CostOptimizationRecommendation>();
        }

        public async Task<Dictionary<string, object>> GetHyperDriveSecurityRecommendations()
        {
            return await AdvancedAnalyticsEngine.Instance.GetSecurityRecommendationsAsync();
        }

        // ── Wallet ────────────────────────────────────────────────────────────────
        // Wizard-only (ApiSurfaceAuthorization). Lists never carry private keys or recovery phrases, ciphertext included.

        public async Task<Dictionary<ProviderType, List<IProviderWallet>>> GetWalletsForAvatarById(Guid avatarId, bool showOnlyDefault = false)
        {
            var manager = CreateWalletManager();
            var result = await manager.LoadProviderWalletsForAvatarByIdAsync(avatarId, showOnlyDefault);
            return result.IsError || result.Result == null ? new Dictionary<ProviderType, List<IProviderWallet>>() : manager.WithoutKeyMaterial(result.Result);
        }

        public async Task<Dictionary<ProviderType, List<IProviderWallet>>> GetWalletsForAvatarByUsername(string username, bool showOnlyDefault = false)
        {
            var manager = CreateWalletManager();
            var result = await manager.LoadProviderWalletsForAvatarByUsernameAsync(username, showOnlyDefault);
            return result.IsError || result.Result == null ? new Dictionary<ProviderType, List<IProviderWallet>>() : manager.WithoutKeyMaterial(result.Result);
        }

        public async Task<Dictionary<ProviderType, List<IProviderWallet>>> GetWalletsForAvatarByEmail(string email)
        {
            var manager = CreateWalletManager();
            var result = await manager.LoadProviderWalletsForAvatarByEmailAsync(email);
            return result.IsError || result.Result == null ? new Dictionary<ProviderType, List<IProviderWallet>>() : manager.WithoutKeyMaterial(result.Result);
        }

        // ── Seeds ─────────────────────────────────────────────────────────────────

        private static SeedsManager CreateSeedsManager(Guid avatarId)
        {
            var result = Task.Run(OASISBootLoader.OASISBootLoader.GetAndActivateDefaultStorageProviderAsync).Result;
            return new SeedsManager(result.Result, avatarId);
        }

        public async Task<IEnumerable<SeedTransaction>> GetSeedTransactionsForAvatar(Guid avatarId, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext)
        {
            var manager = CreateSeedsManager(Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext));
            var result = await manager.LoadSeedTransactionsForAvatarAsync(avatarId);
            return result.IsError || result.Result == null ? Enumerable.Empty<SeedTransaction>() : result.Result;
        }

        // ── Provider ──────────────────────────────────────────────────────────────

        public IOASISStorageProvider? GetCurrentStorageProvider()
        {
            return ProviderManager.Instance.CurrentStorageProvider;
        }

        public ProviderType GetCurrentStorageProviderType()
        {
            return ProviderManager.Instance.CurrentStorageProviderType.Value;
        }

        public IEnumerable<IOASISProvider> GetAllRegisteredProviders()
        {
            var result = ProviderManager.Instance.GetAllRegisteredProviders();
            return result ?? Enumerable.Empty<IOASISProvider>();
        }

        public IEnumerable<ProviderType> GetAllRegisteredProviderTypes()
        {
            var result = ProviderManager.Instance.GetAllRegisteredProviderTypes();
            return result == null ? Enumerable.Empty<ProviderType>() : result.Select(ev => ev.Value);
        }

        // ── ONET ──────────────────────────────────────────────────────────────────

        public async Task<NetworkStatus?> GetNetworkStatus()
        {
            var result = await (await Controllers.ONETController.GetOnetManagerStaticAsync()).GetNetworkStatusAsync();
            return result.IsError ? null : result.Result;
        }

        public async Task<IEnumerable<ONETNode>> GetNetworkNodes()
        {
            var result = await (await Controllers.ONETController.GetOnetManagerStaticAsync()).GetConnectedNodesAsync();
            return result.IsError || result.Result == null ? Enumerable.Empty<ONETNode>() : result.Result;
        }

        public async Task<Dictionary<string, object>> GetNetworkStats()
        {
            var result = await (await Controllers.ONETController.GetOnetManagerStaticAsync()).GetNetworkStatsAsync();
            return result.IsError || result.Result == null ? new Dictionary<string, object>() : result.Result;
        }

        // ── ONODE ─────────────────────────────────────────────────────────────────

        public async Task<NodeStatus?> GetNodeStatus()
        {
            var result = await (await Controllers.ONODEController.GetOnodeManagerStaticAsync()).GetNodeStatusAsync();
            return result.IsError ? null : result.Result;
        }

        public async Task<NextGenSoftware.OASIS.API.ONODE.Core.Managers.NodeInfo?> GetNodeInfo()
        {
            var result = await (await Controllers.ONODEController.GetOnodeManagerStaticAsync()).GetNodeInfoAsync();
            return result.IsError ? null : result.Result;
        }

        public async Task<NodeMetrics?> GetNodeMetrics()
        {
            var result = await (await Controllers.ONODEController.GetOnodeManagerStaticAsync()).GetNodeMetricsAsync();
            return result.IsError ? null : result.Result;
        }

        public async Task<IEnumerable<string>> GetNodeLogs(int lines = 100)
        {
            var result = await (await Controllers.ONODEController.GetOnodeManagerStaticAsync()).GetNodeLogsAsync(lines);
            return result.IsError || result.Result == null ? Enumerable.Empty<string>() : result.Result;
        }

        public async Task<Dictionary<string, object>> GetNodeConfig()
        {
            var result = await (await Controllers.ONODEController.GetOnodeManagerStaticAsync()).GetNodeConfigAsync();
            return result.IsError || result.Result == null ? new Dictionary<string, object>() : result.Result;
        }

        public async Task<IEnumerable<PeerNode>> GetNodePeers()
        {
            var result = await (await Controllers.ONODEController.GetOnodeManagerStaticAsync()).GetConnectedPeersAsync();
            return result.IsError || result.Result == null ? Enumerable.Empty<PeerNode>() : result.Result;
        }

        public async Task<Dictionary<string, object>> GetNodeStats()
        {
            var result = await (await Controllers.ONODEController.GetOnodeManagerStaticAsync()).GetNodeStatsAsync();
            return result.IsError || result.Result == null ? new Dictionary<string, object>() : result.Result;
        }

        // EOSIO
        private static NextGenSoftware.OASIS.API.Core.Managers.KeyManager CreateKeyManagerQ()
        {
            var r = System.Threading.Tasks.Task.Run(OASISBootLoader.OASISBootLoader.GetAndActivateDefaultStorageProviderAsync).Result;
            return new NextGenSoftware.OASIS.API.Core.Managers.KeyManager(r.Result);
        }

        public IEnumerable<string> GetEOSIOAccountNamesForAvatar(Guid avatarId)
        {
            var r = CreateKeyManagerQ().GetProviderPublicKeysForAvatarById(avatarId, NextGenSoftware.OASIS.API.Core.Enums.ProviderType.EOSIOOASIS);
            return r == null || r.IsError || r.Result == null ? Enumerable.Empty<string>() : r.Result;
        }

        public string GetAvatarIdForEOSIOAccountName(string accountName)
        {
            var eosio = (NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.EOSIOOASIS)
                System.Threading.Tasks.Task.Run(async () => await OASISBootLoader.OASISBootLoader.GetAndActivateStorageProviderAsync(NextGenSoftware.OASIS.API.Core.Enums.ProviderType.EOSIOOASIS)).Result.Result;
            return eosio.GetAvatarIdForEOSIOAccountName(accountName).ToString();
        }

        public string GetEOSIOBalanceForAccount(string accountName, string code, string symbol)
        {
            var eosio = (NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.EOSIOOASIS)
                System.Threading.Tasks.Task.Run(async () => await OASISBootLoader.OASISBootLoader.GetAndActivateStorageProviderAsync(NextGenSoftware.OASIS.API.Core.Enums.ProviderType.EOSIOOASIS)).Result.Result;
            return eosio.GetBalanceForEOSIOAccount(accountName, code, symbol);
        }

        public string GetEOSIOBalanceForAvatar(Guid avatarId, string code, string symbol)
        {
            var eosio = (NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.EOSIOOASIS)
                System.Threading.Tasks.Task.Run(async () => await OASISBootLoader.OASISBootLoader.GetAndActivateStorageProviderAsync(NextGenSoftware.OASIS.API.Core.Enums.ProviderType.EOSIOOASIS)).Result.Result;
            return eosio.GetBalanceForAvatar(avatarId, code, symbol);
        }

        // Holochain
        public IEnumerable<string> GetHolochainAgentIdsForAvatar(Guid avatarId)
        {
            var r = CreateKeyManagerQ().GetProviderPublicKeysForAvatarById(avatarId, NextGenSoftware.OASIS.API.Core.Enums.ProviderType.HoloOASIS);
            return r == null || r.IsError || r.Result == null ? Enumerable.Empty<string>() : r.Result;
        }

        public IEnumerable<string> GetHolochainAgentPrivateKeysForAvatar(Guid avatarId)
        {
            var r = CreateKeyManagerQ().GetProviderPrivateKeysForAvatarById(avatarId, NextGenSoftware.OASIS.API.Core.Enums.ProviderType.HoloOASIS);
            return r == null || r.IsError || r.Result == null ? Enumerable.Empty<string>() : r.Result;
        }

        public string GetAvatarIdForHolochainAgentId(string agentId)
        {
            var r = CreateKeyManagerQ().GetAvatarIdForProviderPublicKey(agentId, NextGenSoftware.OASIS.API.Core.Enums.ProviderType.HoloOASIS);
            return r.IsError ? null : r.Result.ToString();
        }

        // Map
        public async Task<string> SearchMapLocations(string query, string locationTypeStr, double? latitude, double? longitude, double? radiusKm,
            [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
        {
            Guid avatarId;
            NextGenSoftware.OASIS.API.ONODE.Core.Managers.LocationType? type;
            try
            {
                avatarId = NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers.MapSearchBinding.RequireAvatarId(httpContextAccessor.HttpContext);
                type = NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers.MapSearchBinding.ParseLocationType(locationTypeStr);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                throw new GraphQLException(ErrorBuilder.New().SetMessage(ex.Message).SetCode("MAP_SEARCH_BINDING_FAILED").Build());
            }
            var result = await new NextGenSoftware.OASIS.API.ONODE.Core.Managers.MapManager(avatarId).SearchLocationsAsync(query, type, latitude, longitude, radiusKm);
            if (result.IsError)
                throw new GraphQLException(ErrorBuilder.New().SetMessage(result.Message).SetCode("MAP_SEARCH_FAILED").Build());
            return System.Text.Json.JsonSerializer.Serialize(result.Result);
        }

        public async Task<string> GetNearbyLocations(Guid avatarId, double latitude, double longitude, double radiusKm, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
        {
            GraphQlCaller.Require(httpContextAccessor, avatarId);
            var r = await new NextGenSoftware.OASIS.API.ONODE.Core.Managers.MapManager(avatarId).GetNearbyLocationsAsync(avatarId, latitude, longitude, radiusKm);
            return r.IsError ? null : System.Text.Json.JsonSerializer.Serialize(r.Result);
        }

        public async Task<string> GetVisitHistory(Guid avatarId, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
        {
            GraphQlCaller.Require(httpContextAccessor, avatarId);
            var r = await new NextGenSoftware.OASIS.API.ONODE.Core.Managers.MapManager(avatarId).GetVisitHistoryAsync(avatarId, 50, 0);
            return r.IsError ? null : System.Text.Json.JsonSerializer.Serialize(r.Result);
        }

        public async Task<string> GetMapStats(Guid avatarId, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
        {
            GraphQlCaller.Require(httpContextAccessor, avatarId);
            var r = await new NextGenSoftware.OASIS.API.ONODE.Core.Managers.MapManager(avatarId).GetMapStatsAsync(avatarId);
            return r.IsError ? null : System.Text.Json.JsonSerializer.Serialize(r.Result);
        }

        // OLand
        public async Task<string> GetOlandPrice(int count, string couponCode)
        {
            var manager = new NextGenSoftware.OASIS.API.ONODE.Core.Managers.OLandManager(new NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager(Guid.Empty), Guid.Empty);
            var r = await manager.GetOlandPriceAsync(count, couponCode);
            return r.IsError ? null : r.Result.ToString();
        }

        public async Task<string> LoadAllOlands()
        {
            var manager = new NextGenSoftware.OASIS.API.ONODE.Core.Managers.OLandManager(new NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager(Guid.Empty), Guid.Empty);
            var r = await manager.LoadAllOlandsAsync();
            return r.IsError ? null : System.Text.Json.JsonSerializer.Serialize(r.Result);
        }

        public async Task<string> LoadOland(Guid id)
        {
            var manager = new NextGenSoftware.OASIS.API.ONODE.Core.Managers.OLandManager(new NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager(Guid.Empty), Guid.Empty);
            var r = await manager.LoadOlandAsync(id);
            return r.IsError ? null : System.Text.Json.JsonSerializer.Serialize(r.Result);
        }

        // NFT
        private static NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager CreateNFTManagerQ() => new NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager(Guid.Empty);

        public async Task<string> GetWeb4NftById(Guid id)
        {
            var r = await CreateNFTManagerQ().LoadWeb4NftAsync(id);
            return r.IsError ? null : System.Text.Json.JsonSerializer.Serialize(r.Result);
        }

        public Task<string> GetAllWeb4NftsForAvatar(Guid avatarId)
        {
            return System.Threading.Tasks.Task.FromResult<string>(null); // LoadAllNftsForAvatarAsync not yet in NFTManager
        }

        public Task<string> GetAllGeoNfts()
        {
            return System.Threading.Tasks.Task.FromResult<string>(null); // LoadAllGeoNFTsAsync not yet in NFTManager
        }

        public Task<string> GetGeoNftsForAvatar(Guid avatarId)
        {
            return System.Threading.Tasks.Task.FromResult<string>(null); // LoadAllGeoNFTsForAvatarAsync not yet in NFTManager
        }

        // Subscription
        public async Task<string> GetSubscriptionPlans([Service] NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.SubscriptionPlanCatalogue catalogue)
        {
            return System.Text.Json.JsonSerializer.Serialize(await catalogue.GetAllAsync());
        }

        public async Task<string> GetMySubscription(string userId, [Service] NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.ISubscriptionService subscriptionService, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
        {
            var r = await subscriptionService.GetSubscriptionAsync(NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.SubscriptionServiceIdentity.RequireSubscriber(httpContextAccessor.HttpContext, userId));
            return System.Text.Json.JsonSerializer.Serialize(r);
        }

        public async Task<string> GetMyMintAllowance([Service] Microsoft.AspNetCore.Http.IHttpContextAccessor accessor)
        {
            var report = await NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.MintAllowanceReport.ForAsync(
                accessor.HttpContext?.Items["Avatar"] as NextGenSoftware.OASIS.API.Core.Interfaces.IAvatar);
            return System.Text.Json.JsonSerializer.Serialize(report);
        }

        public async Task<string> GetMyOrders(string userId, [Service] NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.ISubscriptionService subscriptionService, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
        {
            var r = await subscriptionService.GetOrdersAsync(NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.SubscriptionServiceIdentity.RequireSubscriber(httpContextAccessor.HttpContext, userId));
            return System.Text.Json.JsonSerializer.Serialize(r);
        }

        public async Task<string> GetUsage(string userId, [Service] NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.ISubscriptionService subscriptionService, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
        {
            var now = DateTime.UtcNow;
            var r = await subscriptionService.GetUsageAsync(NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.SubscriptionServiceIdentity.RequireSubscriber(httpContextAccessor.HttpContext, userId), now.Year, now.Month);
            return System.Text.Json.JsonSerializer.Serialize(r);
        }

        public Task<string> GetHyperDriveUsage(string userId, [Service] NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.ISubscriptionService subscriptionService)
        {
            throw new NotSupportedException("HyperDrive usage is available through the authenticated REST subscription API.");
        }

        public Task<bool> CheckHyperDriveQuota(string userId, [Service] NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.ISubscriptionService subscriptionService)
        {
            throw new NotSupportedException("HyperDrive quota checks require an operation type through the authenticated REST subscription API.");
        }
    }

}

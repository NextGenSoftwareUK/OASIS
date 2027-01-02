using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Providers.TelegramOASIS.Models;
using NextGenSoftware.OASIS.Common;
using Achievement = NextGenSoftware.OASIS.API.Providers.TelegramOASIS.Models.Achievement;

namespace NextGenSoftware.OASIS.API.Providers.TelegramOASIS
{
    // Telegram links, groups and achievements are holons: one system record each, found by metadata and changed with
    // revision-checked updates so two instances cannot lose each other's members or check-ins.
    public partial class TelegramOASISProvider
    {
        private const string RecordTypeKey = "oasisEntityType", PayloadKey = "telegramPayload";
        private const string LinkType = "telegramLink", GroupType = "telegramGroup", AchievementRecordType = "telegramAchievement";
        private const string TelegramIdKey = "telegramId", OasisAvatarKey = "telegramOasisAvatar", GroupIdKey = "telegramGroupId",
            AchievementIdKey = "telegramAchievementId", UserKey = "telegramUser", AchievementGroupKey = "telegramAchievementGroup";

        private HolonManager _records;
        /// <summary>The manager the records are saved through; set it to choose the storage, otherwise the OASIS default.</summary>
        public HolonManager RecordStore { get => _records ?? HolonManager.Instance; set => _records = value; }

        private static string MemberKey(long telegramUserId) => "telegramMember_" + telegramUserId.ToString(CultureInfo.InvariantCulture);
        private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

        public async Task<OASISResult<TelegramAvatar>> LinkTelegramToAvatarAsync(long telegramId, string telegramUsername, string firstName, string lastName, Guid oasisAvatarId)
        {
            var found = await FindAsync<TelegramAvatar>(LinkType, TelegramIdKey, Number(telegramId));
            if (found.IsError) return Failed<TelegramAvatar>($"Error linking Telegram to Avatar: {found.Message}");
            if (found.Result.Count > 0)
            {
                var (holon, existing) = found.Result[0];
                return await UpdateAsync<TelegramAvatar>(holon.Id, existing.OasisAvatarId, link => link.LastInteractionAt = DateTime.UtcNow);
            }

            var created = new TelegramAvatar
            {
                TelegramId = telegramId,
                TelegramUsername = telegramUsername,
                FirstName = firstName,
                LastName = lastName,
                OasisAvatarId = oasisAvatarId
            };
            return await CreateAsync(LinkType, $"Telegram link {telegramId}", created, oasisAvatarId, new Dictionary<string, string>
            {
                [TelegramIdKey] = Number(telegramId),
                [OasisAvatarKey] = oasisAvatarId.ToString()
            });
        }

        public async Task<OASISResult<TelegramAvatar>> GetTelegramAvatarByTelegramIdAsync(long telegramId) =>
            First(await FindAsync<TelegramAvatar>(LinkType, TelegramIdKey, Number(telegramId)), $"Telegram user {telegramId} not found");

        public async Task<OASISResult<TelegramAvatar>> GetTelegramAvatarByOASISIdAsync(Guid oasisAvatarId) =>
            First(await FindAsync<TelegramAvatar>(LinkType, OasisAvatarKey, oasisAvatarId.ToString()), $"OASIS Avatar {oasisAvatarId} not linked to Telegram");

        public async Task<OASISResult<TelegramGroup>> CreateGroupAsync(string name, string description, Guid createdBy, long telegramChatId)
        {
            var group = new TelegramGroup { Name = name, Description = description, CreatedBy = createdBy, TelegramChatId = telegramChatId };
            return await CreateAsync(GroupType, $"Telegram group {name}", group, createdBy,
                new Dictionary<string, string> { [GroupIdKey] = group.Id });
        }

        public async Task<OASISResult<TelegramGroup>> GetGroupAsync(string groupId) =>
            First(await FindAsync<TelegramGroup>(GroupType, GroupIdKey, groupId), $"Group {groupId} not found");

        public async Task<OASISResult<bool>> AddMemberToGroupAsync(string groupId, long telegramUserId)
        {
            var found = await FindAsync<TelegramGroup>(GroupType, GroupIdKey, groupId);
            if (found.IsError || found.Result.Count == 0)
                return Failed<bool>($"Error adding member to group: {(found.IsError ? found.Message : $"Group {groupId} not found")}");
            var (groupHolon, group) = found.Result[0];
            var joined = await UpdateAsync<TelegramGroup>(groupHolon.Id, group.CreatedBy,
                current => { if (!current.MemberIds.Contains(telegramUserId)) current.MemberIds.Add(telegramUserId); },
                new Dictionary<string, object> { [MemberKey(telegramUserId)] = bool.TrueString });
            if (joined.IsError) return Failed<bool>($"Error adding member to group: {joined.Message}");

            var links = await FindAsync<TelegramAvatar>(LinkType, TelegramIdKey, Number(telegramUserId));
            if (links.IsError) return Failed<bool>($"Error adding member to group: {links.Message}");
            if (links.Result.Count > 0)
            {
                var (linkHolon, link) = links.Result[0];
                var recorded = await UpdateAsync<TelegramAvatar>(linkHolon.Id, link.OasisAvatarId,
                    current => { if (!current.GroupIds.Contains(groupId)) current.GroupIds.Add(groupId); });
                if (recorded.IsError) return Failed<bool>($"Error adding member to group: {recorded.Message}");
            }
            return new OASISResult<bool>(true);
        }

        public async Task<OASISResult<Achievement>> CreateAchievementAsync(Achievement achievement) =>
            await CreateAsync(AchievementRecordType, "Telegram achievement " + achievement.Id, achievement, achievement.UserId, new Dictionary<string, string>
            {
                [AchievementIdKey] = achievement.Id,
                [UserKey] = achievement.UserId.ToString(),
                [AchievementGroupKey] = achievement.GroupId ?? string.Empty
            });

        public async Task<OASISResult<List<Achievement>>> GetUserAchievementsAsync(Guid userId) =>
            All(await FindAsync<Achievement>(AchievementRecordType, UserKey, userId.ToString()));

        public async Task<OASISResult<List<Achievement>>> GetGroupAchievementsAsync(string groupId) =>
            All(await FindAsync<Achievement>(AchievementRecordType, AchievementGroupKey, groupId));

        public Task<OASISResult<Achievement>> UpdateAchievementStatusAsync(string achievementId, AchievementStatus status, long? verifiedBy = null) =>
            ChangeAchievementAsync(achievementId, achievement =>
            {
                achievement.Status = status;
                achievement.CompletedAt = status == AchievementStatus.Completed ? DateTime.UtcNow : null;
                if (verifiedBy.HasValue) achievement.VerifiedBy = verifiedBy.Value;
            });

        public Task<OASISResult<Achievement>> AddCheckInAsync(string achievementId, string message, int karmaAwarded) =>
            ChangeAchievementAsync(achievementId, achievement => achievement.Checkins.Add(new CheckIn { Message = message, KarmaAwarded = karmaAwarded }));

        public async Task<OASISResult<List<TelegramGroup>>> GetUserGroupsAsync(long telegramUserId) =>
            All(await FindAsync<TelegramGroup>(GroupType, MemberKey(telegramUserId), bool.TrueString));

        private async Task<OASISResult<Achievement>> ChangeAchievementAsync(string achievementId, Action<Achievement> change)
        {
            var found = await FindAsync<Achievement>(AchievementRecordType, AchievementIdKey, achievementId);
            if (found.IsError || found.Result.Count == 0)
                return Failed<Achievement>($"Error updating achievement: {(found.IsError ? found.Message : $"Achievement {achievementId} not found")}");
            var (holon, achievement) = found.Result[0];
            return await UpdateAsync(holon.Id, achievement.UserId, change);
        }

        private async Task<OASISResult<List<(IHolon Holon, T Record)>>> FindAsync<T>(string type, string key, string value)
        {
            var load = await RecordStore.LoadHolonsByMetaDataAsync(key, value, loadChildren: false, recursive: false, systemRead: true);
            if (load == null || load.IsError)
                return Failed<List<(IHolon, T)>>($"Telegram records could not be read: {load?.Message ?? "no result was returned."}");
            return new OASISResult<List<(IHolon, T)>>((load.Result ?? Enumerable.Empty<IHolon>())
                .Where(h => h != null && !h.IsDeleted && h.MetaData != null && h.MetaData.TryGetValue(RecordTypeKey, out var kind) && kind?.ToString() == type)
                .Select(h => (h, JsonSerializer.Deserialize<T>(h.MetaData[PayloadKey].ToString())))
                .ToList());
        }

        private async Task<OASISResult<T>> CreateAsync<T>(string type, string name, T record, Guid owner, Dictionary<string, string> index)
        {
            var holon = new Holon { Id = Guid.NewGuid(), Name = name, MetaData = new Dictionary<string, object>() };
            holon.MetaData[RecordTypeKey] = type;
            holon.MetaData[PayloadKey] = JsonSerializer.Serialize(record);
            foreach (var pair in index)
                holon.MetaData[pair.Key] = pair.Value;
            var saved = await RecordStore.SaveSystemRecordAsync(holon, owner, saveChildren: false, recursive: false);
            return saved == null || saved.IsError
                ? Failed<T>($"Telegram record could not be saved: {saved?.Message ?? "no result was returned."}")
                : new OASISResult<T>(record);
        }

        private Task<OASISResult<T>> UpdateAsync<T>(Guid holonId, Guid actor, Action<T> change, Dictionary<string, object> addIndex = null) =>
            RecordStore.UpdateSystemRecordAsync<T>(holonId, actor, stored =>
            {
                var record = JsonSerializer.Deserialize<T>(stored.MetaData[PayloadKey].ToString());
                change(record);
                var next = Mapper<IHolon, Holon>.MapBaseHolonProperties(stored);
                next.MetaData = new Dictionary<string, object>(stored.MetaData) { [PayloadKey] = JsonSerializer.Serialize(record) };
                foreach (var pair in addIndex ?? new Dictionary<string, object>())
                    next.MetaData[pair.Key] = pair.Value;
                return new OASISResult<SystemRecordDecision<T>>(SystemRecordDecision<T>.Write(next, record));
            });

        private static OASISResult<T> First<T>(OASISResult<List<(IHolon Holon, T Record)>> found, string missing) =>
            found.IsError ? Failed<T>(found.Message)
            : found.Result.Count == 0 ? Failed<T>(missing) : new OASISResult<T>(found.Result[0].Record);

        private static OASISResult<List<T>> All<T>(OASISResult<List<(IHolon Holon, T Record)>> found) =>
            found.IsError ? Failed<List<T>>(found.Message) : new OASISResult<List<T>>(found.Result.Select(x => x.Record).ToList());

        private static OASISResult<T> Failed<T>(string message)
        {
            var result = new OASISResult<T>();
            OASISErrorHandling.HandleError(ref result, message);
            return result;
        }
    }
}

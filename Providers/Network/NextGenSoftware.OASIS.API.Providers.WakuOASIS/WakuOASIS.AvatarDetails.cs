using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("NextGenSoftware.OASIS.API.Providers.WakuOASIS.UnitTests")]

namespace NextGenSoftware.OASIS.API.Providers.WakuOASIS
{
    /// <summary>
    /// Avatar details are published as OASIS messages on the content topic. The Waku store is append-only, so the last
    /// message for an id is the current version.
    /// </summary>
    public partial class WakuOASIS
    {
        private const string AvatarDetailKey = "oasis_avatar_detail";

        internal static IHolon ToDetailRecord(IAvatarDetail detail)
        {
            var record = new Holon { Id = detail.Id, Name = detail.Username, CreatedByAvatarId = detail.Id };
            record.MetaData[AvatarDetailKey] = JsonConvert.SerializeObject(detail, new JsonSerializerSettings { ReferenceLoopHandling = ReferenceLoopHandling.Ignore });
            return record;
        }

        /// <summary>The current avatar details in a topic read oldest first, one per id.</summary>
        internal static IReadOnlyList<IAvatarDetail> CurrentDetails(IEnumerable<IHolon> records)
        {
            var current = new Dictionary<Guid, IAvatarDetail>();
            foreach (var record in records)
                if (record.MetaData != null && record.MetaData.TryGetValue(AvatarDetailKey, out var json) && json != null)
                {
                    var detail = JsonConvert.DeserializeObject<AvatarDetail>(json.ToString());
                    if (detail != null) current[detail.Id] = detail;
                }
            return current.Values.ToList();
        }

        private async Task<OASISResult<IAvatarDetail>> FindDetailAsync(Func<IAvatarDetail, bool> match)
        {
            var result = new OASISResult<IAvatarDetail>();
            var all = await LoadAllAvatarDetailsAsync();
            if (all.IsError) { OASISErrorHandling.HandleError(ref result, all.Message, all.Exception); return result; }
            result.Result = all.Result.FirstOrDefault(match);
            if (result.Result == null) OASISErrorHandling.HandleError(ref result, "WakuOASIS: no avatar detail matches in the Waku store.");
            return result;
        }

        public override async Task<OASISResult<IEnumerable<IAvatarDetail>>> LoadAllAvatarDetailsAsync(int version = 0)
        {
            var result = new OASISResult<IEnumerable<IAvatarDetail>>();
            var records = await FilterTopicAsync(_ => true);
            if (records.IsError) { OASISErrorHandling.HandleError(ref result, records.Message, records.Exception); return result; }
            result.Result = CurrentDetails(records.Result);
            return result;
        }

        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailAsync(Guid id, int version = 0)
            => FindDetailAsync(d => d.Id == id);

        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByEmailAsync(string avatarEmail, int version = 0)
            => FindDetailAsync(d => string.Equals(d.Email, avatarEmail, StringComparison.OrdinalIgnoreCase));

        public override Task<OASISResult<IAvatarDetail>> LoadAvatarDetailByUsernameAsync(string avatarUsername, int version = 0)
            => FindDetailAsync(d => string.Equals(d.Username, avatarUsername, StringComparison.OrdinalIgnoreCase));

        public override async Task<OASISResult<IAvatarDetail>> SaveAvatarDetailAsync(IAvatarDetail avatar)
        {
            var result = new OASISResult<IAvatarDetail>();
            if (avatar == null || avatar.Id == Guid.Empty) { OASISErrorHandling.HandleError(ref result, "WakuOASIS: an avatar detail with an id is required."); return result; }
            var saved = await SaveHolonAsync(ToDetailRecord(avatar));
            if (saved.IsError) { OASISErrorHandling.HandleError(ref result, saved.Message, saved.Exception); return result; }
            result.Result = avatar;
            return result;
        }

        public override async Task<OASISResult<bool>> ImportAsync(IEnumerable<IHolon> holons)
        {
            var result = new OASISResult<bool>();
            if (holons == null) { OASISErrorHandling.HandleError(ref result, "WakuOASIS: holons are required."); return result; }
            var saved = await SaveHolonsAsync(holons, continueOnError: false);
            if (saved.IsError) { OASISErrorHandling.HandleError(ref result, saved.Message, saved.Exception); return result; }
            result.Result = true;
            return result;
        }

        private async Task<OASISResult<IEnumerable<IHolon>>> ExportForDetailAsync(Task<OASISResult<IAvatarDetail>> lookup, int version)
        {
            var detail = await lookup;
            if (!detail.IsError) return await ExportAllDataForAvatarByIdAsync(detail.Result.Id, version);
            var result = new OASISResult<IEnumerable<IHolon>>();
            OASISErrorHandling.HandleError(ref result, detail.Message, detail.Exception);
            return result;
        }

        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByUsernameAsync(string avatarUsername, int version = 0)
            => ExportForDetailAsync(LoadAvatarDetailByUsernameAsync(avatarUsername, version), version);

        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByEmailAsync(string avatarEmailAddress, int version = 0)
            => ExportForDetailAsync(LoadAvatarDetailByEmailAsync(avatarEmailAddress, version), version);
    }
}

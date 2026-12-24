using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers
{
    /// <summary>A username for an id the caller already has. Nothing else about the avatar is returned.</summary>
    public sealed record AvatarName(Guid Id, string Username);

    public static class AvatarNameLookup
    {
        public const int MaxIds = 100;
        private const int Parallel = 8;

        /// <summary>
        /// Looks up the usernames of the given avatars. Only those ids can be answered, so this cannot be used to list
        /// users. An id with no avatar, or one that fails to load, is left out so the caller can ask again later.
        /// </summary>
        public static async Task<OASISResult<List<AvatarName>>> ResolveAsync(IReadOnlyCollection<Guid> ids, Func<Guid, Task<OASISResult<IAvatar>>> load)
        {
            var wanted = (ids ?? Array.Empty<Guid>()).Where(id => id != Guid.Empty).Distinct().ToList();
            if (wanted.Count > MaxIds)
                return new OASISResult<List<AvatarName>> { IsError = true, Message = $"Ask for at most {MaxIds} names at a time." };

            using var gate = new SemaphoreSlim(Parallel);
            var names = await Task.WhenAll(wanted.Select(async id =>
            {
                await gate.WaitAsync();
                try
                {
                    var avatar = await load(id);
                    return avatar.IsError || string.IsNullOrEmpty(avatar.Result?.Username) ? null : new AvatarName(id, avatar.Result.Username);
                }
                finally
                {
                    gate.Release();
                }
            }));

            return new OASISResult<List<AvatarName>> { Result = names.Where(name => name != null).ToList() };
        }
    }
}

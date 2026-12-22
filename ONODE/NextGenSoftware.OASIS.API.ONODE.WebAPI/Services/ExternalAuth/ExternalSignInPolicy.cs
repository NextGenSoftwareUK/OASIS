using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.ExternalAuth
{
    /// <summary>What the policy needs from avatar storage (implemented over AvatarManager; faked in tests).</summary>
    public interface IExternalAvatarStore
    {
        Task<(bool ok, IAvatar avatar, string error)> FindByExternalAccountAsync(string provider, string subject);
        /// <summary>exists = an avatar uses this email. ok=false when the answer is unknown (outage): never read as "free".</summary>
        Task<(bool ok, bool exists, string error)> EmailInUseAsync(string email);
        Task<(bool ok, IAvatar avatar, string error)> RegisterAsync(ExternalIdentity identity);
        Task<(bool ok, IAvatar avatar, string errorCode, string error)> LinkAsync(Guid avatarId, ExternalIdentity identity, bool passwordUnset = false);
        /// <summary>Removes an avatar this sign-up just created, when it could not be linked (a concurrent sign-up of the same account won): no orphan holding the email.</summary>
        Task DiscardAsync(Guid avatarId);
        Task<(bool ok, IAvatar avatar, string error)> SignInAsync(IAvatar avatar, string ipAddress);
    }

    /// <summary>
    /// The rules, in order. Never merges accounts silently: an existing avatar with the same email is linked only by that avatar's
    /// own signed-in owner pressing "link" (flow with LinkAvatarId), never because the emails match.
    /// </summary>
    public static class ExternalSignInPolicy
    {
        public static async Task<ExternalOutcome> ResolveAsync(ExternalIdentity id, Guid linkAvatarId, string ip, IExternalAvatarStore store)
        {
            if (id == null || string.IsNullOrWhiteSpace(id.Subject)) return ExternalOutcome.Fail("EXTERNAL_NO_SUBJECT", "The provider did not identify the account.");

            // 1. An explicit link by a signed-in avatar.
            if (linkAvatarId != Guid.Empty)
            {
                var owner = await store.FindByExternalAccountAsync(id.Provider, id.Subject);
                if (!owner.ok) return ExternalOutcome.Fail("EXTERNAL_LOOKUP_FAILED", owner.error);
                if (owner.avatar != null && owner.avatar.Id != linkAvatarId) return ExternalOutcome.Fail("EXTERNAL_ACCOUNT_TAKEN", "That account is already linked to another avatar.");
                var linked = await store.LinkAsync(linkAvatarId, id);
                return linked.ok ? new ExternalOutcome { Status = ExternalStatus.Linked, Avatar = linked.avatar, Identity = id }
                                 : ExternalOutcome.Fail(linked.errorCode ?? "EXTERNAL_LINK_FAILED", linked.error);
            }

            // 2. Already linked: sign in (verified avatars only).
            var existing = await store.FindByExternalAccountAsync(id.Provider, id.Subject);
            if (!existing.ok) return ExternalOutcome.Fail("EXTERNAL_LOOKUP_FAILED", existing.error);
            if (existing.avatar != null)
            {
                if (!existing.avatar.IsVerified) return ExternalOutcome.Fail("EXTERNAL_AVATAR_UNVERIFIED", "Verify your email first (check your inbox), then sign in again.");
                var s = await store.SignInAsync(existing.avatar, ip);
                return s.ok ? new ExternalOutcome { Status = ExternalStatus.SignedIn, Avatar = s.avatar, Identity = id } : ExternalOutcome.Fail("EXTERNAL_SIGNIN_FAILED", s.error);
            }

            // 3. Not linked. An avatar already uses this email: the owner must sign in and confirm. Nothing is merged.
            if (string.IsNullOrWhiteSpace(id.Email))
                return ExternalOutcome.Fail("EXTERNAL_NO_EMAIL", $"{id.Provider} did not share an email address, so a new avatar cannot be created. Sign in to your avatar and link {id.Provider} from your profile instead.");
            var byEmail = await store.EmailInUseAsync(id.Email);
            if (!byEmail.ok) return ExternalOutcome.Fail("EXTERNAL_LOOKUP_FAILED", byEmail.error);
            if (byEmail.exists)
                return new ExternalOutcome { Status = ExternalStatus.LinkRequired, Identity = id, Message = "An avatar with this email already exists. Sign in to it and confirm the link; nothing was changed." };

            // 4. New avatar, only from an email the provider vouches for. An unverified address could belong to someone else:
            //    creating the avatar would squat on it or let this account take over when the real owner clicks verify.
            if (!id.EmailVerified)
                return ExternalOutcome.Fail("EXTERNAL_EMAIL_UNVERIFIED", $"{id.Provider} did not confirm your email address. Sign up with your email first, then link {id.Provider} from your profile.");
            var reg = await store.RegisterAsync(id);
            if (!reg.ok) return ExternalOutcome.Fail("EXTERNAL_REGISTER_FAILED", reg.error);
            var link = await store.LinkAsync(reg.avatar.Id, id, passwordUnset: true);
            if (!link.ok) { await store.DiscardAsync(reg.avatar.Id); return ExternalOutcome.Fail(link.errorCode ?? "EXTERNAL_LINK_FAILED", link.error); }
            var session = await store.SignInAsync(link.avatar, ip);
            return session.ok ? new ExternalOutcome { Status = ExternalStatus.SignedUp, Avatar = session.avatar, Identity = id } : ExternalOutcome.Fail("EXTERNAL_SIGNIN_FAILED", session.error);
        }
    }
}

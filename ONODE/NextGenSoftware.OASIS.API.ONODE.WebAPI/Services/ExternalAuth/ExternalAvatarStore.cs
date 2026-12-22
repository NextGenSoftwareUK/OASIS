using System;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.ExternalAuth
{
    public sealed class ExternalAvatarStore : IExternalAvatarStore
    {
        private readonly AvatarManager _m;
        private readonly Microsoft.Extensions.Logging.ILogger _log;
        public ExternalAvatarStore(AvatarManager manager, Microsoft.Extensions.Logging.ILogger log = null) { _m = manager; _log = log; }

        public async Task<(bool, IAvatar, string)> FindByExternalAccountAsync(string provider, string subject)
        { var r = await _m.FindAvatarByExternalAccountAsync(provider, subject); return (!r.IsError, r.Result, r.Message); }

        public Task<(bool, bool, string)> EmailInUseAsync(string email)
        {
            var r = _m.CheckIfEmailIsAlreadyInUse(email, sendMail: false);
            if (r.Result) return Task.FromResult((true, true, (string)null));          // in use (the manager reports it as an error)
            if (r.IsError) return Task.FromResult((false, false, r.Message));          // availability unknown: fail closed
            return Task.FromResult((true, false, (string)null));
        }

        public async Task<(bool, IAvatar, string)> RegisterAsync(ExternalIdentity id)
        {
            var parts = (id.Name ?? "").Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            var first = parts.Length > 0 ? parts[0] : id.Provider; var last = parts.Length > 1 ? parts[1] : "Avatar";
            var username = ((id.Email ?? id.Subject).Split('@')[0] + "_" + id.Provider).ToLowerInvariant();
            var password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(36));   // never shown: sign-in is through the provider, or a password reset by email
            var reg = await _m.RegisterAsync("", first, last, id.Email, password, username, AvatarType.User, OASISType.OASISAPIREST, suppressVerificationEmail: true);   // only verified provider emails reach here
            if (reg.IsError || reg.Result == null) return (false, null, reg.Message);
            var v = await _m.VerifyAvatarAsync(reg.Result.Id); if (v.IsError) return (false, null, v.Message);
            return (true, reg.Result, null);
        }

        public async Task<(bool, IAvatar, string, string)> LinkAsync(Guid avatarId, ExternalIdentity id, bool passwordUnset = false)
        { var r = await _m.LinkExternalAccountAsync(avatarId, id.Provider, id.Subject, id.EmailVerified ? id.Email : null, passwordUnset); return (!r.IsError, r.Result, r.ErrorCode, r.Message); }

        public async Task DiscardAsync(Guid avatarId)
        {
            var r = await _m.DeleteAvatarAsync(avatarId, softDelete: false);   // hard delete: frees the email
            if (r.IsError && _log != null) Microsoft.Extensions.Logging.LoggerExtensions.LogWarning(_log, "External sign-up could not remove the unlinked avatar {AvatarId}: {Message}", avatarId, r.Message);
        }

        public async Task<(bool, IAvatar, string)> SignInAsync(IAvatar avatar, string ip)
        { var r = await _m.AuthenticateExternalAsync(avatar, ip); return (!r.IsError && r.Result != null, r.Result, r.Message); }
    }
}

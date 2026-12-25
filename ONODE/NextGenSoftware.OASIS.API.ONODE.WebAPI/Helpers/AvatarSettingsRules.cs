using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Security.Mfa;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers
{
    /// <summary>Rules for the avatar settings routes that must hold whichever controller serves them.</summary>
    public static class AvatarSettingsRules
    {
        public const string RequireTwoFactorKey = "requireTwoFactor";
        public const int MaxNameLength = 100;

        /// <summary>
        /// Applies the profile fields of an update-settings request to a freshly loaded avatar and returns the names that really changed.
        /// Nothing else on the avatar is touched, and a field set to its current value is not a change, so a request that changes nothing saves nothing.
        /// </summary>
        public static IReadOnlyList<string> ApplyProfileFields(IAvatar avatar, IReadOnlyDictionary<string, object> settings)
        {
            var changed = new List<string>();
            Set("firstName", () => avatar.FirstName, v => avatar.FirstName = v);
            Set("lastName", () => avatar.LastName, v => avatar.LastName = v);
            Set("title", () => avatar.Title, v => avatar.Title = v);
            return changed;

            void Set(string key, Func<string> current, Action<string> assign)
            {
                var entry = settings.FirstOrDefault(pair => string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase));
                string value = entry.Value?.ToString();
                if (value == null) return;
                if (value.Length > MaxNameLength) throw new ArgumentException($"{key} may be at most {MaxNameLength} characters.");
                if (string.Equals(current(), value, StringComparison.Ordinal)) return;
                assign(value);
                changed.Add(key);
            }
        }

        /// <summary>
        /// Two-factor sign-in is not a stored preference: it is on exactly when the avatar has enrolled a second factor and the
        /// service enforces it at sign-in. Returns that effective state.
        /// </summary>
        public static async Task<bool> TwoFactorIsEnforcedAsync(MfaService service, Guid avatarId, CancellationToken token = default)
            => service != null && service.IsEnabled && (await service.StatusAsync(avatarId, token)).Enabled;

        /// <summary>
        /// The reason a system-settings update is refused for its requireTwoFactor entry, or null. The entry never reaches the stored
        /// preferences: it would claim a protection the sign-in does not apply.
        /// </summary>
        public static async Task<string> CheckTwoFactorEntryAsync(IDictionary<string, object> settings, MfaService service, Guid avatarId, CancellationToken token = default)
        {
            var key = settings.Keys.FirstOrDefault(k => string.Equals(k, RequireTwoFactorKey, StringComparison.OrdinalIgnoreCase));
            if (key == null) return null;
            bool enforced = await TwoFactorIsEnforcedAsync(service, avatarId, token);
            bool wanted = settings[key] switch
            {
                bool flag => flag,
                string text => bool.TryParse(text, out var parsed) && parsed,
                System.Text.Json.JsonElement json => json.ValueKind == System.Text.Json.JsonValueKind.True,
                _ => false
            };
            settings.Remove(key);
            if (wanted == enforced) return null;
            return wanted
                ? "Two-factor sign-in cannot be switched on here. Enrol an authenticator with POST /api/avatar/mfa/enrol and confirm it with POST /api/avatar/mfa/confirm; sign-in then asks for the code."
                : "Two-factor sign-in cannot be switched off here. Use POST /api/avatar/mfa/disable with a current code.";
        }
    }
}

using System;
using Microsoft.Extensions.Configuration;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services
{
    /// <summary>
    /// Decides whether a NON-Wizard registration may skip the verification email (suppressVerificationEmail:true).
    /// Honoured only when ALL of these hold; otherwise the request is treated exactly as if the flag were false
    /// (the email is sent and no token is returned):
    ///   1. the operator switched programmatic verification on (OASIS_ALLOW_PROGRAMMATIC_VERIFICATION / OASIS:AllowProgrammaticVerification),
    ///   2. the server is POSITIVELY identified as a development server, and
    ///   3. the registering email's domain is under the reserved ".invalid" TLD (RFC 2606), which can never receive mail.
    /// Fails closed: anything that is not clearly a development server counts as live. There is no default that reads as dev.
    /// </summary>
    public static class ProgrammaticVerificationPolicy
    {
        public const string EnvironmentVariable = "OASIS_ENVIRONMENT";
        private static readonly string[] DevNames = { "development", "dev" };
        private static readonly string[] LiveNames = { "production", "prod", "live" };

        /// <summary>
        /// True only on a positively identified development server. Signals, all read from the server's own environment:
        ///   OASIS_ENVIRONMENT = development | dev      (explicit; production | prod | live forces live and overrides every other signal)
        ///   ASPNETCORE_ENVIRONMENT = Development       (the standard ASP.NET Core convention)
        ///   RAILWAY_ENVIRONMENT_NAME = development | dev  (set automatically by Railway for the deployment's environment)
        /// A Railway environment named production / prod / live always means live. With no signal the answer is false.
        /// </summary>
        public static bool IsDevelopmentEnvironment(Func<string, string> env)
        {
            env ??= Environment.GetEnvironmentVariable;
            string oasis = Norm(env(EnvironmentVariable));
            string aspnet = Norm(env("ASPNETCORE_ENVIRONMENT"));
            string railway = Norm(env("RAILWAY_ENVIRONMENT_NAME"));

            if (Array.IndexOf(LiveNames, oasis) >= 0) return false;
            if (Array.IndexOf(LiveNames, railway) >= 0) return false;

            return Array.IndexOf(DevNames, oasis) >= 0
                || aspnet == "development"
                || Array.IndexOf(DevNames, railway) >= 0;
        }

        /// <summary>
        /// True only for a single plain address whose domain (the text after the one '@') ends in ".invalid".
        /// Rejects look-alikes such as a@b.invalid.com, a.invalid@b.com, lists and anything with unusual characters.
        /// </summary>
        public static bool IsInvalidTestEmail(string email)
        {
            if (string.IsNullOrWhiteSpace(email)) return false;
            email = email.Trim();
            if (email.Length > 254) return false;

            int at = email.IndexOf('@');
            if (at <= 0 || at != email.LastIndexOf('@') || at == email.Length - 1) return false;

            string local = email.Substring(0, at);
            string domain = email.Substring(at + 1).ToLowerInvariant();
            foreach (char c in local)
                if (char.IsWhiteSpace(c) || char.IsControl(c) || c == ',' || c == ';' || c == '<' || c == '>' || c == '"' || c == '(' || c == ')')
                    return false;
            foreach (char c in domain)
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '-'))
                    return false;

            if (domain.StartsWith(".") || domain.EndsWith(".") || domain.Contains("..")) return false;
            return domain.EndsWith(".invalid", StringComparison.Ordinal) && domain.Length > ".invalid".Length;
        }

        /// <summary>Whether a non-Wizard caller's suppressVerificationEmail request is honoured.</summary>
        public static bool Honour(string email, bool programmaticVerificationEnabled, Func<string, string> env = null) =>
            programmaticVerificationEnabled && IsDevelopmentEnvironment(env) && IsInvalidTestEmail(email);

        /// <summary>
        /// The single decision for a registration: is the verification email actually suppressed?
        /// A Wizard caller keeps the existing behaviour (honoured as requested); everyone else needs <see cref="Honour"/>.
        /// </summary>
        public static bool ShouldSuppress(bool requested, bool callerIsWizard, string email, bool programmaticVerificationEnabled, Func<string, string> env = null) =>
            requested && (callerIsWizard || Honour(email, programmaticVerificationEnabled, env));

        /// <summary>The operator switch's environment variable; <see cref="ConfigurationKey"/> is the same switch in app settings.</summary>
        public const string OperatorSwitchVariable = "OASIS_ALLOW_PROGRAMMATIC_VERIFICATION";
        public const string ConfigurationKey = "OASIS:AllowProgrammaticVerification";

        /// <summary>
        /// The operator switch for programmatic signup: <c>OASIS_ALLOW_PROGRAMMATIC_VERIFICATION=true</c> in the server's
        /// environment, or <c>OASIS:AllowProgrammaticVerification=true</c> in its configuration. Every register surface
        /// (REST and gRPC) reads it here. On its own it allows nothing; see <see cref="Honour"/>.
        /// </summary>
        public static bool OperatorEnabled(IConfiguration configuration, Func<string, string> env = null)
        {
            env ??= Environment.GetEnvironmentVariable;
            if (bool.TryParse(env(OperatorSwitchVariable), out var fromEnv) && fromEnv)
                return true;

            return configuration?.GetValue<bool>(ConfigurationKey, false) ?? false;
        }

        /// <summary>
        /// Whether a registration response may carry the new avatar's verification token: only for a Wizard caller, or when
        /// <see cref="ShouldSuppress"/> honoured the request to skip the email (so the caller is the one who verifies).
        /// Core also keeps the token on the avatar when an email could not be sent; that is for in-process callers only and
        /// never reaches an ordinary API caller, who verifies through the emailed link.
        /// </summary>
        public static bool MayReceiveVerificationToken(bool callerIsWizard, bool verificationEmailSuppressed) =>
            callerIsWizard || verificationEmailSuppressed;

        /// <summary>
        /// The message for a caller who gets no token although no verification email went out (emails disabled, or the send
        /// failed). Core's own message says the token is in the result, which is true only for a caller who may receive it.
        /// </summary>
        public const string EmailNotSentMessage =
            "Avatar Created Successfully, but the verification email could not be sent. The avatar cannot log in until its email is verified; please try again later or contact support.";

        /// <summary>
        /// Shapes the result of <c>AvatarManager.RegisterAsync</c> into the register reply. The avatar is Core's own hidden
        /// copy, and the token is shown on it (through <see cref="AvatarManager.HideAuthDetails"/>, in the avatar's own
        /// <c>VerificationToken</c> property) only when <paramref name="callerMayReceiveToken"/> is true. Core keeps the token
        /// for a caller who may not receive it only when no email was sent, so that caller gets
        /// <see cref="EmailNotSentMessage"/> rather than a message pointing at a token it does not have.
        /// </summary>
        public static OASISResult<IAvatar> RegistrationReply(AvatarManager avatarManager, OASISResult<IAvatar> registration, bool callerMayReceiveToken)
        {
            ArgumentNullException.ThrowIfNull(avatarManager);
            ArgumentNullException.ThrowIfNull(registration);

            IAvatar avatar = registration.Result;
            if (avatar == null)
                return registration;

            bool coreKeptToken = !string.IsNullOrEmpty(avatar.VerificationToken);
            registration.Result = avatarManager.HideAuthDetails(avatar, hideVerificationToken: registration.IsError || !callerMayReceiveToken);

            if (!registration.IsError && coreKeptToken && !callerMayReceiveToken)
                registration.Message = EmailNotSentMessage;

            return registration;
        }

        private static string Norm(string value) => string.IsNullOrWhiteSpace(value) ? "" : value.Trim().ToLowerInvariant();
    }
}

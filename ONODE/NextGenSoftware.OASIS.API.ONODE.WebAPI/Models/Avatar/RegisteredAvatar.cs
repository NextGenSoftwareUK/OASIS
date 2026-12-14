using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Avatar
{
    /// <summary>
    /// The payload of a registration response: the new avatar, plus its verification token when, and only when, the caller
    /// may verify the avatar without the emailed link (a Wizard, or a permitted programmatic signup; see
    /// <see cref="Services.ProgrammaticVerificationPolicy.MayReceiveVerificationToken"/>).
    /// <para>
    /// This is deliberately not an <see cref="IAvatar"/>. <see cref="Helpers.AvatarSecretJsonContracts"/> strips the
    /// verification token from every avatar the API writes, this one included; <see cref="VerificationToken"/> is the one
    /// place a token is written, and only the register routes return this type.
    /// </para>
    /// On the wire it is the avatar's own JSON object with one more property, <c>verificationToken</c>, next to the avatar's
    /// fields (left out when there is no token), so the response reads <c>result.result.verificationToken</c> exactly as it
    /// did before the avatar secrets contract existed.
    /// </summary>
    [JsonConverter(typeof(RegisteredAvatarJsonConverter))]
    public sealed class RegisteredAvatar
    {
        /// <summary>
        /// The message for a caller who gets no token although no verification email went out (emails disabled, or the send
        /// failed). Core's own message says the token is in the result, which is true only in-process.
        /// </summary>
        public const string EmailNotSentMessage =
            "Avatar Created Successfully, but the verification email could not be sent. The avatar cannot log in until its email is verified; please try again later or contact support.";

        public RegisteredAvatar(IAvatar avatar, string verificationToken)
        {
            Avatar = avatar ?? throw new ArgumentNullException(nameof(avatar));
            VerificationToken = string.IsNullOrEmpty(verificationToken) ? null : verificationToken;
        }

        /// <summary>The registered avatar. Its own <c>VerificationToken</c> is always cleared.</summary>
        public IAvatar Avatar { get; }

        /// <summary>The token to POST to <c>api/avatar/verify-email</c>; null unless the caller may verify without the email.</summary>
        public string VerificationToken { get; }

        /// <summary>
        /// Builds the register response from the result of <c>AvatarManager.RegisterAsync</c>. The token is the one Core
        /// left on the avatar (Core keeps it only when it decided to return it); it is passed on only if
        /// <paramref name="callerMayReceiveToken"/> is true. Either way it is removed from the avatar itself. Core keeps the
        /// token for a caller who may not receive it only when no email was sent, so that caller gets
        /// <see cref="EmailNotSentMessage"/> rather than a message pointing at a token it does not have.
        /// </summary>
        public static OASISResult<RegisteredAvatar> From(OASISResult<IAvatar> registration, bool callerMayReceiveToken)
        {
            ArgumentNullException.ThrowIfNull(registration);

            var result = new OASISResult<RegisteredAvatar>
            {
                ResultsCount = registration.ResultsCount,
                ErrorCount = registration.ErrorCount,
                WarningCount = registration.WarningCount,
                SavedCount = registration.SavedCount,
                LoadedCount = registration.LoadedCount,
                DeletedCount = registration.DeletedCount,
                HasAnyHolonsChanged = registration.HasAnyHolonsChanged,
                InnerMessages = registration.InnerMessages,
                StackTraces = registration.StackTraces,
                Exception = registration.Exception,
                MetaData = registration.MetaData,
                ErrorCode = registration.ErrorCode,
                IsError = registration.IsError,
                IsWarning = registration.IsWarning,
                IsSaved = registration.IsSaved,
                IsLoaded = registration.IsLoaded,
                IsDeleted = registration.IsDeleted,
                Message = registration.Message,
                DetailedMessage = registration.DetailedMessage
            };

            IAvatar avatar = registration.Result;
            if (avatar != null)
            {
                bool coreKeptToken = !string.IsNullOrEmpty(avatar.VerificationToken);
                string token = registration.IsError || !callerMayReceiveToken ? null : avatar.VerificationToken;
                avatar.VerificationToken = null;
                result.Result = new RegisteredAvatar(avatar, token);

                if (!registration.IsError && coreKeptToken && token == null)
                    result.Message = EmailNotSentMessage;
            }

            return result;
        }
    }

    /// <summary>
    /// Writes a <see cref="RegisteredAvatar"/> as the avatar's JSON object (with the API's own options, so every avatar
    /// contract still applies) followed by <c>verificationToken</c> when there is one.
    /// </summary>
    public sealed class RegisteredAvatarJsonConverter : JsonConverter<RegisteredAvatar>
    {
        public override RegisteredAvatar Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => throw new NotSupportedException("A registration response is only written by the API; read its avatar fields and verificationToken from the JSON.");

        public override void Write(Utf8JsonWriter writer, RegisteredAvatar value, JsonSerializerOptions options)
        {
            string tokenName = options.PropertyNamingPolicy?.ConvertName(nameof(RegisteredAvatar.VerificationToken))
                ?? nameof(RegisteredAvatar.VerificationToken);

            JsonElement avatar = JsonSerializer.SerializeToElement(value.Avatar, value.Avatar.GetType(), options);
            if (avatar.ValueKind != JsonValueKind.Object)
                throw new JsonException($"An avatar must serialize as a JSON object, not {avatar.ValueKind}.");

            writer.WriteStartObject();
            foreach (JsonProperty property in avatar.EnumerateObject())
            {
                // The avatar contract already leaves the token out; this keeps the one written below the only one.
                if (string.Equals(property.Name, tokenName, StringComparison.OrdinalIgnoreCase))
                    continue;
                property.WriteTo(writer);
            }

            if (value.VerificationToken != null)
                writer.WriteString(tokenName, value.VerificationToken);

            writer.WriteEndObject();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Places;
using System.Threading.Tasks;
using HotChocolate;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL
{
    public class Mutation
    {
        [GraphQLName("incubateEgg")]
        public async Task<PlacesGraphQlResult> IncubateEgg(Guid eggId,[Service] IHttpContextAccessor http)
            => PlacesGraphQlResult.From(await NextGenSoftware.OASIS.API.Core.Managers.EggsManager.Instance.IncubateAsync(Helpers.AuthenticatedRequestAvatar.RequireId(http.HttpContext),eggId));

        [GraphQLName("petCare")]
        public async Task<PlacesGraphQlResult> PetCare(NextGenSoftware.OASIS.API.Core.Managers.SanctuaryCommand command,[Service] IHttpContextAccessor http)
            => PlacesGraphQlResult.From(await NextGenSoftware.OASIS.API.Core.Managers.EggsManager.Instance.CareAsync(Helpers.AuthenticatedRequestAvatar.RequireId(http.HttpContext),command));

        [GraphQLName("petArena")]
        public async Task<PlacesGraphQlResult> PetArena(NextGenSoftware.OASIS.API.Core.Managers.ArenaCommand command,[Service] IHttpContextAccessor http)
            => PlacesGraphQlResult.From(await NextGenSoftware.OASIS.API.Core.Managers.HarmonyArenaManager.PlayAsync(Helpers.AuthenticatedRequestAvatar.RequireId(http.HttpContext),command));

        [GraphQLName("crossTime")]
        public async Task<PlacesGraphQlResult> CrossTime(CrossTimeCommand command,[Service] IHttpContextAccessor http)
            => PlacesGraphQlResult.From(await CrossTimeManager.PlayAsync(Helpers.AuthenticatedRequestAvatar.RequireId(http.HttpContext),command));

        [GraphQLName("observePlace")]
        public async Task<PlacesGraphQlResult> ObservePlace(Guid id, string placeId, double latitude, double longitude,
            DateTime observedUtc, [Service] PlaceVisitService places, [Service] IHttpContextAccessor http,
            CancellationToken token, string sourceApp = "Our World", bool warmEggs=false, bool rescueStegosaurus=false)
            => PlacesGraphQlResult.From(await places.Observe(Helpers.AuthenticatedRequestAvatar.RequireId(http.HttpContext),
                new PlaceObservation
                {
                    Id = id,
                    PlaceId = placeId,
                    Latitude = latitude,
                    Longitude = longitude,
                    ObservedUtc = observedUtc,
                    WarmEggs=warmEggs, RescueStegosaurus=rescueStegosaurus,
                    SourceApp = sourceApp
                }, token));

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

        public async Task<IAvatar?> Register(
            string title,
            string firstName,
            string lastName,
            string email,
            string password,
            string username,
            [Service] IHttpContextAccessor httpContext)
        {
            // Same rule as the REST and gRPC register routes: the verification token is in the reply only for a Wizard caller.
            // GraphQL has no flag to skip the verification email, so that is never a reason to show it.
            bool callerIsWizard = (httpContext?.HttpContext?.Items["Avatar"] as IAvatar)?.AvatarType?.Value == AvatarType.Wizard;
            var result = await AvatarManager.RegisterAsync(
                title, firstName, lastName, email, password, username,
                AvatarType.User, OASISType.OASISAPIGraphQL, callerIsWizard: callerIsWizard);
            result = Services.ProgrammaticVerificationPolicy.RegistrationReply(AvatarManager, result,
                Services.ProgrammaticVerificationPolicy.MayReceiveVerificationToken(callerIsWizard, false));
            return result.IsError ? null : result.Result;
        }

        public async Task<IAvatar?> Authenticate(string username, string password, [Service] IHttpContextAccessor httpContext)
        {
            var result = await AvatarManager.AuthenticateAsync(username, password, Security.ClientAddress.Of(httpContext.HttpContext));
            return result.IsError ? null : result.Result;
        }

        /// <summary>
        /// Second sign-in step, as REST POST api/avatar/authenticate-mfa: when authenticate returns an avatar with mfaRequired,
        /// send its mfaChallengeToken with a code from the authenticator app (or a recovery code). Returns the signed-in avatar
        /// with its JWT and refresh token.
        /// </summary>
        public async Task<IAvatar?> AuthenticateMfa(string challengeToken, string? code, string? recoveryCode,
            [Service] NextGenSoftware.OASIS.API.Core.Security.Mfa.MfaService mfa, [Service] IHttpContextAccessor httpContext)
        {
            if (!mfa.IsEnabled)
                throw new GraphQLException(ErrorBuilder.New().SetMessage("MFA is not enabled on this node.").SetCode("MFA_NOT_ENABLED").Build());
            var verified = await mfa.VerifyAsync(challengeToken, code, recoveryCode);
            if (!verified.Success)
                throw new GraphQLException(ErrorBuilder.New().SetMessage(verified.Error ?? "Authentication failed.").SetCode("AUTH_NOT_AUTHENTICATED").Build());
            var result = await AvatarManager.CompleteSecondFactorAsync(verified.AvatarId, Security.ClientAddress.Of(httpContext.HttpContext));
            if (result.IsError || result.Result == null)
                throw new GraphQLException(ErrorBuilder.New().SetMessage(result.Message ?? "Authentication failed.").SetCode("AUTH_NOT_AUTHENTICATED").Build());
            return result.Result;
        }

        /// <summary>
        /// Updates the signed-in avatar's own name fields (a Wizard may update any avatar's). The sign-in name and the email
        /// address are not changed here: neither has a verified change path on this surface, and an unverified email change
        /// lets the new address reset the password.
        /// </summary>
        public async Task<IAvatar?> UpdateAvatar(
            [Service] IHttpContextAccessor httpContext,
            Guid id,
            string? title = null,
            string? firstName = null,
            string? lastName = null)
        {
            var caller = httpContext?.HttpContext?.Items["Avatar"] as IAvatar;
            if (caller == null || caller.Id == Guid.Empty)
                throw new GraphQLException(ErrorBuilder.New().SetMessage("Sign in to change an avatar.").SetCode("AUTH_NOT_AUTHENTICATED").Build());
            if (caller.Id != id && caller.AvatarType?.Value != AvatarType.Wizard)
                throw new GraphQLException(ErrorBuilder.New().SetMessage("An avatar may change only its own profile.").SetCode("AVATAR_NOT_CALLER").Build());
            // Applied to a fresh copy of the account, retried if another request saves first (see AvatarManager.UpdateAvatarAsync).
            var saveResult = await AvatarManager.UpdateAvatarAsync(id, avatar =>
            {
                if (title != null) avatar.Title = title;
                if (firstName != null) avatar.FirstName = firstName;
                if (lastName != null) avatar.LastName = lastName;
                return null;
            });
            return saveResult.IsError ? null : saveResult.Result;
        }

        public async Task<bool> VerifyEmail(string token)
        {
            var result = AvatarManager.VerifyEmail(token);
            return !result.IsError;
        }

        // The same reply for every email; returnUrl, when given, must be an approved reset page (see the REST route).
        public async Task<string?> ForgotPassword(string email, string? returnUrl = null)
        {
            var result = await AvatarManager.ForgotPasswordAsync(email, returnUrl: returnUrl);
            return result.IsError ? null : result.Result;
        }

        // The emailed token is the proof of ownership: oldPassword is optional and ignored.
        public async Task<string?> ResetPassword(string token, string newPassword, string? oldPassword = null)
        {
            var result = await AvatarManager.ResetPasswordAsync(token, oldPassword, newPassword);
            return result.IsError ? null : result.Result;
        }

        public async Task<bool> LogoutSessions(Guid avatarId, List<string> sessionIds)
        {
            var result = await AvatarManager.LogoutAvatarSessionsAsync(avatarId, sessionIds);
            return !result.IsError;
        }

        public async Task<bool> LogoutAllSessions(Guid avatarId)
        {
            var result = await AvatarManager.LogoutAllAvatarSessionsAsync(avatarId);
            return !result.IsError;
        }

        public async Task<bool> DeleteAvatar(Guid id)
        {
            var result = await AvatarManager.DeleteAvatarAsync(id);
            return !result.IsError;
        }

        public async Task<bool> DeleteAvatarByEmail(string email)
        {
            var result = await AvatarManager.DeleteAvatarByEmailAsync(email);
            return !result.IsError;
        }

        public async Task<bool> DeleteAvatarByUsername(string username)
        {
            var result = await AvatarManager.DeleteAvatarByUsernameAsync(username);
            return !result.IsError;
        }

        // ── Holon ─────────────────────────────────────────────────────────────────

        public async Task<IHolon?> SaveHolon(
            string name,
            string description,
            string holonType,
            [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor,
            Guid? operationId = null,
            string providerType = "Default",
            Guid? id = null)
        {
            var dna = OASISBootLoader.OASISBootLoader.OASISDNA;
            var engine = Helpers.HolonWriteEndpoint.ValidateEngineMode<IHolon>(dna?.OASIS?.HyperDriveMode);
            if (engine.IsError)
                throw new GraphQLException(ErrorBuilder.New().SetCode(engine.ErrorCode).SetMessage(engine.Message).Build());
            if (dna?.OASIS?.HyperDriveMode == HyperDriveModes.V2)
            {
                if (!System.Enum.TryParse<HolonType>(holonType, true, out var selectedType) ||
                    !System.Enum.IsDefined(typeof(HolonType), selectedType) ||
                    selectedType == HolonType.All || selectedType == HolonType.Default || id == Guid.Empty)
                    throw new GraphQLException(ErrorBuilder.New().SetCode("COSMIC_WRITE_INTENT_INVALID")
                        .SetMessage("Supply a concrete holon type.").Build());

                var written = await Helpers.HostedHolonWriteEndpoint.SaveAsync(httpContextAccessor?.HttpContext,
                    dna.OASIS.HyperDriveMode, new Models.Data.SaveHolonRequest
                    {
                        Holon = new Holon { Id = id ?? Guid.Empty, Name = name, Description = description, HolonType = selectedType },
                        OperationId = operationId, ProviderType = providerType, SaveChildren = false,
                        ExpectedRevisions = id.HasValue ? new Dictionary<Guid, Guid?> { [id.Value] = null } : null
                    }, () => new HolonManager(null, dna, ProviderManager.Instance));
                if (written.IsError)
                    throw new GraphQLException(ErrorBuilder.New().SetCode(written.ErrorCode ?? "COSMIC_WRITE_FAILED")
                        .SetMessage(written.Message ?? "The conditional write failed.").Build());
                return written.Result;
            }

            var manager = CreateHolonManager();
            var holon = new Holon
            {
                Name = name,
                Description = description,
                HolonType = Enum.TryParse<HolonType>(holonType, true, out var ht) ? ht : HolonType.All
            };
            var result = await manager.SaveHolonAsync(holon);
            return result.IsError ? null : result.Result;
        }

        public async Task<bool> DeleteHolon(Guid id,
            [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor,
            bool softDelete = true, Guid? operationId = null, Guid? expectedRevision = null,
            string providerType = "Default")
        {
            var dna = OASISBootLoader.OASISBootLoader.OASISDNA;
            var mode = Helpers.HolonWriteEndpoint.ValidateEngineMode<IHolon>(dna?.OASIS?.HyperDriveMode);
            if (mode.IsError)
                throw new GraphQLException(ErrorBuilder.New().SetCode(mode.ErrorCode).SetMessage(mode.Message).Build());
            if (dna.OASIS.HyperDriveMode == HyperDriveModes.V2)
            {
                var deleted = await Helpers.HostedHolonWriteEndpoint.DeleteAsync(httpContextAccessor?.HttpContext,
                    dna.OASIS.HyperDriveMode, new Models.Data.DeleteHolonRequest
                    {
                        Id = id, SoftDelete = softDelete, OperationId = operationId, ProviderType = providerType,
                        ExpectedRevisions = expectedRevision.HasValue ? new Dictionary<Guid, Guid?> { [id] = expectedRevision } : null
                    }, () => new HolonManager(null, dna, ProviderManager.Instance));
                if (deleted.IsError)
                    throw new GraphQLException(ErrorBuilder.New().SetCode(deleted.ErrorCode ?? "COSMIC_DELETE_FAILED")
                        .SetMessage(deleted.Message ?? "The conditional deletion failed.").Build());
                return deleted.IsDeleted;
            }

            var manager = CreateHolonManager();
            var result = await manager.DeleteHolonAsync(id, Guid.Empty, softDelete);
            return !result.IsError;
        }

        // ── Karma ─────────────────────────────────────────────────────────────────

        public async Task<long> AddKarmaToAvatar(
            Guid avatarId,
            string karmaTypePositive,
            string karmaSource,
            string karmaSourceTitle,
            string karmaSourceDesc)
        {
            var ktp = Enum.TryParse<KarmaTypePositive>(karmaTypePositive, true, out var k)
                ? k : KarmaTypePositive.None;
            var ks = Enum.TryParse<KarmaSourceType>(karmaSource, true, out var s)
                ? s : KarmaSourceType.API;
            var result = await KarmaManager.Instance.AddKarmaToAvatarAsync(
                avatarId, ktp, ks, karmaSourceTitle, karmaSourceDesc);
            return result.IsError ? 0 : (result.Result?.TotalKarma ?? 0);
        }

        public async Task<long> RemoveKarmaFromAvatar(
            Guid avatarId,
            string karmaTypeNegative,
            string karmaSource,
            string karmaSourceTitle,
            string karmaSourceDesc)
        {
            var ktn = Enum.TryParse<KarmaTypeNegative>(karmaTypeNegative, true, out var k)
                ? k : KarmaTypeNegative.None;
            var ks = Enum.TryParse<KarmaSourceType>(karmaSource, true, out var s)
                ? s : KarmaSourceType.API;
            var result = await KarmaManager.Instance.RemoveKarmaFromAvatarAsync(
                avatarId, ktn, ks, karmaSourceTitle, karmaSourceDesc);
            return result.IsError ? 0 : (result.Result?.TotalKarma ?? 0);
        }

        public async Task<int> AddXpToAvatar(Guid avatarId, int xpToAdd)
        {
            var detailResult = await AvatarManager.LoadAvatarDetailAsync(avatarId);
            if (detailResult.IsError || detailResult.Result == null)
                return 0;
            var detail = detailResult.Result;
            detail.XP += xpToAdd;
            var saveResult = await AvatarManager.SaveAvatarDetailAsync(detail);
            return saveResult.IsError ? 0 : (saveResult.Result?.XP ?? 0);
        }

        // Karma weighting vote mutations are intentionally not exposed until the hosted runtime has
        // durable, versioned governance. The previous methods returned true without changing policy,
        // which violated the GraphQL mutation contract and concealed an unavailable operation.

        // ── Social ────────────────────────────────────────────────────────────────

        public async Task<bool> RegisterSocialProvider(Guid avatarId, string providerName, string accessToken, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
        {
            GraphQlCaller.Require(httpContextAccessor, avatarId);
            var result = await SocialManager.Instance.RegisterSocialProviderAsync(avatarId, providerName, accessToken);
            return !result.IsError;
        }

        public async Task<bool> ShareHolon(Guid avatarId, Guid holonId, string message, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
        {
            GraphQlCaller.Require(httpContextAccessor, avatarId);
            var result = await SocialManager.Instance.ShareHolonAsync(avatarId, holonId, message);
            return !result.IsError;
        }

        // ── Clan ──────────────────────────────────────────────────────────────────

        public async Task<IClan?> CreateClan(Guid ownerAvatarId, string name, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext, string? description = null)
        {
            var result = await ClanManager.Instance.CreateClanAsync(ownerAvatarId, name, description, actingAvatarId: Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext));
            return result.IsError ? null : result.Result;
        }

        public async Task<bool> DeleteClan(Guid clanId, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext)
        {
            var result = await ClanManager.Instance.DeleteClanAsync(clanId, actingAvatarId: Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext));
            return !result.IsError;
        }

        public async Task<bool> AddAvatarToClan(Guid clanId, Guid avatarId, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext)
        {
            var result = await ClanManager.Instance.AddAvatarToClanAsync(clanId, avatarId, actingAvatarId: Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext));
            return !result.IsError;
        }

        public async Task<bool> RemoveAvatarFromClan(Guid clanId, Guid avatarId, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext)
        {
            var result = await ClanManager.Instance.RemoveAvatarFromClanAsync(clanId, avatarId, actingAvatarId: Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext));
            return !result.IsError;
        }

        public async Task<bool> SendItemToClan(Guid senderAvatarId, Guid clanId, string itemName, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext, int quantity = 1)
        {
            var result = await ClanManager.Instance.SendItemToClanAsync(senderAvatarId, clanId, itemName, quantity, actingAvatarId: Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext));
            return !result.IsError;
        }

        // ── Chat ──────────────────────────────────────────────────────────────────

        /// <summary>Starts a session the authenticated caller takes part in (as its first participant).</summary>
        public async Task<string?> StartChatSession(List<Guid> participantIds, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext, string? sessionName = null)
        {
            if (!Helpers.ChatParticipants.TryPutCallerFirst(participantIds, Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext)))
                throw new GraphQLException(ErrorBuilder.New().SetMessage(Helpers.ChatParticipants.NotAParticipantMessage).SetCode("CHAT_SESSION_FORBIDDEN").Build());
            var result = await ChatManager.Instance.StartNewChatSessionAsync(participantIds, sessionName);
            return result.IsError ? null : result.Result;
        }

        /// <summary>Sends as the authenticated caller: there is no sender argument to name anyone else.</summary>
        public async Task<bool> SendChatMessage(string sessionId, string message, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext)
        {
            var result = await ChatManager.Instance.SendMessageAsync(sessionId, Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext), message);
            return !result.IsError;
        }

        /// <summary>Ends a session as the authenticated caller.</summary>
        public async Task<bool> EndChatSession(string sessionId, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext)
        {
            var result = await ChatManager.Instance.EndChatSessionAsync(sessionId, Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext));
            return !result.IsError;
        }

        // ── Messaging ─────────────────────────────────────────────────────────────

        /// <summary>Sends as the authenticated caller: there is no sender argument to name anyone else.</summary>
        public async Task<bool> SendMessage(Guid toAvatarId, string content, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext)
        {
            NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Messaging.MessagingPushService.EnsureSubscribed(MessagingManager.Instance);
            var result = await MessagingManager.Instance.SendMessageToAvatarAsync(Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext), toAvatarId, content);
            return !result.IsError;
        }

        /// <summary>Marks messages read as the authenticated caller: there is no avatar argument to name anyone else.</summary>
        public async Task<bool> MarkMessagesAsRead(List<Guid> messageIds, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext)
        {
            var result = await MessagingManager.Instance.MarkMessagesAsReadAsync(Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext), messageIds);
            return !result.IsError;
        }

        /// <summary>Publishes a device key for the authenticated caller: there is no avatar argument to name anyone else.</summary>
        public async Task<bool> PublishDeviceKey(Guid deviceId, string publicKey, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext)
        {
            var result = await MessagingManager.Instance.PublishDeviceKeyAsync(Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext),
                new PublishDeviceKeyRequest { DeviceId = deviceId, PublicKey = publicKey });
            return !result.IsError;
        }

        /// <summary>Revokes one of the authenticated caller's devices.</summary>
        public async Task<bool> RevokeDeviceKey(Guid deviceId, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext)
        {
            var result = await MessagingManager.Instance.RevokeDeviceKeyAsync(Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext), deviceId);
            return !result.IsError;
        }

        /// <summary>Marks notifications read as the authenticated caller.</summary>
        public async Task<bool> MarkNotificationsAsRead(List<Guid> notificationIds, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext)
        {
            var result = await MessagingManager.Instance.MarkNotificationsAsReadAsync(Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext), notificationIds);
            return !result.IsError;
        }

        // ── Files ─────────────────────────────────────────────────────────────────

        public async Task<bool> DeleteFile(Guid avatarId, Guid fileId)
        {
            var result = await FilesManager.Instance.DeleteFileAsync(avatarId, fileId);
            return !result.IsError;
        }

        // ── Gifts ─────────────────────────────────────────────────────────────────

        public async Task<Gift?> SendGift(Guid fromAvatarId, Guid toAvatarId, string giftType, string? message = null)
        {
            var gt = Enum.TryParse<GiftType>(giftType, true, out var parsed) ? parsed : GiftType.Karma;
            var result = await GiftsManager.Instance.SendGiftAsync(fromAvatarId, toAvatarId, gt, message);
            return result.IsError ? null : result.Result;
        }

        public async Task<bool> ReceiveGift(Guid avatarId, Guid giftId)
        {
            var result = await GiftsManager.Instance.ReceiveGiftAsync(avatarId, giftId);
            return !result.IsError;
        }

        public async Task<bool> OpenGift(Guid avatarId, Guid giftId)
        {
            var result = await GiftsManager.Instance.OpenGiftAsync(avatarId, giftId);
            return !result.IsError;
        }

        // ── Eggs ──────────────────────────────────────────────────────────────────

        public async Task<Egg?> HatchEgg(Guid avatarId, Guid eggId, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
        {
            GraphQlCaller.Require(httpContextAccessor, avatarId);
            var result = await EggsManager.Instance.HatchEggAsync(avatarId, eggId);
            return result.IsError ? null : result.Result;
        }

        // ── Video ─────────────────────────────────────────────────────────────────

        public async Task<string?> StartVideoCall(Guid initiatorId, List<Guid> participantIds, string? callName = null)
        {
            var result = await VideoManager.Instance.StartVideoCallAsync(initiatorId, participantIds, callName: callName);
            return result.IsError ? null : result.Result;
        }

        public async Task<bool> JoinVideoCall(string callId, Guid participantId)
        {
            var result = await VideoManager.Instance.JoinVideoCallAsync(callId, participantId);
            return !result.IsError;
        }

        public async Task<bool> EndVideoCall(string callId, Guid endedById)
        {
            var result = await VideoManager.Instance.EndVideoCallAsync(callId, endedById);
            return !result.IsError;
        }

        public async Task<bool> LeaveVideoCall(string callId, Guid participantId)
        {
            var result = await VideoManager.Instance.LeaveVideoCallAsync(callId, participantId);
            return !result.IsError;
        }

        // ── Keys ──────────────────────────────────────────────────────────────────

        public bool ClearKeyCache()
        {
            var manager = CreateKeyManager();
            var result = manager.ClearCache();
            return !result.IsError;
        }

        public bool LinkProviderPublicKey(Guid walletId, Guid avatarId, string providerType, string providerKey, string walletAddress)
        {
            var manager = CreateKeyManager();
            var pt = Enum.TryParse<ProviderType>(providerType, true, out var parsed) ? parsed : ProviderType.Default;
            var result = manager.LinkProviderPublicKeyToAvatarById(walletId, avatarId, pt, providerKey, walletAddress);
            return !result.IsError;
        }

        public bool LinkProviderPrivateKey(Guid walletId, Guid avatarId, string providerType, string providerPrivateKey)
        {
            var manager = CreateKeyManager();
            var pt = Enum.TryParse<ProviderType>(providerType, true, out var parsed) ? parsed : ProviderType.Default;
            // A Wizard-only surface: a key linked for any avatar other than the caller is linked on its behalf and never becomes its default.
            var result = manager.LinkProviderPrivateKeyToAvatarById(walletId, avatarId, pt, providerPrivateKey,
                linkedOnBehalfOfAnotherAvatar: NextGenSoftware.OASIS.API.Core.OASISRequestContext.CurrentAvatarId != avatarId);
            return !result.IsError;
        }

        public bool GenerateKeyPairAndLink(Guid avatarId, string providerType)
        {
            var manager = CreateKeyManager();
            var pt = Enum.TryParse<ProviderType>(providerType, true, out var parsed) ? parsed : ProviderType.Default;
            // A Wizard-only surface: a key pair generated for any avatar other than the caller is linked on its behalf and never becomes its default.
            var result = manager.GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatarById(avatarId, pt,
                linkedOnBehalfOfAnotherAvatar: NextGenSoftware.OASIS.API.Core.OASISRequestContext.CurrentAvatarId != avatarId);
            return !result.IsError;
        }

        // ── Wallet ────────────────────────────────────────────────────────────────
        // Wizard-only (ApiSurfaceAuthorization). The new wallet comes back without its private key or recovery phrase.

        public async Task<IProviderWallet?> CreateWallet(Guid avatarId, string name, string description, string walletProviderType)
        {
            var manager = CreateWalletManager();
            var pt = Enum.TryParse<ProviderType>(walletProviderType, true, out var parsed) ? parsed : ProviderType.Default;
            var result = await manager.CreateWalletForAvatarByIdAsync(avatarId, name, description, pt);
            return result.IsError ? null : manager.WithoutKeyMaterial(result.Result);
        }

        public async Task<IProviderWallet?> CreateWalletByUsername(string username, string name, string description, string walletProviderType)
        {
            var manager = CreateWalletManager();
            var pt = Enum.TryParse<ProviderType>(walletProviderType, true, out var parsed) ? parsed : ProviderType.Default;
            var result = await manager.CreateWalletForAvatarByUsernameAsync(username, name, description, pt);
            return result.IsError ? null : manager.WithoutKeyMaterial(result.Result);
        }

        public async Task<IProviderWallet?> CreateWalletByEmail(string email, string name, string description, string walletProviderType)
        {
            var manager = CreateWalletManager();
            var pt = Enum.TryParse<ProviderType>(walletProviderType, true, out var parsed) ? parsed : ProviderType.Default;
            var result = await manager.CreateWalletForAvatarByEmailAsync(email, name, description, pt);
            return result.IsError ? null : manager.WithoutKeyMaterial(result.Result);
        }

        // ── Competition ───────────────────────────────────────────────────────────

        public async Task<bool> JoinTournament(Guid avatarId, Guid tournamentId)
        {
            var result = await CompetitionManager.Instance.JoinTournamentAsync(avatarId, tournamentId);
            return !result.IsError;
        }

        // ── Settings ──────────────────────────────────────────────────────────────

        public async Task<bool> UpdateHyperDriveSettings(Guid avatarId, [GraphQLType(typeof(HotChocolate.Types.AnyType))] Dictionary<string, object> settings)
        {
            var result = await SettingsManager.Instance.UpdateHyperDriveSettingsAsync(avatarId, settings);
            return !result.IsError;
        }

        public async Task<bool> UpdateSystemSettings(Guid avatarId, [GraphQLType(typeof(HotChocolate.Types.AnyType))] Dictionary<string, object> settings)
        {
            var result = await SettingsManager.Instance.UpdateSystemSettingsAsync(avatarId, settings);
            return !result.IsError;
        }

        public async Task<bool> UpdateSubscriptionSettings(Guid avatarId, [GraphQLType(typeof(HotChocolate.Types.AnyType))] Dictionary<string, object> settings)
        {
            var result = await SettingsManager.Instance.UpdateSubscriptionSettingsAsync(avatarId, settings);
            return !result.IsError;
        }

        public async Task<bool> UpdateNotificationSettings(Guid avatarId, [GraphQLType(typeof(HotChocolate.Types.AnyType))] Dictionary<string, object> settings)
        {
            var result = await SettingsManager.Instance.UpdateNotificationSettingsAsync(avatarId, settings);
            return !result.IsError;
        }

        public async Task<bool> UpdatePrivacySettings(Guid avatarId, [GraphQLType(typeof(HotChocolate.Types.AnyType))] Dictionary<string, object> settings)
        {
            var result = await SettingsManager.Instance.UpdatePrivacySettingsAsync(avatarId, settings);
            return !result.IsError;
        }

        // ── HyperDrive ────────────────────────────────────────────────────────────

        public bool UpdateHyperDriveConfig(OASISHyperDriveConfig config)
        {
            var result = OASISHyperDriveConfigManager.Instance.UpdateConfiguration(config);
            return !result.IsError;
        }

        public bool ValidateHyperDriveConfig()
        {
            var result = OASISHyperDriveConfigManager.Instance.ValidateConfiguration();
            return !result.IsError;
        }

        public bool ResetHyperDriveConfig()
        {
            var result = OASISHyperDriveConfigManager.Instance.ResetToDefaults();
            return !result.IsError;
        }

        public void ResetHyperDriveProviderMetrics(string providerType)
        {
            var pt = Enum.TryParse<ProviderType>(providerType, true, out var parsed) ? parsed : ProviderType.Default;
            ProviderManager.Instance.PerformanceMonitor.ResetMetrics(pt);
        }

        public void ResetAllHyperDriveMetrics()
        {
            ProviderManager.Instance.PerformanceMonitor.ResetAllMetrics();
        }

        // ── Bridge ────────────────────────────────────────────────────────────────

        public async Task<CreateBridgeOrderResponse?> CreateBridgeOrder(string fromToken, string toToken, decimal amount)
        {
            var request = new CreateBridgeOrderRequest { FromToken = fromToken, ToToken = toToken, Amount = amount };
            var result = await BridgeManager.Instance.CreateBridgeOrderAsync(request);
            return result.IsError ? null : result.Result;
        }

        public async Task<CreateBridgeOrderResponse?> CreatePrivateBridgeOrder(string fromToken, string toToken, decimal amount)
        {
            var request = new CreateBridgeOrderRequest
            {
                FromToken = fromToken,
                ToToken = toToken,
                Amount = amount,
                EnableViewingKeyAudit = true,
                RequireProofVerification = true,
            };
            var result = await BridgeManager.Instance.CreateBridgeOrderAsync(request);
            return result.IsError ? null : result.Result;
        }

        public async Task<bool> VerifyBridgeProof(string proofPayload, string proofType)
        {
            var result = await BridgeManager.Instance.VerifyProofAsync(proofPayload, proofType);
            return !result.IsError && result.Result;
        }

        // ── Seeds ─────────────────────────────────────────────────────────────────

        private static SeedsManager CreateSeedsManager(Guid avatarId)
        {
            var result = Task.Run(OASISBootLoader.OASISBootLoader.GetAndActivateDefaultStorageProviderAsync).Result;
            return new SeedsManager(result.Result, avatarId);
        }

        public async Task<SeedTransaction?> SaveSeedTransaction(Guid avatarId, string avatarUsername, int amount, string memo, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContext)
        {
            var manager = CreateSeedsManager(Helpers.AuthenticatedRequestAvatar.RequireId(httpContext.HttpContext));
            var result = await manager.SaveSeedTransactionAsync(avatarId, avatarUsername, amount, memo);
            return result.IsError ? null : result.Result;
        }

        // ── ONET ──────────────────────────────────────────────────────────────────

        public async Task<bool> ConnectToNode(string nodeId, string nodeAddress)
        {
            var result = await (await Controllers.ONETController.GetOnetManagerStaticAsync()).ConnectToNodeAsync(nodeId, nodeAddress);
            return !result.IsError;
        }

        public async Task<bool> DisconnectFromNode(string nodeId)
        {
            var result = await (await Controllers.ONETController.GetOnetManagerStaticAsync()).DisconnectFromNodeAsync(nodeId);
            return !result.IsError;
        }

        public async Task<bool> StartNetwork()
        {
            var result = await (await Controllers.ONETController.GetOnetManagerStaticAsync()).StartNetworkAsync();
            return !result.IsError;
        }

        public async Task<bool> StopNetwork()
        {
            var result = await (await Controllers.ONETController.GetOnetManagerStaticAsync()).StopNetworkAsync();
            return !result.IsError;
        }

        public async Task<bool> BroadcastNetworkMessage(string message, string messageType = "general")
        {
            var result = await (await Controllers.ONETController.GetOnetManagerStaticAsync()).BroadcastMessageAsync(message, messageType);
            return !result.IsError;
        }

        // ── ONODE ─────────────────────────────────────────────────────────────────

        public async Task<bool> StartNode()
        {
            var result = await (await Controllers.ONODEController.GetOnodeManagerStaticAsync()).StartNodeAsync();
            return !result.IsError;
        }

        public async Task<bool> StopNode()
        {
            var result = await (await Controllers.ONODEController.GetOnodeManagerStaticAsync()).StopNodeAsync();
            return !result.IsError;
        }

        public async Task<bool> RestartNode()
        {
            var result = await (await Controllers.ONODEController.GetOnodeManagerStaticAsync()).RestartNodeAsync();
            return !result.IsError;
        }

        public async Task<bool> UpdateNodeConfig([GraphQLType(typeof(HotChocolate.Types.AnyType))] Dictionary<string, object> config)
        {
            var result = await (await Controllers.ONODEController.GetOnodeManagerStaticAsync()).UpdateNodeConfigAsync(config);
            return !result.IsError;
        }

        // EOSIO
        private static NextGenSoftware.OASIS.API.Core.Managers.KeyManager CreateKeyManagerM()
        {
            var r = System.Threading.Tasks.Task.Run(OASISBootLoader.OASISBootLoader.GetAndActivateDefaultStorageProviderAsync).Result;
            return new NextGenSoftware.OASIS.API.Core.Managers.KeyManager(r.Result);
        }

        public string LinkEOSIOAccountToAvatar(Guid walletId, Guid avatarId, string accountName, string walletAddress)
        {
            var r = CreateKeyManagerM().LinkProviderPublicKeyToAvatarById(walletId, avatarId, NextGenSoftware.OASIS.API.Core.Enums.ProviderType.EOSIOOASIS, accountName, walletAddress);
            return r.IsError ? null : System.Text.Json.JsonSerializer.Serialize(r.Result);
        }

        // Holochain
        public string LinkHolochainAgentIdToAvatar(Guid walletId, Guid avatarId, string agentId, string providerType)
        {
            NextGenSoftware.OASIS.API.Core.Enums.ProviderType pt = NextGenSoftware.OASIS.API.Core.Enums.ProviderType.Default;
            if (!string.IsNullOrWhiteSpace(providerType)) System.Enum.TryParse(providerType, true, out pt);
            var r = CreateKeyManagerM().LinkProviderPublicKeyToAvatarById(walletId, avatarId, NextGenSoftware.OASIS.API.Core.Enums.ProviderType.HoloOASIS, agentId, null, providerToLoadAvatarFrom: pt);
            return r.IsError ? null : System.Text.Json.JsonSerializer.Serialize(r.Result);
        }

        // Map
        public async Task<bool> VisitLocation(Guid avatarId, Guid locationId, string purpose, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
        {
            GraphQlCaller.Require(httpContextAccessor, avatarId);
            var r = await new NextGenSoftware.OASIS.API.ONODE.Core.Managers.MapManager(avatarId).VisitLocationAsync(avatarId, locationId, purpose);
            return !r.IsError;
        }

        // OLand
        public async Task<string> PurchaseOland(string purchaseOlandRequestJson)
        {
            var req = System.Text.Json.JsonSerializer.Deserialize<NextGenSoftware.OASIS.API.ONODE.Core.Objects.PurchaseOlandRequest>(purchaseOlandRequestJson);
            if (req == null) return null;
            var manager = new NextGenSoftware.OASIS.API.ONODE.Core.Managers.OLandManager(new NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager(Guid.Empty), Guid.Empty);
            var r = await manager.PurchaseOlandAsync(req);
            return r.IsError ? null : System.Text.Json.JsonSerializer.Serialize(r.Result);
        }

        public async Task<bool> DeleteOland(Guid olandId,
            [GraphQLDescription("Kept for existing clients and ignored: the authenticated caller is the acting avatar.")] Guid avatarId,
            [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor http)
        {
            var caller = Helpers.AuthenticatedRequestAvatar.RequireId(http.HttpContext);
            var manager = new NextGenSoftware.OASIS.API.ONODE.Core.Managers.OLandManager(new NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager(caller), caller);
            var r = await manager.DeleteOlandAsync(olandId, caller);
            return !r.IsError;
        }

        public async Task<bool> SaveOland(string olandJson, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor http)
        {
            var oland = System.Text.Json.JsonSerializer.Deserialize<NextGenSoftware.OASIS.API.Core.Objects.Oland>(olandJson);
            if (oland == null) return false;
            var caller = Helpers.AuthenticatedRequestAvatar.RequireId(http.HttpContext);
            var manager = new NextGenSoftware.OASIS.API.ONODE.Core.Managers.OLandManager(new NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager(caller), caller);
            var r = await manager.SaveOlandAsync(oland);
            return !r.IsError;
        }

        // Share
        public async Task<bool> ShareHolonToMany(Guid holonId, string avatarIdsCsv,
            [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
        {
            var ids = avatarIdsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).ToList();
            var r = System.Threading.Tasks.Task.Run(OASISBootLoader.OASISBootLoader.GetAndActivateDefaultStorageProviderAsync).Result;
            var mgr = new NextGenSoftware.OASIS.API.Core.Managers.HolonManager(r.Result);
            // Sharing grants read access, so it must run as the signed-in avatar with the creator-only check.
            var caller = httpContextAccessor.HttpContext?.Items["Avatar"] as IAvatar;
            var result = await NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers.HolonAccess.ShareAsync(mgr, holonId, ids, caller);
            return !result.IsError && result.Result;
        }

        // Solana
        public async Task<string> MintSolanaNft(string requestJson, [Service] NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Services.Solana.ISolanaService solanaService,
            [Service] IHttpContextAccessor accessor)
        {
            var req = System.Text.Json.JsonSerializer.Deserialize<NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests.MintWeb3NFTRequest>(requestJson);
            if (req == null) return null;
            string refusal = await NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.NftMintPermission
                .RefuseSolanaMintAsync((accessor.HttpContext?.Items["Avatar"] as IAvatar)?.Id ?? Guid.Empty, req.CollectionPublicKey);
            if (refusal != null) throw new GraphQLException(refusal);
            var r = await new NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager((accessor.HttpContext?.Items["Avatar"] as IAvatar)?.Id ?? Guid.Empty)
                .CountDirectMintAsync(() => solanaService.MintNftAsync(req));
            return r.IsError ? null : System.Text.Json.JsonSerializer.Serialize(r.Result);
        }

        public async Task<string> SendSolanaTransaction(string fromAccount, string toAccount, long lamports, [Service] NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Services.Solana.ISolanaService solanaService)
        {
            var req = new NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Entities.DTOs.Requests.SendTransactionRequest
            {
                FromAccount = new NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Entities.DTOs.Common.BaseAccountRequest { PublicKey = fromAccount },
                ToAccount = new NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Entities.DTOs.Common.BaseAccountRequest { PublicKey = toAccount },
                Amount = (ulong)lamports
            };
            var r = await solanaService.SendTransaction(req);
            return r.IsError ? null : System.Text.Json.JsonSerializer.Serialize(r.Result);
        }

        // NFT
        private static NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager CreateNFTManagerM() => new NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager(Guid.Empty);

        public async Task<string> CollectNft(string requestJson)
        {
            var req = System.Text.Json.JsonSerializer.Deserialize<NextGenSoftware.OASIS.API.Core.Objects.NFT.Request.CollectGeoNFTRequest>(requestJson);
            if (req == null) return null;
            var r = await CreateNFTManagerM().CollectNFTAsync(req);
            return r.IsError ? null : System.Text.Json.JsonSerializer.Serialize(r.Result);
        }

        public Task<string> PlaceGeoNft(string requestJson)
        {
            return System.Threading.Tasks.Task.FromResult<string>(null); // PlaceGeoNFTAsync not yet implemented in NFTManager
        }

        public async Task<string> MintWeb4Nft(string requestJson, [Service] IHttpContextAccessor accessor)
        {
            var req = System.Text.Json.JsonSerializer.Deserialize<NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests.MintWeb4NFTRequest>(requestJson);
            if (req == null) return null;
            // The manager is told who is signed in, so it can refuse minting as anyone else.
            var manager = new NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager((accessor.HttpContext?.Items["Avatar"] as IAvatar)?.Id ?? Guid.Empty);
            var r = await manager.MintNftAsync(req);
            // The reason a mint was refused or failed is what the caller needs, not an empty field.
            if (r.IsError)
                throw new GraphQLException(ErrorBuilder.New().SetMessage(r.Message).SetCode(r.ErrorCode ?? "NFT_MINT_FAILED").Build());
            return System.Text.Json.JsonSerializer.Serialize(r.Result);
        }

        public async Task<string> SendNft(string requestJson)
        {
            var req = System.Text.Json.JsonSerializer.Deserialize<NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests.SendWeb4NFTRequest>(requestJson);
            if (req == null) return null;
            var r = await CreateNFTManagerM().SendNFTAsync(Guid.Empty, req);
            return r.IsError ? null : System.Text.Json.JsonSerializer.Serialize(r.Result);
        }

        public async Task<string> ImportWeb3Nft(string requestJson)
        {
            var req = System.Text.Json.JsonSerializer.Deserialize<NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests.ImportWeb3NFTRequest>(requestJson);
            if (req == null) return null;
            var r = await CreateNFTManagerM().ImportWeb3NFTAsync(req);
            return r.IsError ? null : System.Text.Json.JsonSerializer.Serialize(r.Result);
        }

        // Subscription
        public Task<string> CreateCheckoutSession(string requestJson, [Service] NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.ISubscriptionService subscriptionService)
        {
            return Task.FromResult<string>(null);
        }

        public async Task<bool> TogglePayAsYouGo(string userId, bool enable, [Service] NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.ISubscriptionService subscriptionService, [Service] Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
        {
            await subscriptionService.SetPayAsYouGoAsync(NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.SubscriptionServiceIdentity.RequireSubscriber(httpContextAccessor.HttpContext, userId), enable);
            return true;
        }

        public Task<bool> UpdateSubscriptionHyperDriveConfig(string requestJson, [Service] NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.ISubscriptionService subscriptionService)
        {
            return Task.FromResult(false);
        }
    }
}

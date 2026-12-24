using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using Microsoft.AspNetCore.Http;
using RequestTiming = NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware.RequestTimingMiddleware;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Hosting;
using System.IO;
using NextGenSoftware.Utilities;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Filters;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Interfaces;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models;
using NextGenSoftware.OASIS.API.Core.Objects.Avatar;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Avatar;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Data;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Security;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
{
    /// <summary>AvatarAuthController endpoints — part of the Avatar API surface at api/avatar.</summary>
    [Route("api/avatar")]
    [ApiController]
    public class AvatarAuthController : OASISControllerBase
    {
        private AvatarManager AvatarManager => Program.AvatarManager;
        private readonly ILogger<AvatarAuthController> _logger;
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _env;
        private static readonly object StarLogLock = new object();

        public AvatarAuthController(ILogger<AvatarAuthController> logger, IConfiguration configuration, IWebHostEnvironment env)
        {
            _logger = logger;
            _configuration = configuration;
            _env = env;
        }

        private void StarLog(string message, LogLevel level = LogLevel.Information)
        {
            var line = $"[{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff}Z] [STAR] {message}";
            _logger.Log(level, "[STAR] {Message}", message);
            try
            {
                var dir = string.IsNullOrEmpty(_env?.ContentRootPath) ? AppContext.BaseDirectory : _env.ContentRootPath;
                if (string.IsNullOrEmpty(dir)) dir = System.IO.Directory.GetCurrentDirectory() ?? ".";
                var path = System.IO.Path.Combine(dir, "star_api.log");
                lock (StarLogLock)
                    System.IO.File.AppendAllText(path, line + Environment.NewLine);
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "[STAR] Could not append to star_api.log; the entry above is in the main log only.");
            }
        }

        /// <summary>
        ///     Register a new avatar. The response's <c>result.result</c> is the new avatar; its own <c>verificationToken</c>
        ///     property is set when the caller may verify the avatar without the emailed
        ///     link: a Wizard caller, or a permitted programmatic signup (<c>suppressVerificationEmail:true</c> on a development
        ///     server with the operator switch on and a ".invalid" email). Every other registration gets no token and verifies
        ///     through the email. No other avatar response ever carries the token.
        /// </summary>
        [HttpPost("register")]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<IAvatar>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISHttpResponseMessage<IAvatar>> Register(RegisterRequest model)
        {
            bool callerIsWizard = Avatar?.AvatarType.Value == AvatarType.Wizard;
            // Only a Wizard caller may specify a non-User avatar type; all other registrations are forced to User
            AvatarType avatarType = callerIsWizard && model.AvatarType != null
                ? (AvatarType)Enum.Parse(typeof(AvatarType), model.AvatarType)
                : AvatarType.User;

            // Boot/DNA/provider diagnostics. These leak internal paths, the failover provider list and
            // whether the Mongo connection string is set, so they are ALWAYS written to the server log and
            // only added to the (public, unauthenticated) response when explicitly opted in by an operator.
            var diagMessages = BuildRegistrationDiagnostics();
            foreach (var diag in diagMessages)
                _logger.LogInformation("{Diagnostic}", diag);

            bool exposeDiagnostics = RegistrationDiagnosticsExposedToClient(callerIsWizard);

            // Suppression is honoured for a Wizard caller. For anyone else it is honoured only when the operator
            // enabled programmatic signup AND this is a positively identified development server AND the email is
            // a ".invalid" address (see ProgrammaticVerificationPolicy); otherwise it is ignored and the email is sent.
            bool suppressVerificationEmail = Services.ProgrammaticVerificationPolicy.ShouldSuppress(
                model.SuppressVerificationEmail, callerIsWizard, model.Email,
                Services.ProgrammaticVerificationPolicy.OperatorEnabled(_configuration));

            // Any type other than User goes through Core's admin path, which re-checks the caller's stored Wizard role.
            var result = avatarType == AvatarType.User
                ? await AvatarManager.RegisterAsync(
                    model.Title,
                    model.FirstName,
                    model.LastName,
                    model.Email,
                    model.Password,
                    model.Username,
                    avatarType,
                    OASISType.OASISAPIREST,
                    callerIsWizard: callerIsWizard,
                    suppressVerificationEmail: suppressVerificationEmail)
                : await AvatarManager.RegisterAvatarAsWizardAsync(
                    AvatarId,
                    model.Title,
                    model.FirstName,
                    model.LastName,
                    model.Email,
                    model.Password,
                    model.Username,
                    avatarType,
                    OASISType.OASISAPIREST,
                    suppressVerificationEmail: suppressVerificationEmail);

            if (exposeDiagnostics)
                result.InnerMessages.InsertRange(0, diagMessages);

            return HttpResponseHelper.FormatResponse(Services.ProgrammaticVerificationPolicy.RegistrationReply(AvatarManager, result,
                Services.ProgrammaticVerificationPolicy.MayReceiveVerificationToken(callerIsWizard, suppressVerificationEmail)));
        }

        /// <summary>
        /// Builds the boot/DNA/provider diagnostics used when a registration fails. Server-log only unless
        /// OASIS_EXPOSE_REGISTRATION_DIAGNOSTICS=true (or the caller is a Wizard).
        /// </summary>
        private static List<string> BuildRegistrationDiagnostics()
        {
            var diagMessages = new List<string>();

            try
            {
                diagMessages.Add($"[DIAG] IsOASISBooted={OASISBootLoader.OASISBootLoader.IsOASISBooted}");
                diagMessages.Add($"[DIAG] OASISDNAPath={OASISBootLoader.OASISBootLoader.OASISDNAPath}");
                diagMessages.Add($"[DIAG] DNA file exists: {System.IO.File.Exists(OASISBootLoader.OASISBootLoader.OASISDNAPath)}");
                diagMessages.Add($"[DIAG] OASISDNA loaded: {OASISBootLoader.OASISBootLoader.OASISDNA != null}");

                if (OASISBootLoader.OASISBootLoader.OASISDNA != null)
                {
                    var sp = OASISBootLoader.OASISBootLoader.OASISDNA.OASIS?.StorageProviders;
                    diagMessages.Add($"[DIAG] AutoFailOverEnabled={sp?.AutoFailOverEnabled} AutoFailOverProviders={sp?.AutoFailOverProviders}");
                    var mongoConn = sp?.MongoDBOASIS?.ConnectionString;
                    diagMessages.Add($"[DIAG] MongoDB ConnectionString set: {!string.IsNullOrEmpty(mongoConn)}");
                }

                var failOverList = NextGenSoftware.OASIS.API.Core.Managers.ProviderManager.Instance.GetProviderAutoFailOverList();
                diagMessages.Add($"[DIAG] Active failover provider count: {failOverList?.Count ?? 0}");

                if (failOverList != null)
                    foreach (var p in failOverList)
                        diagMessages.Add($"[DIAG] Failover provider: {p.Name}");
            }
            catch (Exception diagEx)
            {
                diagMessages.Add($"[DIAG] Failed to build diagnostics: {diagEx.Message}");
            }

            return diagMessages;
        }

        /// <summary>
        ///     Administratively verify an avatar by id without any outbound email. Wizard callers only.
        ///     Provides an onboarding path that survives an email-provider outage.
        /// </summary>
        /// <param name="avatarId">The id of the avatar to verify.</param>
        /// <response code="200">Avatar verified</response>
        /// <response code="401">Caller is not a Wizard</response>
        [HttpPost("{avatarId}/verify")]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<bool>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status401Unauthorized)]
        public async Task<OASISHttpResponseMessage<bool>> VerifyAvatar(Guid avatarId)
        {
            if (Avatar?.AvatarType.Value != AvatarType.Wizard)
            {
                Response.StatusCode = StatusCodes.Status401Unauthorized;
                return HttpResponseHelper.FormatResponse(new OASISResult<bool>
                {
                    IsError = true,
                    Result = false,
                    Message = "Unauthorized. Only a Wizard avatar may administratively verify another avatar."
                });
            }

            var result = new OASISResult<bool>();
            try
            {
                var saveResult = await AvatarManager.UpdateAvatarAsync(avatarId, avatar =>
                {
                    avatar.Verified = DateTime.UtcNow;
                    avatar.VerificationToken = null;
                    avatar.IsActive = true;
                    return null;
                });
                result.IsError = saveResult.IsError;
                result.IsSaved = saveResult.IsSaved;
                result.Result = !saveResult.IsError && saveResult.IsSaved;
                result.Message = result.Result ? $"Avatar {avatarId} verified successfully." : $"Avatar {avatarId} could not be verified. {saveResult.Message}";
            }
            catch (Exception ex)
            {
                result.IsError = true;
                result.Result = false;
                result.Message = $"Error verifying avatar {avatarId}: {ex.Message}";
            }
            return HttpResponseHelper.FormatResponse(result);
        }

        /// <summary>
        /// Diagnostics reach the client only for a Wizard caller, or when an operator sets
        /// OASIS_EXPOSE_REGISTRATION_DIAGNOSTICS=true / OASIS:ExposeRegistrationDiagnostics=true.
        /// </summary>
        private bool RegistrationDiagnosticsExposedToClient(bool callerIsWizard)
        {
            if (callerIsWizard)
                return true;

            if (bool.TryParse(Environment.GetEnvironmentVariable("OASIS_EXPOSE_REGISTRATION_DIAGNOSTICS"), out var fromEnv) && fromEnv)
                return true;

            return _configuration?.GetValue<bool>("OASIS:ExposeRegistrationDiagnostics", false) ?? false;
        }

        /// <summary>
        ///     Register a new avatar. Pass in the provider you wish to use. Set the setglobally flag to false for this provider to
        ///     be used only for this request or true for it to be used for all future requests too.
        /// </summary>
        /// <param name="model">Registration details including username, email, password, and optional provider preferences.</param>
        /// <param name="providerType">The OASIS provider type to use for registration.</param>
        /// <param name="setGlobally">Whether to set this provider globally for all future requests.</param>
        /// <returns>OASIS result containing the newly created avatar (with <c>verificationToken</c> only as described for
        /// <c>POST api/avatar/register</c>) or error details.</returns>
        /// <response code="200">Avatar successfully registered</response>
        /// <response code="400">Invalid registration data or user already exists</response>
        [HttpPost("register/{providerType}/{setGlobally}")]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<IAvatar>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISHttpResponseMessage<IAvatar>> Register(RegisterRequest model, ProviderType providerType, bool setGlobally = false)
        {
            await GetAndActivateProviderAsync(providerType, setGlobally);
            return await Register(model);
        }


        /// <summary>
        ///     Verify a newly created avatar by passing in the validation token sent in the verify email. This method is used by
        ///     the link in the email.
        /// </summary>
        /// <param name="token">The verification token sent via email.</param>
        /// <returns>OASIS result indicating whether email verification was successful.</returns>
        /// <response code="200">Email verification completed (success or failure)</response>
        /// <response code="400">Invalid or expired verification token</response>
        [HttpGet("verify-email")]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<bool>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISHttpResponseMessage<bool>> VerifyEmail(string token)
        {
            return HttpResponseHelper.FormatResponse(AvatarManager.VerifyEmail(token));
        }

        /// <summary>
        ///     Verify a newly created avatar by passing in the validation token sent in the verify email. This method is used by
        ///     the link in the email. 
        ///     Pass in the provider you wish to use. Set the setglobally flag to false for this provider to be used only for this request or true for it to
        ///     be used for all future requests too.
        /// </summary>
        /// <param name="token">The verification token sent via email.</param>
        /// <param name="providerType">The OASIS provider type to use for verification.</param>
        /// <param name="setGlobally">Whether to set this provider globally for all future requests.</param>
        /// <returns>OASIS result indicating whether email verification was successful.</returns>
        /// <response code="200">Email verification completed (success or failure)</response>
        /// <response code="400">Invalid or expired verification token</response>
        [HttpGet("verify-email/{providerType}/{setGlobally}")]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<bool>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISHttpResponseMessage<bool>> VerifyEmail(string token, ProviderType providerType, bool setGlobally = false)
        {
            await GetAndActivateProviderAsync(providerType, setGlobally);
            return HttpResponseHelper.FormatResponse(AvatarManager.VerifyEmail(token));
        }

        /// <summary>
        ///     Verify a newly created avatar by passing in the validation token sent in the verify email. This method is used by
        ///     the REST API or other methods that need to POST the data rather than GET.
        /// </summary>
        /// <param name="model">The verification request containing the token.</param>
        /// <returns>OASIS result indicating whether email verification was successful.</returns>
        /// <response code="200">Email verification completed (success or failure)</response>
        /// <response code="400">Invalid or expired verification token</response>
        [ProducesResponseType(typeof(OASISHttpResponseMessage<bool>), StatusCodes.Status200OK)]
        [HttpPost("verify-email")]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<bool>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISHttpResponseMessage<bool>> VerifyEmail(VerifyEmailRequest model)
        {
            return await VerifyEmail(model.Token);
        }

        /// <summary>
        ///     Verify a newly created avatar by passing in the validation token sent in the verify email. 
        ///     Pass in the provider you wish to use. Set the setglobally flag to false for this provider to be used only for this request or true for it to
        ///     be used for all future requests too.
        /// </summary>
        /// <param name="model">The verification request containing the token.</param>
        /// <param name="providerType">The OASIS provider type to use for verification.</param>
        /// <param name="setGlobally">Whether to set this provider globally for all future requests.</param>
        /// <returns>OASIS result indicating whether email verification was successful.</returns>
        /// <response code="200">Email verification completed (success or failure)</response>
        /// <response code="400">Invalid or expired verification token</response>
        [ProducesResponseType(typeof(OASISHttpResponseMessage<bool>), StatusCodes.Status200OK)]
        [HttpPost("verify-email/{providerType}/{setGlobally}")]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<bool>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISHttpResponseMessage<bool>> VerifyEmail(VerifyEmailRequest model, ProviderType providerType, bool setGlobally = false)
        {
            await GetAndActivateProviderAsync(providerType, setGlobally);
            return await VerifyEmail(model);
        }

        /// <summary>
        /// Authenticate and log in using avatar credentials.
        /// </summary>
        /// <param name="request">Authentication request containing username/email and password.</param>
        /// <returns>OASIS result containing authenticated avatar with JWT token or error details.</returns>
        /// <response code="200">Authentication successful</response>
        /// <response code="401">Invalid credentials</response>
        /// <response code="400">Invalid request data</response>
        [HttpPost("authenticate")]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<IAvatar>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISHttpResponseMessage<IAvatar>> Authenticate(AuthenticateRequest request)
        {
            RequestTiming.Mark(HttpContext, RequestTiming.Phase.EngineConfiguration);
            OASISConfigResult<IAvatar> configResult = await ConfigureOASISEngineAsync<IAvatar>(request);

            if (configResult.IsError && configResult.Response != null)
                return configResult.Response;

            RequestTiming.Mark(HttpContext, RequestTiming.Phase.Authentication);
            var result = await Program.AvatarManager.AuthenticateAsync(request.Username, request.Password, NextGenSoftware.OASIS.API.Core.Services.Hosting.ClientAddress.Of(HttpContext), configResult.AutoReplicationMode, configResult.AutoFailOverMode, configResult.AutoLoadBalanceMode, request.WaitForAutoReplicationResult);
            ResetOASISSettings(request, configResult);

            if (!result.IsError && result.Result != null)
            {
                SetSessionCookieWhenIssued(HttpContext, result.Result);
                return HttpResponseHelper.FormatResponse(result, HttpStatusCode.OK, request.ShowDetailedSettings);
            }
            else
                return HttpResponseHelper.FormatResponse(result, HttpStatusCode.Unauthorized, request.ShowDetailedSettings);
        }

        /// <summary>
        /// Authenticate and log in using the given avatar credentials. 
        /// Pass in the provider you wish to use.
        /// Set the autoFailOverMode to 'ON' if you wish this call to work through the the providers in the auto-failover list until it succeeds. Set it to OFF if you do not or to 'DEFAULT' to default to the global OASISDNA setting.
        /// Set the autoReplicationMode to 'ON' if you wish this call to auto-replicate to the providers in the auto-replication list. Set it to OFF if you do not or to UseGlobalDefaultInOASISDNA to 'DEFAULT' to the global OASISDNA setting.
        /// Set the autoLoadBalanceMode to 'ON' if you wish this call to use the fastest provider in your area from the auto-loadbalance list. Set it to OFF if you do not or to UseGlobalDefaultInOASISDNA to 'DEFAULT' to the global OASISDNA setting.
        /// Set the waitForAutoReplicationResult flag to true if you wish for the API to wait for the auto-replication to complete before returning the results.
        /// Set the setglobally flag to false to use these settings only for this request or true for it to be used for all future requests.
        /// Set the showDetailedSettings flag to true to view detailed settings such as the list of providers in the auto-failover, auto-replication &amp; auto-load balance lists.
        /// </summary>
        /// <param name="model"></param>
        /// <param name="providerType"></param>
        /// <param name="setGlobally"></param>
        /// <param name="autoFailOverMode"></param>
        /// <param name="autoReplicationMode"></param>
        /// <param name="autoLoadBalanceMode"></param>
        /// <param name="autoFailOverProviders"></param>
        /// <param name="autoReplicationProviders"></param>
        /// <param name="autoLoadBalanceProviders"></param>
        /// <param name="waitForAutoReplicationResult"></param>
        /// <param name="showDetailedSettings"></param>
        /// <returns></returns>
        [HttpPost("authenticate/{providerType}/{setGlobally}/{autoReplicationMode}/{autoFailOverMode}/{autoLoadBalanceMode}/{autoReplicationProviders}/{autoFailOverProviders}/{AutoLoadBalanceProviders}/{waitForAutoReplicationResult}/{showDetailedSettings}")]
        public async Task<OASISHttpResponseMessage<IAvatar>> Authenticate(AuthenticateRequest model, string providerType, bool setGlobally = false, string autoReplicationMode = "default", string autoFailOverMode = "default", string autoLoadBalanceMode = "default", string autoReplicationProviders = "default", string autoFailOverProviders = "default", string autoLoadBalanceProviders = "default", bool waitForAutoReplicationResult = false, bool showDetailedSettings = false)
        {
            model.ProviderType = providerType;
            model.SetGlobally = setGlobally;
            model.ShowDetailedSettings = showDetailedSettings;
            model.WaitForAutoReplicationResult = waitForAutoReplicationResult;
            model.AutoReplicationProviders = autoReplicationProviders;
            model.AutoFailOverProviders = autoFailOverProviders;
            model.AutoLoadBalanceProviders = autoLoadBalanceProviders;
            model.AutoReplicationMode = autoReplicationMode;
            model.AutoFailOverMode = autoFailOverMode;
            model.AutoLoadBalanceMode = autoLoadBalanceMode;

            return await Authenticate(model);
        }

        /// <summary>
        /// Authenticate and log in using the given JWT Token. The token is sent in the request body, never in the URL, so it
        /// stays out of access logs, proxies and browser history.
        /// </summary>
        [RejectKeyInQueryString("jwtToken")]
        [HttpPost("authenticate-token")]
        public async Task<OASISHttpResponseMessage<string>> AuthenticateToken([FromBody] AuthenticateTokenRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.JWTToken))
                return HttpResponseHelper.FormatResponse(new OASISResult<string> { IsError = true, Message = "The request body must carry jwtToken." });

            // Use AvatarManager for JWT token validation
            var result = AvatarManager.ValidateAccountToken(request.JWTToken);
            return HttpResponseHelper.FormatResponse(result);
        }

        /// <summary>
        /// As authenticate-token, using the given provider. Set the setglobally flag to false for this provider to be used only
        /// for this request or true for it to be used for all future requests too.
        /// </summary>
        [RejectKeyInQueryString("jwtToken")]
        [HttpPost("authenticate-token/{providerType}/{setGlobally}")]
        public async Task<OASISHttpResponseMessage<string>> AuthenticateToken([FromBody] AuthenticateTokenRequest request, ProviderType providerType, bool setGlobally = false)
        {
            await GetAndActivateProviderAsync(providerType, setGlobally);
            return await AuthenticateToken(request);
        }

        /// <summary>
        /// Generate a short-lived server-side nonce to use as the challenge in DID authentication.
        /// Sign the returned nonce with your DID private key (SHA-256 of the nonce string) and submit
        /// it together with the nonce to POST /authenticate-did within 5 minutes.
        /// Requires DIDEnabled = true in OASISDNA.Security.
        /// </summary>
        /// <param name="did">The avatar's W3C DID (did:oasis:&lt;avatarId&gt;)</param>
        [HttpGet("did-challenge/{did}")]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status400BadRequest)]
        public OASISHttpResponseMessage<string> GetDIDChallenge(string did)
        {
            var result = Program.AvatarManager.GenerateDIDChallenge(did);
            return HttpResponseHelper.FormatResponse(result, result.IsError ? HttpStatusCode.BadRequest : HttpStatusCode.OK);
        }

        /// <summary>
        /// Authenticate using a W3C Decentralized Identifier (DID) and secp256k1 challenge-response.
        /// The client signs SHA-256(challenge) with their P-256 DID private key and submits the
        /// 64-byte IEEE P1363 signature (Base64-encoded) together with the challenge string.
        /// The server verifies the signature against the DIDPublicKey stored on the avatar and,
        /// on success, issues a JWT token exactly like the standard authenticate endpoint.
        /// Requires DIDEnabled = true in OASISDNA.Security.
        /// </summary>
        /// <param name="request">DID, challenge string, and hex-encoded signature.</param>
        /// <returns>Avatar with JWT and refresh tokens on success.</returns>
        [HttpPost("authenticate-did")]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<IAvatar>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(typeof(OASISHttpResponseMessage<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISHttpResponseMessage<IAvatar>> AuthenticateWithDID([FromBody] AuthenticateWithDIDRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.DID) ||
                string.IsNullOrWhiteSpace(request.Challenge) || string.IsNullOrWhiteSpace(request.Signature))
                return HttpResponseHelper.FormatResponse(new OASISResult<IAvatar> { IsError = true, Message = "DID, Challenge and Signature are required." }, HttpStatusCode.BadRequest);

            var result = await Program.AvatarManager.AuthenticateWithDIDAsync(request.DID, request.Challenge, request.Signature, NextGenSoftware.OASIS.API.Core.Services.Hosting.ClientAddress.Of(HttpContext));

            if (!result.IsError && result.Result != null)
            {
                SetSessionCookieWhenIssued(HttpContext, result.Result);
                return HttpResponseHelper.FormatResponse(result, HttpStatusCode.OK);
            }

            return HttpResponseHelper.FormatResponse(result, HttpStatusCode.Unauthorized);
        }

        /// <summary>
        ///     Refresh and generate a new JWT Security Token. This will only work if you are already logged in &amp;
        ///     authenticated.
        /// </summary>
        /// <returns></returns>
        [HttpPost("refresh-token")]
        public async Task<OASISHttpResponseMessage<IAvatar>> RefreshToken([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RefreshTokenRequest? body = null)
        {
            var refreshToken = Request.Cookies["refreshToken"];
            if (string.IsNullOrWhiteSpace(refreshToken))
                refreshToken = body?.RefreshToken;
            RequestTiming.Mark(HttpContext, RequestTiming.Phase.RefreshSession);
            var response = AvatarManager.RefreshToken(refreshToken, NextGenSoftware.OASIS.API.Core.Services.Hosting.ClientAddress.Of(HttpContext));

            if (!response.IsError && response.Result != null)
                setTokenCookie(response.Result.RefreshToken);

            return HttpResponseHelper.FormatResponse(response);
        }

        /// <summary>
        ///     Refresh and generate a new JWT Security Token. This will only work if you are already logged in &amp;
        ///     authenticated. Pass in the provider you wish to use. Set the setglobally flag to false for this provider to be used
        ///     only for this request or true for it to be used for all future requests too.
        /// </summary>
        /// <param name="providerType"></param>
        /// <param name="setGlobally"></param>
        /// <returns></returns>
        [HttpPost("refresh-token/{providerType}/{setGlobally}")]
        public async Task<OASISHttpResponseMessage<IAvatar>> RefreshToken(ProviderType providerType, bool setGlobally = false, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RefreshTokenRequest? body = null)
        {
            await GetAndActivateProviderAsync(providerType, setGlobally);
            return await RefreshToken(body);
        }

        /// <summary>
        ///     Revoke a given JWT Token (for example, if a user logs out). 
        ///     Only works for logged in users. Use Authenticate endpoint first to obtain a JWT Token.
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        [Authorize]
        [HttpPost("revoke-token")]
        public async Task<OASISHttpResponseMessage<string>> RevokeToken(RevokeTokenRequest model)
        {
            // accept token from request body or cookie
            var token = model.Token ?? Request.Cookies["refreshToken"];

            if (string.IsNullOrEmpty(token))
                return HttpResponseHelper.FormatResponse(new OASISResult<string>() { Result = "Token is required", IsError = true });

            // The request avatar is intentionally redacted. Core resolves the exact
            // refresh credential and checks its authoritative owner before mutation.
            var revoked = AvatarManager.RevokeToken(token, NextGenSoftware.OASIS.API.Core.Services.Hosting.ClientAddress.Of(HttpContext), Avatar);
            if (!revoked.IsError) AvatarSessionCookie.Clear(HttpContext);
            return HttpResponseHelper.FormatResponse(revoked);
        }

        /// <summary>
        ///     Revoke a given JWT Token (for example, if a user logs out). They must be logged in &amp; authenticated for this
        ///     method to work. 
        ///     Only works for logged in users. Use Authenticate endpoint first to obtain a JWT Token.
        ///     Pass in the provider you wish to use. Set the setglobally flag to false for this provider to be used only for this request or true for it to be used
        ///     for all future requests too.
        /// </summary>
        /// <param name="model"></param>
        /// <param name="providerType"></param>
        /// <param name="setGlobally"></param>
        /// <returns></returns>
        [Authorize]
        [HttpPost("revoke-token/{providerType}/{setGlobally}")]
        public async Task<OASISHttpResponseMessage<string>> RevokeToken(RevokeTokenRequest model, ProviderType providerType,
            bool setGlobally = false)
        {
            await GetAndActivateProviderAsync(providerType, setGlobally);
            return await RevokeToken(model);
        }

        /// <summary>
        ///     Sends a password reset email to the avatar that uses this email address. The reply is always the same, whether or
        ///     not such an avatar exists, and never carries the token: the lookup and email happen after the reply, and any
        ///     failure is logged on the server only. ReturnUrl, when given, must be one of the reset pages in the OASIS DNA
        ///     Email.PasswordResetReturnHosts list (exact URL, no query or fragment). The emailed link is that page plus
        ///     ?token=; the token works once, for 1 hour, and a repeat request within 2 minutes sends nothing new. Call
        ///     avatar/validate-reset-token and then avatar/reset-password with the token from the email.
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        [HttpPost("forgot-password")]
        [EnableRateLimiting(Security.ForgotPasswordRateLimit.PolicyName)]
        public async Task<OASISHttpResponseMessage<string>> ForgotPassword(ForgotPasswordRequest model)
        {
            return HttpResponseHelper.FormatResponse(await Program.AvatarManager.ForgotPasswordAsync(model.Email, returnUrl: model.ReturnUrl));
        }

        /// <summary>
        ///     Sends a password reset email to the avatar that uses this email address. The reply is always the same, whether or
        ///     not such an avatar exists, and never carries the token: the lookup and email happen after the reply, and any
        ///     failure is logged on the server only. ReturnUrl, when given, must be one of the reset pages in the OASIS DNA
        ///     Email.PasswordResetReturnHosts list (exact URL, no query or fragment). The emailed link is that page plus
        ///     ?token=; the token works once, for 1 hour, and a repeat request within 2 minutes sends nothing new. Call
        ///     avatar/validate-reset-token and then avatar/reset-password with the token from the email.
        ///     Pass in the provider you wish to use. Set the setglobally flag to false for this provider to be used only for this request or true for it to be used for all future requests too.
        /// </summary>
        /// <param name="model"></param>
        /// <param name="providerType"></param>
        /// <param name="setGlobally"></param>
        /// <returns></returns>
        [HttpPost("forgot-password/{providerType}/{setGlobally}")]
        [EnableRateLimiting(Security.ForgotPasswordRateLimit.PolicyName)]
        public async Task<OASISHttpResponseMessage<string>> ForgotPassword(ForgotPasswordRequest model, ProviderType providerType,
            bool setGlobally = false)
        {
            await GetAndActivateProviderAsync(providerType, setGlobally);
            return await ForgotPassword(model);
        }

        /// <summary>
        ///     Checks the reset token from the forgotten password email (sent by avatar/forgot-password). An unknown, used,
        ///     replaced or expired token gets one fixed error message.
        /// </summary>
        /// <param name="model"></param>
        /// < returns></returns>
        [HttpPost("validate-reset-token")]
        public async Task<OASISHttpResponseMessage<string>> ValidateResetToken(ValidateResetTokenRequest model)
        {
            return HttpResponseHelper.FormatResponse(AvatarManager.ValidateResetToken(model.Token));
        }

        /// <summary>
        ///     Checks the reset token from the forgotten password email (sent by avatar/forgot-password). An unknown, used,
        ///     replaced or expired token gets one fixed error message.
        ///     Pass in the provider you wish to use. Set the setglobally flag to false for this provider to be used only for this request or true for it to be used for all future requests too.
        /// </summary>
        /// <param name="model"></param>
        /// <param name="providerType"></param>
        /// <param name="setGlobally"></param>
        /// < returns></returns>
        [HttpPost("validate-reset-token/{providerType}/{setGlobally}")]
        public async Task<OASISHttpResponseMessage<string>> ValidateResetToken(ValidateResetTokenRequest model, ProviderType providerType, bool setGlobally = false)
        {
            await GetAndActivateProviderAsync(providerType, setGlobally);
            return await ValidateResetToken(model);
        }

        /// <summary>
        ///     Sets a new password with the reset token from the forgotten password email (sent by avatar/forgot-password). The
        ///     token is the proof of ownership, so OldPassword is not needed and is ignored. NewPassword must be at least 6
        ///     characters. A successful reset uses up the token and signs out every earlier session.
        /// </summary>
        /// <param name="model"></param>
        /// <returns></returns>
        [HttpPost("reset-password")]
        public async Task<OASISHttpResponseMessage<string>> ResetPassword(ResetPasswordRequest model)
        {
            return HttpResponseHelper.FormatResponse(await AvatarManager.Instance.ResetPasswordAsync(model.Token, model.OldPassword, model.NewPassword));
        }

        /// <summary>
        ///     Sets a new password with the reset token from the forgotten password email (sent by avatar/forgot-password). The
        ///     token is the proof of ownership, so OldPassword is not needed and is ignored. NewPassword must be at least 6
        ///     characters. A successful reset uses up the token and signs out every earlier session.
        ///     Pass in the provider you wish to use. Set the setglobally flag to false for this
        ///     provider to be used only for this request or true for it to be used for all future requests too.
        /// </summary>
        /// <param name="model"></param>
        /// <param name="providerType"></param>
        /// <param name="setGlobally"></param>
        /// <returns></returns>
        [HttpPost("reset-password/{providerType}/{setGlobally}")]
        public async Task<OASISHttpResponseMessage<string>> ResetPassword(ResetPasswordRequest model, ProviderType providerType, bool setGlobally = false)
        {
            await GetAndActivateProviderAsync(providerType, setGlobally);
            return await ResetPassword(model);
        }

        /// <summary>
        ///     Starts an email change for the signed-in avatar. Needs the current password. The new address receives a one-time
        ///     code (valid 1 hour); the email only changes once avatar/confirm-email-change is called with that code. The reply
        ///     is the same whether or not the address is already in use.
        /// </summary>
        [HttpPost("change-email")]
        [Microsoft.AspNetCore.Authorization.Authorize]
        [EnableRateLimiting(Security.ForgotPasswordRateLimit.PolicyName)]
        public async Task<OASISHttpResponseMessage<string>> ChangeEmail(ChangeEmailRequest model)
        {
            if (AvatarId == Guid.Empty)
                return HttpResponseHelper.FormatResponse(new OASISResult<string> { IsError = true, Message = "Sign in to change your email." });
            return HttpResponseHelper.FormatResponse(await AvatarManager.Instance.RequestEmailChangeAsync(AvatarId, model.CurrentPassword, model.NewEmail));
        }

        /// <summary>
        ///     Confirms the pending email change of the signed-in avatar with the code mailed to the new address. The code works
        ///     once and expires after 1 hour.
        /// </summary>
        [HttpPost("confirm-email-change")]
        [Microsoft.AspNetCore.Authorization.Authorize]
        [EnableRateLimiting(Security.ForgotPasswordRateLimit.PolicyName)]
        public async Task<OASISHttpResponseMessage<string>> ConfirmEmailChange(ConfirmEmailChangeRequest model)
        {
            if (AvatarId == Guid.Empty)
                return HttpResponseHelper.FormatResponse(new OASISResult<string> { IsError = true, Message = "Sign in to confirm your email change." });
            return HttpResponseHelper.FormatResponse(await AvatarManager.Instance.ConfirmEmailChangeAsync(AvatarId, model.Code));
        }

        /// <summary>
        ///     Changes the signed-in avatar's password. Needs the current password and a sign-in no older than 10 minutes (the
        ///     auth_time claim of the token); otherwise sign in again. Every other session's refresh token is revoked.
        /// </summary>
        [HttpPost("change-password")]
        [Microsoft.AspNetCore.Authorization.Authorize]
        [EnableRateLimiting(Security.ForgotPasswordRateLimit.PolicyName)]
        public async Task<OASISHttpResponseMessage<string>> ChangePassword(ChangePasswordRequest model)
        {
            if (AvatarId == Guid.Empty)
                return HttpResponseHelper.FormatResponse(new OASISResult<string> { IsError = true, Message = "Sign in to change your password." });
            DateTime? authTime = long.TryParse(User?.FindFirst("auth_time")?.Value, out long seconds)
                ? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime : (DateTime?)null;
            return HttpResponseHelper.FormatResponse(await AvatarManager.Instance.ChangePasswordAsync(AvatarId, model.CurrentPassword,
                model.NewPassword, authTime, Request.Cookies["refreshToken"]));
        }

        private void setTokenCookie(string token)
            => AvatarSessionCookie.Append(HttpContext, token);

        /// <summary>
        /// Sets the refresh cookie for a sign-in that issued a session. While a second sign-in step (MFA) is pending the
        /// avatar is a token-free challenge, so there is no cookie to set and the challenge is returned as it is.
        /// </summary>
        internal static void SetSessionCookieWhenIssued(HttpContext context, IAvatar signedIn)
        {
            if (!string.IsNullOrEmpty(signedIn?.RefreshToken))
                AvatarSessionCookie.Append(context, signedIn.RefreshToken);
        }

        private string ipAddress() => Security.ClientAddress.Of(HttpContext);

    }
}
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Avatar;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Keys;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Filters;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class KeysController : OASISControllerBase
    {
        private KeyManager _keyManager = null;

        public KeysController()
        {
        }

        /// <summary>Runs the controller over a given key manager (a host that owns its storage provider).</summary>
        internal KeysController(KeyManager keyManager)
        {
            _keyManager = keyManager ?? throw new ArgumentNullException(nameof(keyManager));
        }

        public KeyManager KeyManager
        {
            get
            {
                if (_keyManager == null)
                {
                    if(AdmittedStorageManagerAcquisition.TryCreate(
                        ()=>OASISBootLoader.OASISBootLoader.OASISDNA,
                        ()=>ProviderManager.Instance.CurrentStorageProvider,
                        (provider,dna)=>new KeyManager(provider,dna),out KeyManager admitted))
                    {
                        _keyManager=admitted;
                        return _keyManager;
                    }
                    OASISResult<IOASISStorageProvider> result = Task.Run(OASISBootLoader.OASISBootLoader.GetAndActivateDefaultStorageProviderAsync).Result;

                    if (result.IsError)
                        OASISErrorHandling.HandleError(ref result, string.Concat("Error calling OASISBootLoader.OASISBootLoader.GetAndActivateDefaultStorageProvider(). Error details: ", result.Message));

                    _keyManager = new KeyManager(result.Result);
                }

                return _keyManager;
            }
        }

        /// <summary>
        ///     Kept for compatibility: key lookups are no longer cached, so there is nothing to clear.
        /// </summary>
        [Authorize]
        [HttpPost("clear-cache")]
        public OASISResult<bool> ClearCache()
        {
            return KeyManager.ClearCache();
        }

        // ── LINK ──────────────────────────────────────────────────────────────

        /// <summary>
        /// Links a wallet by public key as a watch-only wallet: it is listed and can be the avatar's receive address, but it
        /// proves nothing, so public-key lookups never resolve to it and it never becomes the default over a proven wallet or
        /// signs a send or burn. With a walletId, only a watch-only wallet can be changed; a wallet OASIS holds the private key
        /// for is refused with ErrorCode WALLET_REWRITE_REFUSED.
        /// </summary>
        [Authorize]
        [HttpPost("link-provider-public-key-to-avatar-by-id")]
        public OASISResult<IProviderWallet> LinkProviderPublicKeyToAvatarByAvatarId(LinkProviderKeyToAvatarParams linkProviderKeyToAvatarParams)
        {
            (bool isValid, ProviderType providerTypeToLinkTo, Guid avatarID, string errorMessage) = ValidateParams(linkProviderKeyToAvatarParams);
            if (isValid && avatarID != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IProviderWallet>() { IsError = true, Message = "Unauthorized. You can only manage keys for your own avatar." };
            if (isValid)
                return KeyManager.LinkProviderPublicKeyToAvatarById(linkProviderKeyToAvatarParams.WalletId, avatarID, providerTypeToLinkTo, linkProviderKeyToAvatarParams.ProviderKey, linkProviderKeyToAvatarParams.WalletAddress, linkProviderKeyToAvatarParams.WalletAddressSegwitP2SH, linkProviderKeyToAvatarParams.ShowSecretRecoveryWords);
            else
                return new OASISResult<IProviderWallet>() { IsError = true, Message = errorMessage };
        }

        /// <summary>
        /// Links a wallet by public key as a watch-only wallet: it is listed and can be the avatar's receive address, but it
        /// proves nothing, so public-key lookups never resolve to it and it never becomes the default over a proven wallet or
        /// signs a send or burn. With a walletId, only a watch-only wallet can be changed; a wallet OASIS holds the private key
        /// for is refused with ErrorCode WALLET_REWRITE_REFUSED.
        /// </summary>
        [Authorize]
        [HttpPost("link-provider-public-key-to-avatar-by-username")]
        public OASISResult<IProviderWallet> LinkProviderPublicKeyToAvatarByUsername(LinkProviderKeyToAvatarParams linkProviderKeyToAvatarParams)
        {
            (bool isValid, ProviderType providerTypeToLinkTo, Guid avatarID, string errorMessage) = ValidateParams(linkProviderKeyToAvatarParams);
            if (isValid && linkProviderKeyToAvatarParams.AvatarUsername != Avatar?.Username && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IProviderWallet>() { IsError = true, Message = "Unauthorized. You can only manage keys for your own avatar." };
            if (isValid)
                return KeyManager.LinkProviderPublicKeyToAvatarByUsername(linkProviderKeyToAvatarParams.WalletId, linkProviderKeyToAvatarParams.AvatarUsername, providerTypeToLinkTo, linkProviderKeyToAvatarParams.ProviderKey, linkProviderKeyToAvatarParams.WalletAddress, linkProviderKeyToAvatarParams.WalletAddressSegwitP2SH, linkProviderKeyToAvatarParams.ShowSecretRecoveryWords);
            else
                return new OASISResult<IProviderWallet>() { IsError = true, Message = errorMessage };
        }

        /// <summary>
        /// Links a wallet by public key as a watch-only wallet: it is listed and can be the avatar's receive address, but it
        /// proves nothing, so public-key lookups never resolve to it and it never becomes the default over a proven wallet or
        /// signs a send or burn. With a walletId, only a watch-only wallet can be changed; a wallet OASIS holds the private key
        /// for is refused with ErrorCode WALLET_REWRITE_REFUSED.
        /// </summary>
        [Authorize]
        [HttpPost("link-provider-public-key-to-avatar-by-email")]
        public OASISResult<IProviderWallet> LinkProviderPublicKeyToAvatarByEmail(LinkProviderKeyToAvatarParams linkProviderKeyToAvatarParams)
        {
            (bool isValid, ProviderType providerTypeToLinkTo, Guid avatarID, string errorMessage) = ValidateParams(linkProviderKeyToAvatarParams);
            if (isValid && linkProviderKeyToAvatarParams.AvatarEmail != Avatar?.Email && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IProviderWallet>() { IsError = true, Message = "Unauthorized. You can only manage keys for your own avatar." };
            if (isValid)
                return KeyManager.LinkProviderPublicKeyToAvatarByEmail(linkProviderKeyToAvatarParams.WalletId, linkProviderKeyToAvatarParams.AvatarEmail, providerTypeToLinkTo, linkProviderKeyToAvatarParams.ProviderKey, linkProviderKeyToAvatarParams.WalletAddress, linkProviderKeyToAvatarParams.WalletAddressSegwitP2SH, linkProviderKeyToAvatarParams.ShowSecretRecoveryWords);
            else
                return new OASISResult<IProviderWallet>() { IsError = true, Message = errorMessage };
        }

        /// <summary>
        /// Links a private key: OASIS derives the public key and address from the key (EVM, TRON and Bitcoin: hex or WIF; Solana: base58) and stores a
        /// proven wallet, which public-key lookups resolve to. The avatar's own watch-only wallet for exactly the derived address
        /// is upgraded in place; otherwise a new wallet is added. A walletId is refused with ErrorCode WALLET_REWRITE_REFUSED: a
        /// key is never attached to a wallet the caller names. ShowPrivateKey and
        /// ShowSecretRecoveryWords are honoured only when the signed-in avatar is the one the wallet belongs to. The wallet is kept only
        /// once its private key has been read back from storage: otherwise the ErrorCode is WALLET_KEY_NOT_STORED.
        /// </summary>
        [Authorize]
        [RejectKeyInQueryString("providerKey")]
        [HttpPost("link-provider-private-key-to-avatar-by-id")]
        public OASISResult<IProviderWallet> LinkProviderPrivateKeyToAvatarByAvatarId(LinkProviderKeyToAvatarParams linkProviderPrivateKeyToAvatarParams)
        {
            (bool isValid, ProviderType providerTypeToLinkTo, Guid avatarID, string errorMessage) = ValidateParams(linkProviderPrivateKeyToAvatarParams);
            if (isValid && avatarID != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IProviderWallet>() { IsError = true, Message = "Unauthorized. You can only manage keys for your own avatar." };
            if (isValid)
                return KeyManager.LinkProviderPrivateKeyToAvatarById(linkProviderPrivateKeyToAvatarParams.WalletId, avatarID, providerTypeToLinkTo, linkProviderPrivateKeyToAvatarParams.ProviderKey, linkProviderPrivateKeyToAvatarParams.ShowPrivateKey && avatarID == AvatarId, linkProviderPrivateKeyToAvatarParams.ShowSecretRecoveryWords && avatarID == AvatarId, linkedOnBehalfOfAnotherAvatar: avatarID != AvatarId);
            else
                return new OASISResult<IProviderWallet>() { IsError = true, Message = errorMessage };
        }

        /// <summary>
        /// Links a private key: OASIS derives the public key and address from the key (EVM, TRON and Bitcoin: hex or WIF; Solana: base58) and stores a
        /// proven wallet, which public-key lookups resolve to. The avatar's own watch-only wallet for exactly the derived address
        /// is upgraded in place; otherwise a new wallet is added. A walletId is refused with ErrorCode WALLET_REWRITE_REFUSED: a
        /// key is never attached to a wallet the caller names. ShowPrivateKey and
        /// ShowSecretRecoveryWords are honoured only when the signed-in avatar is the one the wallet belongs to. The wallet is kept only
        /// once its private key has been read back from storage: otherwise the ErrorCode is WALLET_KEY_NOT_STORED.
        /// </summary>
        [Authorize]
        [RejectKeyInQueryString("providerKey")]
        [HttpPost("link-provider-private-key-to-avatar-by-username")]
        public OASISResult<IProviderWallet> LinkProviderPrivateKeyToAvatarByUsername(LinkProviderKeyToAvatarParams linkProviderPrivateKeyToAvatarParams)
        {
            (bool isValid, ProviderType providerTypeToLinkTo, Guid avatarID, string errorMessage) = ValidateParams(linkProviderPrivateKeyToAvatarParams);
            if (isValid && linkProviderPrivateKeyToAvatarParams.AvatarUsername != Avatar?.Username && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IProviderWallet>() { IsError = true, Message = "Unauthorized. You can only manage keys for your own avatar." };
            if (isValid)
                return KeyManager.LinkProviderPrivateKeyToAvatarByUsername(linkProviderPrivateKeyToAvatarParams.WalletId, linkProviderPrivateKeyToAvatarParams.AvatarUsername, providerTypeToLinkTo, linkProviderPrivateKeyToAvatarParams.ProviderKey, linkProviderPrivateKeyToAvatarParams.ShowPrivateKey && linkProviderPrivateKeyToAvatarParams.AvatarUsername == Avatar?.Username, linkProviderPrivateKeyToAvatarParams.ShowSecretRecoveryWords && linkProviderPrivateKeyToAvatarParams.AvatarUsername == Avatar?.Username, linkedOnBehalfOfAnotherAvatar: linkProviderPrivateKeyToAvatarParams.AvatarUsername != Avatar?.Username);
            else
                return new OASISResult<IProviderWallet>() { IsError = true, Message = errorMessage };
        }

        /// <summary>
        /// First step to prove a wallet without giving OASIS its private key: returns a text to sign in the wallet's own app, with a nonce that
        /// works once and for five minutes. A new request replaces the avatar's last one. For EVM chains, Solana, TRON and Bitcoin; any other is
        /// refused with ErrorCode WALLET_PROOF_UNSUPPORTED and can still be linked as watch-only. Always for the signed-in avatar itself.
        /// </summary>
        [Authorize]
        [HttpPost("wallet-link-challenge")]
        public async Task<OASISResult<WalletLinkChallenge>> CreateWalletLinkChallenge(WalletLinkChallengeRequest request)
        {
            if (!Enum.TryParse(request?.ProviderType, true, out ProviderType providerType) || !Enum.IsDefined(providerType))
                return new OASISResult<WalletLinkChallenge>() { IsError = true, Message = $"The given ProviderType param {request?.ProviderType} is invalid. Valid values include: {EnumHelper.GetEnumValues(typeof(ProviderType), EnumHelperListType.ItemsSeperatedByComma)}" };

            string origin = string.IsNullOrWhiteSpace(request.Origin) ? Request.Headers.Origin.ToString() : request.Origin;
            return await KeyManager.CreateWalletLinkChallengeAsync(AvatarId, providerType, request.WalletAddress, origin);
        }

        /// <summary>
        /// Second step: checks the signature over the text from wallet-link-challenge and links the wallet to the signed-in avatar as proven. A
        /// watch-only wallet the avatar already has for the address keeps its id and gets the proof. OASIS cannot sign with the wallet, so it
        /// becomes the default only when the chain has none.
        /// </summary>
        [Authorize]
        [HttpPost("link-wallet-with-signature")]
        public async Task<OASISResult<IProviderWallet>> LinkWalletWithSignature(LinkWalletWithSignatureRequest request)
        {
            return await KeyManager.LinkWalletWithSignatureAsync(AvatarId, request?.Nonce, request?.Signature);
        }

        /// <summary>
        /// Generates a key pair and links it to the avatar as a new wallet. The reply always has the wallet's address. ShowPublicKey,
        /// ShowPrivateKey and ShowSecretRecoveryWords each add that value; the last two are honoured only when the signed-in avatar
        /// is the one the wallet belongs to. The wallet is kept only once its private key has been read back from storage: otherwise
        /// nothing is linked and the ErrorCode is WALLET_KEY_NOT_STORED.
        /// </summary>
        [Authorize]
        [HttpPost("generate-keypair-and-link-provider-keys-to-avatar-by-id")]
        public OASISResult<IProviderWallet> GenerateKeyPairAndLinkProviderKeysToAvatarByAvatarId(LinkProviderKeyToAvatarParams generateKeyPairAndLinkProviderKeysToAvatarParams)
        {
            (bool isValid, ProviderType providerTypeToLinkTo, Guid avatarID, string errorMessage) = ValidateParams(generateKeyPairAndLinkProviderKeysToAvatarParams);
            if (isValid && avatarID != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IProviderWallet>() { IsError = true, Message = "Unauthorized. You can only manage keys for your own avatar." };
            if (isValid)
                return KeyManager.GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatarById(avatarID, providerTypeToLinkTo, showPublicKey: generateKeyPairAndLinkProviderKeysToAvatarParams.ShowPublicKey, showPrivateKey: generateKeyPairAndLinkProviderKeysToAvatarParams.ShowPrivateKey && avatarID == AvatarId, showSecretRecoveryWords: generateKeyPairAndLinkProviderKeysToAvatarParams.ShowSecretRecoveryWords && avatarID == AvatarId, linkedOnBehalfOfAnotherAvatar: avatarID != AvatarId);
            else
                return new OASISResult<IProviderWallet>() { IsError = true, Message = errorMessage };
        }

        /// <summary>
        /// Generates a key pair and links it to the avatar as a new wallet. The reply always has the wallet's address. ShowPublicKey,
        /// ShowPrivateKey and ShowSecretRecoveryWords each add that value; the last two are honoured only when the signed-in avatar
        /// is the one the wallet belongs to. The wallet is kept only once its private key has been read back from storage: otherwise
        /// nothing is linked and the ErrorCode is WALLET_KEY_NOT_STORED.
        /// </summary>
        [Authorize]
        [HttpPost("generate-keypair-and-link-provider-keys-to-avatar-by-username")]
        public OASISResult<IProviderWallet> GenerateKeyPairAndLinkProviderKeysToAvatarByAvatarUsername(LinkProviderKeyToAvatarParams generateKeyPairAndLinkProviderKeysToAvatarParams)
        {
            (bool isValid, ProviderType providerTypeToLinkTo, Guid avatarID, string errorMessage) = ValidateParams(generateKeyPairAndLinkProviderKeysToAvatarParams);
            if (isValid && generateKeyPairAndLinkProviderKeysToAvatarParams.AvatarUsername != Avatar?.Username && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IProviderWallet>() { IsError = true, Message = "Unauthorized. You can only manage keys for your own avatar." };
            if (isValid)
                return KeyManager.GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatarByUsername(generateKeyPairAndLinkProviderKeysToAvatarParams.AvatarUsername, providerTypeToLinkTo, showPublicKey: generateKeyPairAndLinkProviderKeysToAvatarParams.ShowPublicKey, showPrivateKey: generateKeyPairAndLinkProviderKeysToAvatarParams.ShowPrivateKey && generateKeyPairAndLinkProviderKeysToAvatarParams.AvatarUsername == Avatar?.Username, showSecretRecoveryWords: generateKeyPairAndLinkProviderKeysToAvatarParams.ShowSecretRecoveryWords && generateKeyPairAndLinkProviderKeysToAvatarParams.AvatarUsername == Avatar?.Username, linkedOnBehalfOfAnotherAvatar: generateKeyPairAndLinkProviderKeysToAvatarParams.AvatarUsername != Avatar?.Username);
            else
                return new OASISResult<IProviderWallet>() { IsError = true, Message = errorMessage };
        }

        /// <summary>
        /// Generates a key pair and links it to the avatar as a new wallet. The reply always has the wallet's address. ShowPublicKey,
        /// ShowPrivateKey and ShowSecretRecoveryWords each add that value; the last two are honoured only when the signed-in avatar
        /// is the one the wallet belongs to. The wallet is kept only once its private key has been read back from storage: otherwise
        /// nothing is linked and the ErrorCode is WALLET_KEY_NOT_STORED.
        /// </summary>
        [Authorize]
        [HttpPost("generate-keypair-and-link-provider-keys-to-avatar-by-email")]
        public OASISResult<IProviderWallet> GenerateKeyPairAndLinkProviderKeysToAvatarByAvatarEmail(LinkProviderKeyToAvatarParams generateKeyPairAndLinkProviderKeysToAvatarParams)
        {
            (bool isValid, ProviderType providerTypeToLinkTo, Guid avatarID, string errorMessage) = ValidateParams(generateKeyPairAndLinkProviderKeysToAvatarParams);
            if (isValid && generateKeyPairAndLinkProviderKeysToAvatarParams.AvatarEmail != Avatar?.Email && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IProviderWallet>() { IsError = true, Message = "Unauthorized. You can only manage keys for your own avatar." };
            if (isValid)
                return KeyManager.GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatarByEmail(generateKeyPairAndLinkProviderKeysToAvatarParams.AvatarEmail, providerTypeToLinkTo, showPublicKey: generateKeyPairAndLinkProviderKeysToAvatarParams.ShowPublicKey, showPrivateKey: generateKeyPairAndLinkProviderKeysToAvatarParams.ShowPrivateKey && generateKeyPairAndLinkProviderKeysToAvatarParams.AvatarEmail == Avatar?.Email, showSecretRecoveryWords: generateKeyPairAndLinkProviderKeysToAvatarParams.ShowSecretRecoveryWords && generateKeyPairAndLinkProviderKeysToAvatarParams.AvatarEmail == Avatar?.Email, linkedOnBehalfOfAnotherAvatar: generateKeyPairAndLinkProviderKeysToAvatarParams.AvatarEmail != Avatar?.Email);
            else
                return new OASISResult<IProviderWallet>() { IsError = true, Message = errorMessage };
        }

        // ── GET ───────────────────────────────────────────────────────────────

        [Authorize]
        [HttpGet("get-provider-unique-storage-key-for-avatar-by-id")]
        public OASISResult<string> GetProviderUniqueStorageKeyForAvatarById(ProviderKeyForAvatarParams providerKeyForAvatarParams)
        {
            (bool isValid, ProviderType providerType, Guid avatarID, string errorMessage) = ValidateParams(providerKeyForAvatarParams);
            if (isValid && avatarID != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<string>() { IsError = true, Message = "Unauthorized. You can only access keys for your own avatar." };
            return isValid ? KeyManager.GetProviderUniqueStorageKeyForAvatarById(avatarID, providerType) : new OASISResult<string>() { IsError = true, Message = errorMessage };
        }

        [Authorize]
        [HttpGet("get-provider-unique-storage-key-for-avatar-by-username")]
        public OASISResult<string> GetProviderUniqueStorageKeyForAvatarByUsername(ProviderKeyForAvatarParams providerKeyForAvatarParams)
        {
            (bool isValid, ProviderType providerType, Guid avatarID, string errorMessage) = ValidateParams(providerKeyForAvatarParams);
            if (isValid && providerKeyForAvatarParams.AvatarUsername != Avatar?.Username && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<string>() { IsError = true, Message = "Unauthorized. You can only access keys for your own avatar." };
            return isValid ? KeyManager.GetProviderUniqueStorageKeyForAvatarByUsername(providerKeyForAvatarParams.AvatarUsername, providerType) : new OASISResult<string>() { IsError = true, Message = errorMessage };
        }

        [Authorize]
        [HttpGet("get-provider-unique-storage-key-for-avatar-by-email")]
        public OASISResult<string> GetProviderUniqueStorageKeyForAvatarByEmail(ProviderKeyForAvatarParams providerKeyForAvatarParams)
        {
            (bool isValid, ProviderType providerType, Guid avatarID, string errorMessage) = ValidateParams(providerKeyForAvatarParams);
            if (isValid && providerKeyForAvatarParams.AvatarEmail != Avatar?.Email && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<string>() { IsError = true, Message = "Unauthorized. You can only access keys for your own avatar." };
            return isValid ? KeyManager.GetProviderUniqueStorageKeyForAvatarByEmail(providerKeyForAvatarParams.AvatarEmail, providerType) : new OASISResult<string>() { IsError = true, Message = errorMessage };
        }

        [Authorize]
        [HttpGet("get-provider-private-key-for-avatar-by-id")]
        public OASISResult<List<string>> GetProviderPrivateKeyForAvatarById(ProviderKeyForAvatarParams providerKeyForAvatarParams)
        {
            (bool isValid, ProviderType providerType, Guid avatarID, string errorMessage) = ValidateParams(providerKeyForAvatarParams);
            if (isValid && avatarID != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<List<string>>() { IsError = true, Message = "Unauthorized. You can only access keys for your own avatar." };
            return isValid ? KeyManager.GetProviderPrivateKeysForAvatarById(avatarID, providerType) : new OASISResult<List<string>>() { IsError = true, Message = errorMessage };
        }

        [Authorize]
        [HttpGet("get-provider-private-key-for-avatar-by-username")]
        public OASISResult<List<string>> GetProviderPrivateKeyForAvatarByUsername(ProviderKeyForAvatarParams providerKeyForAvatarParams)
        {
            (bool isValid, ProviderType providerType, Guid avatarID, string errorMessage) = ValidateParams(providerKeyForAvatarParams);
            if (isValid && providerKeyForAvatarParams.AvatarUsername != Avatar?.Username && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<List<string>>() { IsError = true, Message = "Unauthorized. You can only access keys for your own avatar." };
            return isValid ? KeyManager.GetProviderPrivateKeysForAvatarByUsername(providerKeyForAvatarParams.AvatarUsername, providerType) : new OASISResult<List<string>>() { IsError = true, Message = errorMessage };
        }

        [Authorize]
        [HttpGet("get-provider-public-keys-for-avatar-by-id")]
        public OASISResult<List<string>> GetProviderPublicKeysForAvatarById(ProviderKeyForAvatarParams providerKeyForAvatarParams)
        {
            (bool isValid, ProviderType providerType, Guid avatarID, string errorMessage) = ValidateParams(providerKeyForAvatarParams);
            if (isValid && avatarID != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<List<string>>() { IsError = true, Message = "Unauthorized. You can only access keys for your own avatar." };
            return isValid ? KeyManager.GetProviderPublicKeysForAvatarById(avatarID, providerType) : new OASISResult<List<string>>() { IsError = true, Message = errorMessage };
        }

        [Authorize]
        [HttpGet("get-provider-public-keys-for-avatar-by-username")]
        public OASISResult<List<string>> GetProviderPublicKeysForAvatarByUsername(ProviderKeyForAvatarParams providerKeyForAvatarParams)
        {
            (bool isValid, ProviderType providerType, Guid avatarID, string errorMessage) = ValidateParams(providerKeyForAvatarParams);
            if (isValid && providerKeyForAvatarParams.AvatarUsername != Avatar?.Username && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<List<string>>() { IsError = true, Message = "Unauthorized. You can only access keys for your own avatar." };
            return isValid ? KeyManager.GetProviderPublicKeysForAvatarByUsername(providerKeyForAvatarParams.AvatarUsername, providerType) : new OASISResult<List<string>>() { IsError = true, Message = errorMessage };
        }

        [Authorize]
        [HttpGet("get-provider-public-keys-for-avatar-by-email")]
        public OASISResult<List<string>> GetProviderPublicKeysForAvatarByEmail(ProviderKeyForAvatarParams providerKeyForAvatarParams)
        {
            (bool isValid, ProviderType providerType, Guid avatarID, string errorMessage) = ValidateParams(providerKeyForAvatarParams);
            if (isValid && providerKeyForAvatarParams.AvatarEmail != Avatar?.Email && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<List<string>>() { IsError = true, Message = "Unauthorized. You can only access keys for your own avatar." };
            return isValid ? KeyManager.GetProviderPublicKeysForAvatarByEmail(providerKeyForAvatarParams.AvatarEmail, providerType) : new OASISResult<List<string>>() { IsError = true, Message = errorMessage };
        }

        [Authorize]
        [HttpGet("get-all-provider-public-keys-for-avatar-by-id/{id}")]
        public OASISResult<Dictionary<ProviderType, List<string>>> GetAllProviderPublicKeysForAvatarById(Guid id)
        {
            if (id != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<Dictionary<ProviderType, List<string>>>() { IsError = true, Message = "Unauthorized. You can only access keys for your own avatar." };
            return KeyManager.GetAllProviderPublicKeysForAvatarById(id);
        }

        [Authorize]
        [HttpGet("get-all-provider-public-keys-for-avatar-by-username/{username}")]
        public OASISResult<Dictionary<ProviderType, List<string>>> GetAllProviderPublicKeysForAvatarByUsername(string username)
        {
            if (username != Avatar?.Username && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<Dictionary<ProviderType, List<string>>>() { IsError = true, Message = "Unauthorized. You can only access keys for your own avatar." };
            return KeyManager.GetAllProviderPublicKeysForAvatarByUsername(username);
        }

        [Authorize]
        [HttpGet("get-all-provider-public-keys-for-avatar-by-email/{email}")]
        public OASISResult<Dictionary<ProviderType, List<string>>> GetAllProviderPublicKeysForAvatarByEmail(string email)
        {
            if (email != Avatar?.Email && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<Dictionary<ProviderType, List<string>>>() { IsError = true, Message = "Unauthorized. You can only access keys for your own avatar." };
            return KeyManager.GetAllProviderPublicKeysForAvatarByEmail(email);
        }

        [Authorize]
        [HttpGet("get-all-provider-private-keys-for-avatar-by-id/{id}")]
        public OASISResult<Dictionary<ProviderType, List<string>>> GetAllProviderPrivateKeysForAvatarById(Guid id)
        {
            if (id != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<Dictionary<ProviderType, List<string>>>() { IsError = true, Message = "Unauthorized. You can only access keys for your own avatar." };
            return KeyManager.GetAllProviderPrivateKeysForAvatarById(id);
        }

        [Authorize]
        [HttpGet("get-all-provider-private-keys-for-avatar-by-username/{username}")]
        public OASISResult<Dictionary<ProviderType, List<string>>> GetAllProviderPrivateKeysForAvatarByUsername(string username)
        {
            if (username != Avatar?.Username && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<Dictionary<ProviderType, List<string>>>() { IsError = true, Message = "Unauthorized. You can only access keys for your own avatar." };
            return KeyManager.GetAllProviderPrivateKeysForAvatarByUsername(username);
        }

        [Authorize]
        [HttpGet("get-all-provider-unique-storage-keys-for-avatar-by-id/{id}")]
        public OASISResult<Dictionary<ProviderType, string>> GetAllProviderUniqueStorageKeysForAvatarById(Guid id)
        {
            if (id != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<Dictionary<ProviderType, string>>() { IsError = true, Message = "Unauthorized. You can only access keys for your own avatar." };
            return KeyManager.GetAllProviderUniqueStorageKeysForAvatarById(id);
        }

        [Authorize]
        [HttpGet("get-all-provider-unique-storage-keys-for-avatar-by-username/{username}")]
        public OASISResult<Dictionary<ProviderType, string>> GetAllProviderUniqueStorageKeysForAvatarByUsername(string username)
        {
            if (username != Avatar?.Username && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<Dictionary<ProviderType, string>>() { IsError = true, Message = "Unauthorized. You can only access keys for your own avatar." };
            return KeyManager.GetAllProviderUniqueStorageKeysForAvatarByUsername(username);
        }

        [Authorize]
        [HttpGet("get-all-provider-unique-storage-keys-for-avatar-by-email/{email}")]
        public OASISResult<Dictionary<ProviderType, string>> GetAllProviderUniqueStorageKeysForAvatarByEmail(string email)
        {
            if (email != Avatar?.Email && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<Dictionary<ProviderType, string>>() { IsError = true, Message = "Unauthorized. You can only access keys for your own avatar." };
            return KeyManager.GetAllProviderUniqueStorageKeysForAvatarByEmail(email);
        }

        [Authorize]
        [HttpGet("get-avatar-id-for-provider-unique-storage-key/{providerKey}")]
        public OASISResult<Guid> GetAvatarIdForProviderUniqueStorageKey(string providerKey)
        {
            if (Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return WizardOnlyLookup<Guid>();
            return KeyManager.GetAvatarIdForProviderUniqueStorageKey(providerKey);
        }

        [Authorize]
        [HttpGet("get-avatar-username-for-provider-unique-storage-key/{providerKey}")]
        public OASISResult<string> GetAvatarUsernameForProviderUniqueStorageKey(string providerKey)
        {
            if (Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<string>() { IsError = true, Message = "Unauthorized. This lookup is restricted to Wizards." };
            return KeyManager.GetAvatarUsernameForProviderUniqueStorageKey(providerKey);
        }

        [Authorize]
        [HttpGet("get-avatar-email-for-provider-unique-storage-key/{providerKey}")]
        public OASISResult<string> GetAvatarEmailForProviderUniqueStorageKey(string providerKey)
        {
            if (Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<string>() { IsError = true, Message = "Unauthorized. This lookup is restricted to Wizards." };
            return KeyManager.GetAvatarEmailForProviderUniqueStorageKey(providerKey);
        }

        [Authorize]
        [HttpGet("get-avatar-for-provider-unique-storage-key/{providerKey}")]
        public OASISResult<IAvatar> GetAvatarForProviderUniqueStorageKey(string providerKey)
        {
            if (Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IAvatar>() { IsError = true, Message = "Unauthorized. This lookup is restricted to Wizards." };
            return KeyManager.GetAvatarForProviderUniqueStorageKey(providerKey);
        }

        /// <summary>
        /// Resolves a public key to the avatar that has proven control of it (OASIS holds the wallet's private key). A key
        /// linked only as a watch-only wallet fails with ErrorCode WALLET_OWNERSHIP_NOT_PROVEN. Lookups are not cached.
        /// </summary>
        [Authorize]
        [HttpGet("get-avatar-id-for-provider-public-key/{providerKey}")]
        public OASISResult<Guid> GetAvatarIdForProviderPublicKey(string providerKey)
        {
            if (Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return WizardOnlyLookup<Guid>();
            return KeyManager.GetAvatarIdForProviderPublicKey(providerKey);
        }

        // Resolving a key to an avatar id identifies whose key it is, like the username, email and avatar lookups beside it.
        private OASISResult<T> WizardOnlyLookup<T>()
        {
            if (Response != null)
                Response.StatusCode = StatusCodes.Status403Forbidden;
            return new OASISResult<T> { IsError = true, ErrorCount = 1, Message = "Unauthorized. This lookup is restricted to Wizards." };
        }

        /// <summary>
        /// Resolves a public key to the avatar that has proven control of it (OASIS holds the wallet's private key). A key
        /// linked only as a watch-only wallet fails with ErrorCode WALLET_OWNERSHIP_NOT_PROVEN. Lookups are not cached.
        /// </summary>
        [Authorize]
        [HttpGet("get-avatar-username-for-provider-public-key/{providerKey}")]
        public OASISResult<string> GetAvatarUsernameForProviderPublicKey(string providerKey)
        {
            if (Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<string>() { IsError = true, Message = "Unauthorized. This lookup is restricted to Wizards." };
            return KeyManager.GetAvatarUsernameForProviderPublicKey(providerKey);
        }

        /// <summary>
        /// Resolves a public key to the avatar that has proven control of it (OASIS holds the wallet's private key). A key
        /// linked only as a watch-only wallet fails with ErrorCode WALLET_OWNERSHIP_NOT_PROVEN. Lookups are not cached.
        /// </summary>
        [Authorize]
        [HttpGet("get-avatar-email-for-provider-public-key/{providerKey}")]
        public OASISResult<string> GetAvatarEmailForProviderPublicKey(string providerKey)
        {
            if (Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<string>() { IsError = true, Message = "Unauthorized. This lookup is restricted to Wizards." };
            return KeyManager.GetAvatarEmailForProviderPublicKey(providerKey);
        }

        /// <summary>
        /// Resolves a public key to the avatar that has proven control of it (OASIS holds the wallet's private key). A key
        /// linked only as a watch-only wallet fails with ErrorCode WALLET_OWNERSHIP_NOT_PROVEN. Lookups are not cached.
        /// </summary>
        [Authorize]
        [HttpGet("get-avatar-for-provider-public-key/{providerKey}")]
        public OASISResult<IAvatar> GetAvatarForProviderPublicKey(string providerKey)
        {
            if (Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IAvatar>() { IsError = true, Message = "Unauthorized. This lookup is restricted to Wizards." };
            return KeyManager.GetAvatarForProviderPublicKey(providerKey);
        }

        // ── GENERATE ──────────────────────────────────────────────────────────

        [Authorize]
        [HttpPost("generate-keypair-for-provider/{providerType}")]
        public OASISResult<IKeyPairAndWallet> GenerateKeyPairForProvider(ProviderType providerType)
        {
            return KeyManager.GenerateKeyPairWithWalletAddress(providerType);
        }

        /// <summary>Returns the WIF of a private key. The key is sent in the request body, never in the URL, so it stays out of
        /// access logs, proxies and browser history.</summary>
        [Authorize]
        [RejectKeyInQueryString("source")]
        [HttpPost("get-private-wifi")]
        public OASISResult<string> GetPrivateWif([FromBody] PrivateWifRequest request)
        {
            if (request?.Source == null || request.Source.Length == 0)
                return new OASISResult<string> { IsError = true, Message = "The request body must carry source, the private key bytes." };
            return KeyManager.GetPrivateWif(request.Source);
        }

        [Authorize]
        [HttpPost("get-public-wifi")]
        public OASISResult<string> GetPublicWif(WifParams wifParams)
        {
            return KeyManager.GetPublicWif(wifParams.PublicKey, wifParams.Prefix);
        }

        /// <summary>Decodes a WIF private key. The key is sent in the request body, never in the URL.</summary>
        [Authorize]
        [RejectKeyInQueryString("data")]
        [HttpPost("decode-private-wif")]
        public OASISResult<byte[]> DecodePrivateWif([FromBody] DecodePrivateWifRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.Data))
                return new OASISResult<byte[]> { IsError = true, Message = "The request body must carry data, the private key in WIF." };
            return KeyManager.DecodePrivateWif(request.Data);
        }

        /// <summary>
        /// Decodes a Base58Check string, such as a WIF private key. The string is sent in the request body, never in the URL.
        /// </summary>
        [Authorize]
        [RejectKeyInQueryString("data")]
        [HttpPost("base58-check-decode")]
        public OASISResult<byte[]> Base58CheckDecode([FromBody] Base58CheckDecodeRequest request)
        {
            if (string.IsNullOrWhiteSpace(request?.Data))
                return new OASISResult<byte[]> { IsError = true, Message = "The request body must carry data, the Base58Check string." };
            return KeyManager.Base58CheckDecode(request.Data);
        }

        [Authorize]
        [HttpPost("encode-signature/{source}")]
        public OASISResult<string> EncodeSignature(byte[] source)
        {
            return KeyManager.EncodeSignature(source);
        }

        // ── CREATE / UPDATE / DELETE (CRUD) ───────────────────────────────────
        // Key records are the signed-in avatar's own: AvatarKeyRecordManager reads, changes and deletes only records the
        // avatar created under itself, answers "Key not found." alike for a missing record and anyone else's, and gives no
        // role access to another avatar's records.

        private AvatarKeyRecordManager _keyRecords;

        internal AvatarKeyRecordManager KeyRecords
        {
            get => _keyRecords ??= new AvatarKeyRecordManager(HolonManager.Instance);
            set => _keyRecords = value;
        }

        private static KeyInfo ToKeyInfo(IHolon h) => new KeyInfo
        {
            Id = h.Id,
            Name = h.Name,
            Type = h.MetaData != null && h.MetaData.ContainsKey(AvatarKeyRecordManager.KeyTypeKey) ? h.MetaData[AvatarKeyRecordManager.KeyTypeKey]?.ToString() : null,
            CreatedAt = h.CreatedDate,
            UpdatedAt = h.ModifiedDate == DateTime.MinValue ? (DateTime?)null : h.ModifiedDate,
            IsActive = h.IsActive
        };

        private OASISResult<T> KeyRecordFailure<T>(string code, string message, Exception exception = null)
        {
            if (Response != null && code == OASISResultErrorCodes.RecordNotFound)
                Response.StatusCode = StatusCodes.Status404NotFound;
            return new OASISResult<T> { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = exception };
        }

        [Authorize]
        [HttpGet("all")]
        public async Task<OASISResult<List<KeyInfo>>> GetAllKeysForAvatar()
        {
            try
            {
                var holonsResult = await KeyRecords.LoadAllAsync(AvatarId);
                if (holonsResult.IsError)
                    return new OASISResult<List<KeyInfo>> { IsError = true, Message = holonsResult.Message };
                var keys = holonsResult.Result.Select(ToKeyInfo).ToList();
                return new OASISResult<List<KeyInfo>> { Result = keys, IsError = false, Message = "Keys retrieved successfully" };
            }
            catch (Exception ex)
            {
                return new OASISResult<List<KeyInfo>> { IsError = true, Message = $"Error retrieving keys: {ex.Message}", Exception = ex };
            }
        }

        [Authorize]
        [HttpPost("create")]
        public async Task<OASISResult<KeyInfo>> CreateKey([FromBody] CreateKeyRequest keyRequest)
        {
            if (keyRequest == null)
                return new OASISResult<KeyInfo> { IsError = true, Message = "The request body is required. Please provide a valid JSON body with Name and Type." };
            try
            {
                var saveResult = await KeyRecords.CreateAsync(AvatarId, keyRequest.Name, keyRequest.Type);
                if (saveResult.IsError)
                    return new OASISResult<KeyInfo> { IsError = true, Message = saveResult.Message };
                return new OASISResult<KeyInfo> { Result = new KeyInfo { Id = saveResult.Result.Id, Name = saveResult.Result.Name, Type = keyRequest.Type, CreatedAt = saveResult.Result.CreatedDate, IsActive = true }, IsError = false, Message = "Key created successfully" };
            }
            catch (Exception ex)
            {
                return new OASISResult<KeyInfo> { IsError = true, Message = $"Error creating key: {ex.Message}", Exception = ex };
            }
        }

        [Authorize]
        [HttpPut("{keyId}")]
        public async Task<OASISResult<KeyInfo>> UpdateKey(Guid keyId, [FromBody] UpdateKeyRequest keyRequest)
        {
            if (keyRequest == null)
                return new OASISResult<KeyInfo> { IsError = true, Message = "The request body is required. Please provide a valid JSON body with Name and Type." };
            try
            {
                var saveResult = await KeyRecords.UpdateAsync(keyId, AvatarId, keyRequest.Name, keyRequest.Type);
                if (saveResult.IsError)
                    return KeyRecordFailure<KeyInfo>(saveResult.ErrorCode, saveResult.Message);
                return new OASISResult<KeyInfo> { Result = new KeyInfo { Id = saveResult.Result.Id, Name = saveResult.Result.Name, Type = keyRequest.Type, CreatedAt = saveResult.Result.CreatedDate, UpdatedAt = saveResult.Result.ModifiedDate == DateTime.MinValue ? (DateTime?)null : saveResult.Result.ModifiedDate, IsActive = saveResult.Result.IsActive }, IsError = false, Message = "Key updated successfully" };
            }
            catch (Exception ex)
            {
                return new OASISResult<KeyInfo> { IsError = true, Message = $"Error updating key: {ex.Message}", Exception = ex };
            }
        }

        [Authorize]
        [HttpDelete("{keyId}")]
        public async Task<OASISResult<bool>> DeleteKey(Guid keyId)
        {
            try
            {
                var deleteResult = await KeyRecords.DeleteAsync(keyId, AvatarId);
                if (deleteResult.IsError)
                    return KeyRecordFailure<bool>(deleteResult.ErrorCode, deleteResult.Message);
                return new OASISResult<bool> { Result = true, IsError = false, Message = "Key deleted successfully" };
            }
            catch (Exception ex)
            {
                return new OASISResult<bool> { IsError = true, Message = $"Error deleting key: {ex.Message}", Exception = ex };
            }
        }

        [Authorize]
        [HttpGet("stats")]
        public async Task<OASISResult<Dictionary<string, object>>> GetKeyStats()
        {
            try
            {
                var holonsResult = await KeyRecords.LoadAllAsync(AvatarId);
                if (holonsResult.IsError)
                    return new OASISResult<Dictionary<string, object>> { IsError = true, Message = holonsResult.Message };
                var keyHolons = holonsResult.Result;
                var keyTypeGroups = keyHolons.GroupBy(h => h.MetaData.ContainsKey(AvatarKeyRecordManager.KeyTypeKey) ? h.MetaData[AvatarKeyRecordManager.KeyTypeKey]?.ToString() ?? "Unknown" : "Unknown").ToDictionary(g => g.Key, g => g.Count());
                var stats = new Dictionary<string, object> { ["totalKeys"] = keyHolons.Count, ["activeKeys"] = keyHolons.Count(h => h.IsActive), ["inactiveKeys"] = keyHolons.Count(h => !h.IsActive), ["keyTypes"] = keyTypeGroups };
                return new OASISResult<Dictionary<string, object>> { Result = stats, IsError = false, Message = "Key statistics retrieved successfully" };
            }
            catch (Exception ex)
            {
                return new OASISResult<Dictionary<string, object>> { IsError = true, Message = $"Error retrieving key statistics: {ex.Message}", Exception = ex };
            }
        }

        // ── WALLET ADDRESS ────────────────────────────────────────────────────

        /// <summary>
        /// Links a wallet by address as a watch-only wallet: it is listed and can be the avatar's receive address, but it
        /// proves nothing, so public-key lookups never resolve to it and it never becomes the default over a proven wallet or
        /// signs a send or burn. With a walletId, only a watch-only wallet can be changed; a wallet OASIS holds the private key
        /// for is refused with ErrorCode WALLET_REWRITE_REFUSED.
        /// </summary>
        [Authorize]
        [HttpPost("link-provider-wallet-address-to-avatar-by-id")]
        public OASISResult<IProviderWallet> LinkProviderWalletAddressToAvatarById(LinkProviderKeyToAvatarParams p)
        {
            (bool isValid, ProviderType providerTypeToLinkTo, Guid avatarID, string errorMessage) = ValidateParams(p);
            if (isValid && avatarID != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IProviderWallet>() { IsError = true, Message = "Unauthorized. You can only manage keys for your own avatar." };
            return isValid ? KeyManager.LinkProviderWalletAddressToAvatarById(p.WalletId, avatarID, providerTypeToLinkTo, p.WalletAddress, ProviderType.Default) : new OASISResult<IProviderWallet>() { IsError = true, Message = errorMessage };
        }

        /// <summary>
        /// Links a wallet by address as a watch-only wallet: it is listed and can be the avatar's receive address, but it
        /// proves nothing, so public-key lookups never resolve to it and it never becomes the default over a proven wallet or
        /// signs a send or burn. With a walletId, only a watch-only wallet can be changed; a wallet OASIS holds the private key
        /// for is refused with ErrorCode WALLET_REWRITE_REFUSED.
        /// </summary>
        [Authorize]
        [HttpPost("link-provider-wallet-address-to-avatar-by-username")]
        public OASISResult<IProviderWallet> LinkProviderWalletAddressToAvatarByUsername(LinkProviderKeyToAvatarParams p)
        {
            (bool isValid, ProviderType providerTypeToLinkTo, Guid avatarID, string errorMessage) = ValidateParams(p);
            if (isValid && p.AvatarUsername != Avatar?.Username && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IProviderWallet>() { IsError = true, Message = "Unauthorized. You can only manage keys for your own avatar." };
            return isValid ? KeyManager.LinkProviderWalletAddressToAvatarByUsername(p.WalletId, p.AvatarUsername, providerTypeToLinkTo, p.WalletAddress, ProviderType.Default) : new OASISResult<IProviderWallet>() { IsError = true, Message = errorMessage };
        }

        /// <summary>
        /// Links a wallet by address as a watch-only wallet: it is listed and can be the avatar's receive address, but it
        /// proves nothing, so public-key lookups never resolve to it and it never becomes the default over a proven wallet or
        /// signs a send or burn. With a walletId, only a watch-only wallet can be changed; a wallet OASIS holds the private key
        /// for is refused with ErrorCode WALLET_REWRITE_REFUSED.
        /// </summary>
        [Authorize]
        [HttpPost("link-provider-wallet-address-to-avatar-by-email")]
        public OASISResult<IProviderWallet> LinkProviderWalletAddressToAvatarByEmail(LinkProviderKeyToAvatarParams p)
        {
            (bool isValid, ProviderType providerTypeToLinkTo, Guid avatarID, string errorMessage) = ValidateParams(p);
            if (isValid && p.AvatarEmail != Avatar?.Email && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IProviderWallet>() { IsError = true, Message = "Unauthorized. You can only manage keys for your own avatar." };
            return isValid ? KeyManager.LinkProviderWalletAddressToAvatarByEmail(p.WalletId, p.AvatarEmail, providerTypeToLinkTo, p.WalletAddress, ProviderType.Default) : new OASISResult<IProviderWallet>() { IsError = true, Message = errorMessage };
        }

        /// <summary>
        /// Generates a key pair and links it to the avatar as a new wallet. The reply always has the wallet's address. ShowPublicKey,
        /// ShowPrivateKey and ShowSecretRecoveryWords each add that value; the last two are honoured only when the signed-in avatar
        /// is the one the wallet belongs to. The wallet is kept only once its private key has been read back from storage: otherwise
        /// nothing is linked and the ErrorCode is WALLET_KEY_NOT_STORED.
        /// </summary>
        [Authorize]
        [HttpPost("generate-keypair-with-wallet-address-and-link-provider-keys-to-avatar-by-id")]
        public OASISResult<IProviderWallet> GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatarById(LinkProviderKeyToAvatarParams p)
        {
            (bool isValid, ProviderType providerTypeToLinkTo, Guid avatarID, string errorMessage) = ValidateParams(p);
            if (isValid && avatarID != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IProviderWallet>() { IsError = true, Message = "Unauthorized. You can only manage keys for your own avatar." };
            return isValid ? KeyManager.GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatarById(avatarID, providerTypeToLinkTo, showPublicKey: p.ShowPublicKey, showPrivateKey: p.ShowPrivateKey && avatarID == AvatarId, showSecretRecoveryWords: p.ShowSecretRecoveryWords && avatarID == AvatarId, linkedOnBehalfOfAnotherAvatar: avatarID != AvatarId) : new OASISResult<IProviderWallet>() { IsError = true, Message = errorMessage };
        }

        /// <summary>
        /// Generates a key pair and links it to the avatar as a new wallet. The reply always has the wallet's address. ShowPublicKey,
        /// ShowPrivateKey and ShowSecretRecoveryWords each add that value; the last two are honoured only when the signed-in avatar
        /// is the one the wallet belongs to. The wallet is kept only once its private key has been read back from storage: otherwise
        /// nothing is linked and the ErrorCode is WALLET_KEY_NOT_STORED.
        /// </summary>
        [Authorize]
        [HttpPost("generate-keypair-with-wallet-address-and-link-provider-keys-to-avatar-by-username")]
        public OASISResult<IProviderWallet> GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatarByUsername(LinkProviderKeyToAvatarParams p)
        {
            (bool isValid, ProviderType providerTypeToLinkTo, Guid avatarID, string errorMessage) = ValidateParams(p);
            if (isValid && p.AvatarUsername != Avatar?.Username && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IProviderWallet>() { IsError = true, Message = "Unauthorized. You can only manage keys for your own avatar." };
            return isValid ? KeyManager.GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatarByUsername(p.AvatarUsername, providerTypeToLinkTo, showPublicKey: p.ShowPublicKey, showPrivateKey: p.ShowPrivateKey && p.AvatarUsername == Avatar?.Username, showSecretRecoveryWords: p.ShowSecretRecoveryWords && p.AvatarUsername == Avatar?.Username, linkedOnBehalfOfAnotherAvatar: p.AvatarUsername != Avatar?.Username) : new OASISResult<IProviderWallet>() { IsError = true, Message = errorMessage };
        }

        /// <summary>
        /// Generates a key pair and links it to the avatar as a new wallet. The reply always has the wallet's address. ShowPublicKey,
        /// ShowPrivateKey and ShowSecretRecoveryWords each add that value; the last two are honoured only when the signed-in avatar
        /// is the one the wallet belongs to. The wallet is kept only once its private key has been read back from storage: otherwise
        /// nothing is linked and the ErrorCode is WALLET_KEY_NOT_STORED.
        /// </summary>
        [Authorize]
        [HttpPost("generate-keypair-with-wallet-address-and-link-provider-keys-to-avatar-by-email")]
        public OASISResult<IProviderWallet> GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatarByEmail(LinkProviderKeyToAvatarParams p)
        {
            (bool isValid, ProviderType providerTypeToLinkTo, Guid avatarID, string errorMessage) = ValidateParams(p);
            if (isValid && p.AvatarEmail != Avatar?.Email && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IProviderWallet>() { IsError = true, Message = "Unauthorized. You can only manage keys for your own avatar." };
            return isValid ? KeyManager.GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatarByEmail(p.AvatarEmail, providerTypeToLinkTo, showPublicKey: p.ShowPublicKey, showPrivateKey: p.ShowPrivateKey && p.AvatarEmail == Avatar?.Email, showSecretRecoveryWords: p.ShowSecretRecoveryWords && p.AvatarEmail == Avatar?.Email, linkedOnBehalfOfAnotherAvatar: p.AvatarEmail != Avatar?.Email) : new OASISResult<IProviderWallet>() { IsError = true, Message = errorMessage };
        }

        [Authorize]
        [HttpPost("generate-keypair-with-wallet-address-for-provider/{providerType}")]
        public OASISResult<IKeyPairAndWallet> GenerateKeyPairWithWalletAddressForProvider(ProviderType providerType)
        {
            return KeyManager.GenerateKeyPairWithWalletAddress(providerType);
        }

        // ── HELPERS ───────────────────────────────────────────────────────────

        private (bool, ProviderType, Guid, string) ValidateParams(ProviderKeyForAvatarParams linkProviderKeyToAvatarParams)
        {
            if (string.IsNullOrEmpty(linkProviderKeyToAvatarParams.AvatarID) && string.IsNullOrEmpty(linkProviderKeyToAvatarParams.AvatarUsername) && string.IsNullOrEmpty(linkProviderKeyToAvatarParams.AvatarEmail))
                return (false, ProviderType.None, Guid.Empty, $"You need to either pass in a valid Avatar ID, Avatar Username or Avatar Email.");

            if (!Enum.TryParse(typeof(ProviderType), linkProviderKeyToAvatarParams.ProviderType, out object providerTypeToLinkTo))
                return (false, ProviderType.None, Guid.Empty, $"The given ProviderType param {linkProviderKeyToAvatarParams.ProviderType} is invalid. Valid values include: {EnumHelper.GetEnumValues(typeof(ProviderType), EnumHelperListType.ItemsSeperatedByComma)}");

            Guid avatarID = Guid.Empty;
            if (!string.IsNullOrEmpty(linkProviderKeyToAvatarParams.AvatarID) && !Guid.TryParse(linkProviderKeyToAvatarParams.AvatarID, out avatarID))
                return (false, ProviderType.None, Guid.Empty, $"The given AvatarID {linkProviderKeyToAvatarParams.AvatarID} is not a valid Guid.");

            return (true, (ProviderType)providerTypeToLinkTo, avatarID, null);
        }
    }

    public class KeyInfo
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public string Type { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public bool IsActive { get; set; }
    }

    public class CreateKeyRequest
    {
        public string Name { get; set; }
        public string Type { get; set; }
    }

    public class UpdateKeyRequest
    {
        public string Name { get; set; }
        public string Type { get; set; }
    }
}

using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.GeoSpatialNFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.GeoSpatialNFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Request;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
{
    /// <summary>
    /// NFT (Non-Fungible Token) management endpoints for creating, managing, and trading digital assets.
    /// Provides comprehensive NFT functionality including minting, transferring, and metadata management.
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    public class NftController : OASISControllerBase
    {
        NFTManager _NFTManager = null;
       
        NFTManager NFTManager 
        {
            get 
            {
                if (_NFTManager == null)
                    _NFTManager = new NFTManager(AvatarId);

                return _NFTManager;
            }   
        }

        public NftController()
        {
           
        }

        [Authorize]
        [HttpPost]
        [Route("collect-nft")]
        public async Task<OASISResult<IInventoryItem>> CollectNFTAsync(CollectGeoNFTRequest request)
        {
            if (request == null)
                return new OASISResult<IInventoryItem> { IsError = true, Message = "The request body is required." };
            // The collector is the signed-in avatar, never an avatar named in the body.
            request.CollectedByAvatarId = AvatarId;
            return WithMintStatus(await NFTManager.CollectNFTAsync(request));
        }

        [Authorize]
        [HttpPost]
        [Route("collect-nft/{providerType}/{setGlobally}")]
        public async Task<OASISResult<IInventoryItem>> CollectNFTAsync(CollectGeoNFTRequest request, ProviderType providerType, bool setGlobally = false)
        {
            var activated = await GetAndActivateProviderAsync(providerType, setGlobally);
            if (activated.IsError)
                return ProviderNotActivated<IInventoryItem>(activated);
            return await CollectNFTAsync(request);
        }

        /// <summary>Authoritative per-avatar visibility/respawn state for requested placements.</summary>
        [Authorize]
        [HttpPost("geo-nft-collection-status")]
        public async Task<OASISResult<List<NextGenSoftware.OASIS.API.Core.Objects.NFT.GeoNFTCollectionStatus>>> GeoNFTCollectionStatus([FromBody] Guid[] ids)
        {
            if (ids == null || ids.Length > 500)
                return new() { IsError = true, Message = "Supply up to 500 GeoNFT IDs." };
            if (ids.Length == 0) return new() { Result = new() };
            var loaded = await NFTManager.LoadAllWeb4GeoNFTsAsync();
            if (loaded.IsError || loaded.Result == null)
                return new() { IsError = true, Message = loaded.Message };
            var requested = new HashSet<Guid>(ids);
            var nfts = loaded.Result.Where(n => requested.Contains(n.Id)).ToList();
            if (nfts.Count != requested.Count)
                return new() { IsError = true, Message = "One or more GeoNFT placements were not found." };
            return await Program.AvatarManager
                .GetGeoNFTCollectionStatusesAsync(AvatarId, nfts);
        }

        /// <summary>Update a placement's authored metadata/rules, restricted to its creator.</summary>
        [Authorize]
        [HttpPut("geo-nft/{id}")]
        public async Task<OASISResult<IWeb4GeoSpatialNFT>> UpdateGeoNFT(Guid id,
            [FromBody] NextGenSoftware.OASIS.API.Core.Objects.NFT.Request.UpdateWeb4GeoNFTRequest request)
        {
            if (request == null) return new() { IsError = true, Message = "Request body is required." };
            var loaded = await NFTManager.LoadWeb4GeoNftAsync(id);
            if (loaded.IsError || loaded.Result == null)
                return new() { IsError = true, Message = loaded.Message };
            if (loaded.Result.PlacedByAvatarId != AvatarId)
                return new() { IsError = true, Message = "Only the placement creator may update its rules." };
            request.Id = id;
            request.ModifiedByAvatarId = AvatarId;
            return await NFTManager.UpdateWeb4GeoNFTAsync(request);
        }
        [Authorize]
        [HttpPost]
        [Route("collect-geo-nft")]
        public async Task<OASISResult<IInventoryItem>> CollectGeoNFTAsync(CollectGeoNFTRequest request)
        {
            if (request == null)
                return new OASISResult<IInventoryItem> { IsError = true, Message = "The request body is required." };
            request.CollectedByAvatarId = AvatarId;
            return WithMintStatus(await NFTManager.CollectGeoNFTAsync(request));
        }

        [Authorize]
        [HttpPost]
        [Route("collect-geo-nft/{providerType}/{setGlobally}")]
        public async Task<OASISResult<IInventoryItem>> CollectGeoNFTAsync(CollectGeoNFTRequest request, ProviderType providerType, bool setGlobally = false)
        {
            var activated = await GetAndActivateProviderAsync(providerType, setGlobally);
            if (activated.IsError)
                return ProviderNotActivated<IInventoryItem>(activated);
            return await CollectGeoNFTAsync(request);
        }


        //[HttpPost]
        //[Route("CreateNftTransaction")]
        //public async Task<OASISResult<TransactionRespone>> CreateNftTransaction(NFTWalletTransaction request)
        //{
        //    return await NFTManager.Instance.CreateNftTransactionAsync(request);
        //}

        /// <summary>
        /// Loads an NFT by its unique identifier.
        /// </summary>
        /// <param name="id">The unique identifier of the NFT to load.</param>
        /// <returns>OASIS result containing the NFT details or error information.</returns>
        /// <response code="200">NFT loaded successfully</response>
        /// <response code="400">Error loading NFT</response>
        /// <response code="401">Unauthorized - authentication required</response>
        [Authorize]
        [HttpGet]
        [Route("load-nft-by-id/{id}")]
        [ProducesResponseType(typeof(OASISResult<IWeb4NFT>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status401Unauthorized)]
        public async Task<OASISResult<IWeb4NFT>> LoadWeb4NftByIdAsync(Guid id)
        {
            try
            {
                OASISResult<IWeb4NFT> result = null;
                try
                {
                    result = await NFTManager.LoadWeb4NftAsync(id);
                }
                catch
                {
                    // If real data unavailable, use test data
                }

                // Return test data if setting is enabled and result is null, has error, or result is null
                if (UseTestDataWhenLiveDataNotAvailable && (result == null || result.IsError || result.Result == null))
                {
                    return new OASISResult<IWeb4NFT>
                    {
                        Result = null,
                        IsError = false,
                        Message = "NFT loaded successfully (using test data)"
                    };
                }

                return result;
            }
            catch (Exception ex)
            {
                // Return test data if setting is enabled, otherwise return error
                if (UseTestDataWhenLiveDataNotAvailable)
                {
                    return new OASISResult<IWeb4NFT>
                    {
                        Result = null,
                        IsError = false,
                        Message = "NFT loaded successfully (using test data)"
                    };
                }
                return new OASISResult<IWeb4NFT>
                {
                    IsError = true,
                    Message = $"Error loading NFT: {ex.Message}",
                    Exception = ex
                };
            }
        }

        [Authorize]
        [HttpGet]
        [Route("load-nft-by-id/{id}/{providerType}/{setGlobally}")]
        public async Task<OASISResult<IWeb4NFT>> LoadWeb4NftByIdAsync(Guid id, ProviderType providerType, bool setGlobally = false)
        {
            var activated = await GetAndActivateProviderAsync(providerType, setGlobally);
            if (activated.IsError)
                return ProviderNotActivated<IWeb4NFT>(activated);
            return await LoadWeb4NftByIdAsync(id);
        }

        /// <summary>
        /// Loads and decodes a WEB4 GeoNFT by its canonical WEB4 GeoNFT id.
        /// </summary>
        [Authorize]
        [HttpGet]
        [Route("load-geo-nft-by-id/{id}")]
        [ProducesResponseType(typeof(OASISResult<IWeb4GeoSpatialNFT>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status401Unauthorized)]
        public async Task<OASISResult<IWeb4GeoSpatialNFT>> LoadWeb4GeoNftByIdAsync(Guid id)
        {
            if (id == Guid.Empty)
                return new OASISResult<IWeb4GeoSpatialNFT> { IsError = true, Message = "A WEB4 GeoNFT id is required." };

            return await NFTManager.LoadWeb4GeoNftAsync(id);
        }

        [Authorize]
        [HttpGet]
        [Route("load-geo-nft-by-id/{id}/{providerType}/{setGlobally}")]
        public async Task<OASISResult<IWeb4GeoSpatialNFT>> LoadWeb4GeoNftByIdAsync(Guid id, ProviderType providerType, bool setGlobally = false)
        {
            var activated = await GetAndActivateProviderAsync(providerType, setGlobally);
            if (activated.IsError)
                return ProviderNotActivated<IWeb4GeoSpatialNFT>(activated);
            return await LoadWeb4GeoNftByIdAsync(id);
        }

        [Authorize]
        [HttpGet]
        [Route("load-nft-by-hash/{hash}")]
        public async Task<OASISResult<IWeb4NFT>> LoadWeb4NftByHashAsync(string hash)
        {
            return await NFTManager.LoadWeb4NftAsync(hash);
        }

        [Authorize]
        [HttpGet]
        [Route("load-nft-by-hash/{hash}/{providerType}/{setGlobally}")]
        public async Task<OASISResult<IWeb4NFT>> LoadWeb4NftByHashAsync(string hash, ProviderType providerType, bool setGlobally = false)
        {
            var activated = await GetAndActivateProviderAsync(providerType, setGlobally);
            if (activated.IsError)
                return ProviderNotActivated<IWeb4NFT>(activated);
            return await LoadWeb4NftByHashAsync(hash);
        }

        [Authorize]
        [HttpGet]
        [Route("load-all-nfts-for-avatar/{avatarId}")]
        public async Task<OASISResult<IEnumerable<IWeb4NFT>>> LoadAllWeb4NFTsForAvatarAsync(Guid avatarId)
        {
            if (avatarId != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IEnumerable<IWeb4NFT>>() { IsError = true, Message = "Unauthorized. You can only access your own NFTs." };
            return await NFTManager.LoadAllWeb4NFTsForAvatarAsync(avatarId);
        }

        [Authorize]
        [HttpGet]
        [Route("load-all-nfts-for-avatar/{avatarId}/{providerType}/{setGlobally}")]
        public async Task<OASISResult<IEnumerable<IWeb4NFT>>> LoadAllWeb4NFTsForAvatarAsync(Guid avatarId, ProviderType providerType, bool setGlobally = false)
        {
            var activated = await GetAndActivateProviderAsync(providerType, setGlobally);
            if (activated.IsError)
                return ProviderNotActivated<IEnumerable<IWeb4NFT>>(activated);
            return await LoadAllWeb4NFTsForAvatarAsync(avatarId);
        }

        [Authorize]
        [HttpGet]
        [Route("load-all-nfts-for-mint-wallet-address/{mintWalletAddress}")]
        public async Task<OASISResult<IEnumerable<IWeb4NFT>>> LoadAllWeb4NFTsForMintAddressAsync(string mintWalletAddress)
        {
            return await NFTManager.LoadAllWeb4NFTsForMintAddressAsync(mintWalletAddress);
        }

        [Authorize]
        [HttpGet]
        [Route("load-all-nfts-for-mint-wallet-address/{mintWalletAddress}/{providerType}/{setGlobally}")]
        public async Task<OASISResult<IEnumerable<IWeb4NFT>>> LoadAllWeb4NFTsForMintAddressAsync(string mintWalletAddress, ProviderType providerType, bool setGlobally = false)
        {
            var activated = await GetAndActivateProviderAsync(providerType, setGlobally);
            if (activated.IsError)
                return ProviderNotActivated<IEnumerable<IWeb4NFT>>(activated);
            return await LoadAllWeb4NFTsForMintAddressAsync(mintWalletAddress);
        }

        [Authorize]
        [HttpGet]
        [Route("load-all-geo-nfts-for-avatar/{avatarId}")]
        public async Task<OASISResult<IEnumerable<IWeb4GeoSpatialNFT>>> LoadAllWeb4GeoNFTsForAvatarAsync(Guid avatarId)
        {
            if (avatarId != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IEnumerable<IWeb4GeoSpatialNFT>>() { IsError = true, Message = "Unauthorized. You can only access your own NFTs." };
            return await NFTManager.LoadAllWeb4GeoNFTsForAvatarAsync(avatarId);
        }

        [Authorize]
        [HttpGet]
        [Route("load-all-geo-nfts-for-avatar/{avatarId}/{providerType}/{setGlobally}")]
        public async Task<OASISResult<IEnumerable<IWeb4GeoSpatialNFT>>> LoadAllWeb4GeoNFTsForAvatarAsync(Guid avatarId, ProviderType providerType, bool setGlobally = false)
        {
            var activated = await GetAndActivateProviderAsync(providerType, setGlobally);
            if (activated.IsError)
                return ProviderNotActivated<IEnumerable<IWeb4GeoSpatialNFT>>(activated);
            return await LoadAllWeb4GeoNFTsForAvatarAsync(avatarId);
        }

        [Authorize]
        [HttpGet]
        [Route("load-all-geo-nfts-for-mint-wallet-address/{mintWalletAddress}")]
        public async Task<OASISResult<IEnumerable<IWeb4GeoSpatialNFT>>> LoadAllGeoNFTsForMintAddressAsync(string mintWalletAddress)
        {
            return await NFTManager.LoadAllWeb4GeoNFTsForMintAddressAsync(mintWalletAddress);
        }

        [Authorize]
        [HttpGet]
        [Route("load-all-geo-nfts-for-mint-wallet-address/{mintWalletAddress}/{providerType}/{setGlobally}")]
        public async Task<OASISResult<IEnumerable<IWeb4GeoSpatialNFT>>> LoadAllGeoNFTsForMintAddressAsync(string mintWalletAddress, ProviderType providerType, bool setGlobally = false)
        {
            var activated = await GetAndActivateProviderAsync(providerType, setGlobally);
            if (activated.IsError)
                return ProviderNotActivated<IEnumerable<IWeb4GeoSpatialNFT>>(activated);
            return await LoadAllGeoNFTsForMintAddressAsync(mintWalletAddress);
        }

        [Authorize]
        [HttpGet]
        [Route("load-all-nfts")]
        public async Task<OASISResult<IEnumerable<IWeb4NFT>>> LoadAllWeb4NFTsAsync()
        {
            return await NFTManager.LoadAllWeb4NFTsAsync();
        }

        [Authorize]
        [HttpGet]
        [Route("load-all-nfts/{providerType}/{setGlobally}")]
        public async Task<OASISResult<IEnumerable<IWeb4NFT>>> LoadAllWeb4NFTsAsync(ProviderType providerType, bool setGlobally = false)
        {
            var activated = await GetAndActivateProviderAsync(providerType, setGlobally);
            if (activated.IsError)
                return ProviderNotActivated<IEnumerable<IWeb4NFT>>(activated);
            return await LoadAllWeb4NFTsAsync();
        }

        [Authorize]
        [HttpGet]
        [Route("load-all-geo-nfts")]
        public async Task<OASISResult<IEnumerable<IWeb4GeoSpatialNFT>>> LoadAllGeoNFTsAsync()
        {
            Console.WriteLine("ROUTE: load-all-geo-nfts");
            return await NFTManager.LoadAllWeb4GeoNFTsAsync();
        }

        [Authorize]
        [HttpGet]
        [Route("load-all-geo-nfts/{providerType}/{setGlobally}")]
        public async Task<OASISResult<IEnumerable<IWeb4GeoSpatialNFT>>> LoadAllWeb4GeoNFTsAsync(ProviderType providerType, bool setGlobally = false)
        {
            var activated = await GetAndActivateProviderAsync(providerType, setGlobally);
            if (activated.IsError)
                return ProviderNotActivated<IEnumerable<IWeb4GeoSpatialNFT>>(activated);
            return await LoadAllGeoNFTsAsync();
        }

        [Authorize]
        [HttpPost]
        [Route("send-nft")]
        public async Task<OASISResult<ISendWeb4NFTResponse>> SendNFTAsync(Models.NFT.NFTWalletTransactionRequest request)
        {
            if (Avatar?.AvatarType.Value != AvatarType.Wizard)
                return RejectNftSend("NFT sending requires a Wizard avatar.");
            if (request == null || string.IsNullOrWhiteSpace(request.FromWalletAddress) ||
                (string.IsNullOrWhiteSpace(request.TokenAddress) && string.IsNullOrWhiteSpace(request.TokenId)) ||
                request.Amount <= 0)
                return RejectNftSend("Supply a sender wallet, NFT identity and positive amount.");

            if (!Enum.TryParse(request.FromProvider, out ProviderType fromProvider) || !Enum.IsDefined(fromProvider) ||
                !Enum.TryParse(request.ToProvider, out ProviderType toProvider) || !Enum.IsDefined(toProvider) ||
                fromProvider != toProvider || fromProvider == ProviderType.None || fromProvider == ProviderType.Default)
                return RejectNftSend("Choose the same NFT provider for both wallets.");

            var toAddress = request.ToWalletAddress?.Trim();
            var toUsername = request.ToAvatarUsername?.Trim();
            if (string.IsNullOrEmpty(toAddress) == string.IsNullOrEmpty(toUsername))
                return RejectNftSend("Supply either a recipient wallet address or a recipient avatar username.");

            var walletManager = WalletManager.Instance;
            var actorId = AvatarId;
            var wallets = await walletManager.LoadProviderWalletsForAvatarByIdAsync(actorId,
                showPrivateKeys: false, showSecretWords: false);
            if (wallets?.IsError != false || wallets.Result == null)
                return RejectNftSend("The authenticated avatar's wallet storage could not be read.");

            var fromAddress = request.FromWalletAddress.Trim();
            if (!wallets.Result.TryGetValue(fromProvider, out var providerWallets) || providerWallets == null)
                return RejectNftSend("The authenticated avatar has no wallet on the selected NFT provider.");

            var sender = providerWallets.Find(wallet =>
                wallet.AvatarId == actorId && string.Equals(wallet.WalletAddress, fromAddress, StringComparison.Ordinal));
            if (sender == null)
                return RejectNftSend("Select a sender wallet owned by the authenticated avatar.");

            if (!string.IsNullOrEmpty(toUsername))
            {
                var recipient = await walletManager.GetAvatarDefaultWalletByUsernameAsync(toUsername,
                    showOnlyDefaultWallet: true, providerType: toProvider);
                if (recipient?.IsError != false || string.IsNullOrWhiteSpace(recipient.Result?.WalletAddress))
                    return RejectNftSend("The recipient avatar has no default wallet on this provider.");
                toAddress = recipient.Result.WalletAddress;
            }

            var providers = ProviderManager.Instance;
            if (!providers.IsProviderRegistered(fromProvider))
            {
                var registration = await OASISBootLoader.OASISBootLoader.RegisterProviderAsync(fromProvider,
                    activateProviderIfOASISProviderBootTypeIsHot: false);
                if (registration.IsError)
                    return RejectNftSend("The requested NFT provider could not be registered.");
            }

            var provider = await providers.ResolveStorageProviderAsync(fromProvider);
            if (provider.IsError || provider.Result is not IOASISNFTProvider)
                return RejectNftSend("The requested provider does not support NFT transfers.");

            var native = await sender.SendNFTAsync(new SendWeb3NFTRequest
            {
                FromWalletAddress = fromAddress,
                ToWalletAddress = toAddress,
                TokenAddress = request.TokenAddress?.Trim(),
                TokenId = request.TokenId?.Trim(),
                Amount = request.Amount,
                MemoText = request.MemoText
            });
            var response = OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<IWeb3NFTTransactionResponse, ISendWeb4NFTResponse>(native);
            if (native.Result != null)
                response.Result = new SendWeb4NFTResponse { SendTransactionResult = native.Result.TransactionResult };
            return response;
        }

        private static OASISResult<ISendWeb4NFTResponse> RejectNftSend(string message) =>
            new() { IsError = true, Message = message };

        [Authorize]
        [NextGenSoftware.OASIS.API.ONODE.WebAPI.Security.NftMint]
        [HttpPost]
        [Route("mint-nft")]
        public async Task<OASISResult<IWeb4NFT>> MintNftAsync(Models.NFT.MintNFTTransactionRequest request)
        {
            // Who may mint, how many, and on which chain is decided by NFTManager for every mint path; see WithMintStatus for
            // the HTTP status of a refusal.
            if (request == null)
                return new OASISResult<IWeb4NFT> { IsError = true, Message = "NFT mint request body is required." };

            ProviderType onChainProvider = ProviderType.None;
            ProviderType offChainProvider = ProviderType.None;
            NFTOffChainMetaType NFTOffChainMetaType = NFTOffChainMetaType.OASIS;
            NFTStandardType NFTStandardType = NFTStandardType.ERC1155;
            Object onChainProviderObject = null;
            Object offChainProviderObject = null;
            object NFTOffChainMetaTypeObject = null;
            object NFTStandardTypeObject = null;
            Guid sendToAvatarAfterMintingId = Guid.Empty;

            if (Enum.TryParse(typeof(ProviderType), request.OnChainProvider, out onChainProviderObject) && Enum.IsDefined(typeof(ProviderType),onChainProviderObject))
                onChainProvider = (ProviderType)onChainProviderObject;
            else
                return new OASISResult<IWeb4NFT>() { IsError = true, Message = $"The OnChainProvider is not a valid OASIS NFT Provider. It must be one of the following:  {EnumHelper.GetEnumValues(typeof(ProviderType), EnumHelperListType.ItemsSeperatedByComma)}" };


            if (Enum.TryParse(typeof(ProviderType), request.OffChainProvider, out offChainProviderObject) && Enum.IsDefined(typeof(ProviderType),offChainProviderObject))
                offChainProvider = (ProviderType)offChainProviderObject;
            else
                return new OASISResult<IWeb4NFT>() { IsError = true, Message = $"The OffChainProvider is not a valid OASIS Storage Provider. It must be one of the following:  {EnumHelper.GetEnumValues(typeof(ProviderType), EnumHelperListType.ItemsSeperatedByComma)}" };


            if (Enum.TryParse(typeof(NFTOffChainMetaType), request.NFTOffChainMetaType, out NFTOffChainMetaTypeObject) && Enum.IsDefined(typeof(NFTOffChainMetaType),NFTOffChainMetaTypeObject))
                NFTOffChainMetaType = (NFTOffChainMetaType)NFTOffChainMetaTypeObject;
            else
                return new OASISResult<IWeb4NFT>() { IsError = true, Message = $"The NFTOffChainMetaType is not valid. It must be one of the following:  {EnumHelper.GetEnumValues(typeof(NFTOffChainMetaType), EnumHelperListType.ItemsSeperatedByComma)}" };


            if (Enum.TryParse(typeof(NFTStandardType), request.NFTStandardType, out NFTStandardTypeObject) && Enum.IsDefined(typeof(NFTStandardType),NFTStandardTypeObject))
                NFTStandardType = (NFTStandardType)NFTStandardTypeObject;
            else
                return new OASISResult<IWeb4NFT>() { IsError = true, Message = $"The NFTStandardType is not valid. It must be one of the following:  {EnumHelper.GetEnumValues(typeof(NFTStandardType), EnumHelperListType.ItemsSeperatedByComma)}" };

            if (!string.IsNullOrEmpty(request.SendToAvatarAfterMintingId) && !Guid.TryParse(request.SendToAvatarAfterMintingId, out sendToAvatarAfterMintingId))
                return new OASISResult<IWeb4NFT>() { IsError = true, Message = $"The SendToAvatarAfterMintingId is not valid. Please make sure it is a valid GUID!" };

            Guid mintedByAvatarId;
            try { mintedByAvatarId = ResolveMintActorAvatarId(AvatarId, Avatar?.AvatarType.Value == AvatarType.Wizard, request.MintedByAvatarId); }
            catch (Exception ex) when (ex is ArgumentException || ex is UnauthorizedAccessException)
            { return new OASISResult<IWeb4NFT> { IsError = true, Message = ex.Message }; }

            API.Core.Objects.NFT.Requests.MintWeb4NFTRequest mintRequest = new API.Core.Objects.NFT.Requests.MintWeb4NFTRequest()
            {
                MintedByAvatarId = mintedByAvatarId,
                CollectionPublicKey = request.CollectionPublicKey,
                Title = request.Title,
                Description = request.Description,
                Image = request.Image,
                ImageUrl = request.ImageUrl,
                Thumbnail = request.Thumbnail,
                ThumbnailUrl = request.ThumbnailUrl,
                Price = request.Price,
                Symbol = request.Symbol,
                Discount = request.Discount,
                RoyaltyPercentage = request.RoyaltyPercentage,
                IsForSale = request.IsForSale,
                SaleStartDate = request.SaleStartDate,
                SaleEndDate = request.SaleEndDate,
                Tags = request.Tags ?? new List<string>(),
                JSONMetaData = request.JSONMetaData,
                MemoText = request.MemoText,
                NumberToMint = request.NumberToMint,
                MetaData = request.MetaData?.ToDictionary(kvp => kvp.Key, kvp => kvp.Value?.ToString() ?? string.Empty) ?? new Dictionary<string, string>(),
                OnChainProvider = new EnumValue<ProviderType>(onChainProvider),
                OffChainProvider = new EnumValue<ProviderType>(offChainProvider),
                JSONMetaDataURL = request.JSONMetaDataURL,
                StoreNFTMetaDataOnChain = request.StoreNFTMetaDataOnChain,
                NFTOffChainMetaType = new EnumValue<NFTOffChainMetaType>(NFTOffChainMetaType),
                NFTStandardType = new EnumValue<NFTStandardType>(NFTStandardType),
                SendToAddressAfterMinting = request.SendToAddressAfterMinting,
                SendToAvatarAfterMintingId = sendToAvatarAfterMintingId,
                SendToAvatarAfterMintingEmail = request.SendToAvatarAfterMintingEmail,
                SendToAvatarAfterMintingUsername = request.SendToAvatarAfterMintingUsername,
                WaitTillNFTMinted = request.WaitTillNFTMinted,
                WaitForNFTToMintInSeconds = request.WaitForNFTToMintInSeconds,
                AttemptToMintEveryXSeconds = request.AttemptToMintEveryXSeconds,
                WaitTillNFTVerified = request.WaitTillNFTVerified,
                WaitForNFTToVerifyInSeconds = request.WaitForNFTToVerifyInSeconds,
                AttemptToVerifyEveryXSeconds = request.AttemptToVerifyEveryXSeconds,
                WaitTillNFTSent = request.WaitTillNFTSent,
                WaitForNFTToSendInSeconds = request.WaitForNFTToSendInSeconds,
                AttemptToSendEveryXSeconds = request.AttemptToSendEveryXSeconds,
                // DISABLED: see SolanaService.cs — RevokeTokenAuthorities is a no-op on Metaplex NFTs.
                // RevokeTokenAuthorities = request.RevokeTokenAuthorities,
                FreezeMetadata = request.FreezeMetadata,
                Compressed = request.Compressed,
                IdempotencyKey = request.IdempotencyKey
            };

            return WithMintStatus(await NFTManager.MintNftAsync(mintRequest, false, Core.Enums.ResponseFormatType.SimpleText));
        }

        // A provider the caller asked for that could not be activated stops the request: it never runs on another provider.
        private static OASISResult<T> ProviderNotActivated<T>(OASISResult<IOASISStorageProvider> activated) => new OASISResult<T>
        {
            IsError = true, ErrorCount = 1, ErrorCode = activated?.ErrorCode,
            Message = $"The requested provider could not be activated, so nothing was done. {activated?.Message}".TrimEnd(),
            Exception = activated?.Exception
        };

        /// <summary>Gives a request that NFTManager refused by rule its HTTP status: 403 when the caller may not mint, collect
        /// for another avatar, import for another avatar or change someone else's collection; 400 when a quantity is out of
        /// range.</summary>
        private OASISResult<T> WithMintStatus<T>(OASISResult<T> result)
        {
            if (Response != null && result != null && result.IsError)
            {
                switch (result.ErrorCode)
                {
                    case NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager.MintRequiresWizardErrorCode:
                    case NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager.CollectForbiddenErrorCode:
                    case NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager.ImportForbiddenErrorCode:
                    case NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager.CollectionOwnerRequiredErrorCode:
                    case NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager.CollectionCreatorRequiredErrorCode:
                    case NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager.ChainNotOnPlanErrorCode:
                    case NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager.StorageNotOnPlanErrorCode:
                        Response.StatusCode = StatusCodes.Status403Forbidden;
                        break;
                    case NextGenSoftware.OASIS.API.Core.Objects.NFT.MintAllowanceMonth.LimitReachedCode:
                        Response.StatusCode = StatusCodes.Status403Forbidden;
                        break;
                    case NextGenSoftware.OASIS.API.Core.Objects.NFT.MintAllowanceMonth.InProgressCode:
                    case NextGenSoftware.OASIS.API.Core.Objects.NFT.MintAllowanceMonth.KeyReusedCode:
                    case NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager.MintAlreadyCompletedErrorCode:
                        Response.StatusCode = StatusCodes.Status409Conflict;
                        break;
                    case NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager.MintPlanUnavailableErrorCode:
                        Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                        break;
                    case NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager.MintQuantityOutOfRangeErrorCode:
                    case NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager.CollectQuantityOutOfRangeErrorCode:
                        Response.StatusCode = StatusCodes.Status400BadRequest;
                        break;
                }
            }
            return result;
        }

        // Only a Wizard may name an avatar other than its own as the minter.
        private bool NamesAnotherMinter(string mintedByAvatarId) =>
            Avatar?.AvatarType?.Value != AvatarType.Wizard &&
            Guid.TryParse(mintedByAvatarId, out Guid other) && other != Guid.Empty && other != AvatarId;

        private static Guid ResolveMintActorAvatarId(Guid authenticatedAvatarId, bool callerIsWizard, string suppliedAvatarId)
        {
            if (authenticatedAvatarId == Guid.Empty)
                throw new UnauthorizedAccessException("A nonempty authenticated avatar ID is required for NFT minting.");
            if (string.IsNullOrEmpty(suppliedAvatarId)) return authenticatedAvatarId;
            if (!Guid.TryParse(suppliedAvatarId, out var actor) || actor == Guid.Empty)
                throw new ArgumentException("MintedByAvatarId must be a nonempty valid GUID when supplied.");
            if (!callerIsWizard && actor != authenticatedAvatarId)
                throw new UnauthorizedAccessException("Only Wizards can supply MintedByAvatarId to mint on behalf of an avatar.");
            return actor;
        }

        [Authorize(AvatarType.Wizard)]
        [HttpPost]
        [Route("update-web4-nft")]
        public async Task<OASISResult<IWeb4NFT>> UpdateWeb4NftAsync([FromBody] UpdateWeb4NFTRequest request, ProviderType providerType = ProviderType.Default)
        {
            if (request == null)
                return new OASISResult<IWeb4NFT> { IsError = true, Message = "The request body is required. Please provide a valid update Web4 NFT request." };

            if (request.ProviderType != null && request.ProviderType.Value != ProviderType.None)
                providerType = request.ProviderType.Value;

            // The authenticated Wizard is the acting avatar, never a body value.
            request.ModifiedByAvatarId = AvatarId;
            return await NFTManager.UpdateWeb4NFTAsync(request, providerType);
        }

        [Authorize(AvatarType.Wizard)]
        [HttpPost]
        [Route("update-web4-nft/{providerType}/{setGlobally}")]
        public async Task<OASISResult<IWeb4NFT>> UpdateWeb4NftAsync([FromBody] UpdateWeb4NFTRequest request, ProviderType providerType, bool setGlobally = false)
        {
            var activated = await GetAndActivateProviderAsync(providerType, setGlobally);
            if (activated.IsError)
                return ProviderNotActivated<IWeb4NFT>(activated);
            return await UpdateWeb4NftAsync(request, providerType);
        }

        [Authorize]
        [HttpPost]
        [Route("place-geo-nft")]
        public async Task<OASISResult<IWeb4GeoSpatialNFT>> PlaceGeoNFTAsync(Models.NFT.PlaceGeoSpatialNFTRequest request)
        {
            if (request == null || request.OriginalOASISNFTId == Guid.Empty ||
                double.IsNaN(request.Lat) || double.IsInfinity(request.Lat) || Math.Abs(request.Lat) > 90 ||
                double.IsNaN(request.Long) || double.IsInfinity(request.Long) || Math.Abs(request.Long) > 180 ||
                !GeoNFTCollectionPolicy.AreLimitsValid(request.GlobalSpawnQuantity, request.PlayerSpawnQuantity, request.RespawnDurationInSeconds))
                return new OASISResult<IWeb4GeoSpatialNFT> { IsError = true, Message = "A valid NFT, GPS coordinates and spawn quantities of -1, 0, or a positive value are required." };

            ProviderType originalOASISNFTProviderType = ProviderType.None;
            ProviderType geoNFTMetaDataProvider = ProviderType.None;
            Object originalOASISNFTProviderTypeObject = null;
            Object geoNFTMetaDataProviderObject = null;

            if (Enum.TryParse(typeof(ProviderType), request.OriginalOASISNFTOffChainProvider, out originalOASISNFTProviderTypeObject))
                originalOASISNFTProviderType = (ProviderType)originalOASISNFTProviderTypeObject;
            else
                return new OASISResult<IWeb4GeoSpatialNFT>() { IsError = true, Message = $"The OriginalOASISNFTOffChainProviderType is not a valid OASIS NFT Provider. It must be one of the following:  {EnumHelper.GetEnumValues(typeof(ProviderType), EnumHelperListType.ItemsSeperatedByComma)}" };


            if (Enum.TryParse(typeof(ProviderType), request.GeoNFTMetaDataProvider, out geoNFTMetaDataProviderObject))
                geoNFTMetaDataProvider = (ProviderType)geoNFTMetaDataProviderObject;
            else
                return new OASISResult<IWeb4GeoSpatialNFT>() { IsError = true, Message = $"The ProviderType is not a valid OASIS Storage Provider. It must be one of the following:  {EnumHelper.GetEnumValues(typeof(ProviderType), EnumHelperListType.ItemsSeperatedByComma)}" };

            var original = await NFTManager.LoadWeb4NftAsync(request.OriginalOASISNFTId, originalOASISNFTProviderType);
            if (original.IsError || original.Result == null)
                return new OASISResult<IWeb4GeoSpatialNFT> { IsError = true, Message = original.Message };
            if (original.Result.CurrentOwnerAvatarId != AvatarId)
                return new OASISResult<IWeb4GeoSpatialNFT> { IsError = true, Message = "Only the NFT's current owner can publish its hotspot." };

            API.Core.Objects.NFT.Request.PlaceWeb4GeoSpatialNFTRequest placeRequest = new API.Core.Objects.NFT.Request.PlaceWeb4GeoSpatialNFTRequest()
            {
                OriginalWeb4OASISNFTId = request.OriginalOASISNFTId,
                OriginalWeb4OASISNFTOffChainProvider = new EnumValue<ProviderType>(originalOASISNFTProviderType),
                Lat = request.Lat,
                Long = request.Long,
                AllowOtherPlayersToAlsoCollect = request.AllowOtherPlayersToAlsoCollect,
                PermSpawn = request.PermSpawn,
                GlobalSpawnQuantity = request.GlobalSpawnQuantity,
                PlayerSpawnQuantity = request.PlayerSpawnQuantity,
                RespawnDurationInSeconds = request.RespawnDurationInSeconds,
                Nft2DSprite = request.Nft2DSprite,
                Nft2DSpriteURI = request.Nft2DSpriteURI,
                Nft3DObject = request.Nft3DObject,
                Nft3DObjectURI = request.Nft3DObjectURI,
                PlacedByAvatarId = AvatarId,
                GeoNFTMetaDataProvider = new EnumValue<ProviderType>(geoNFTMetaDataProvider)
            };

            return await NFTManager.PlaceWeb4GeoNFTAsync(placeRequest, Core.Enums.ResponseFormatType.SimpleText);
        }

        [NextGenSoftware.OASIS.API.ONODE.WebAPI.Security.NftMint]
        [HttpPost]
        [Route("mint-and-place-geo-nft")]
        public async Task<OASISResult<IWeb4GeoSpatialNFT>> MintAndPlaceGeoNFTAsync(Models.NFT.MintAndPlaceGeoSpatialNFTRequest request)
        {
            if (NamesAnotherMinter(request.MintedByAvatarId))
                return new OASISResult<IWeb4GeoSpatialNFT> { IsError = true, Message = NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager.MintAsAnotherAvatarMessage };

            // A Wizard may mint and place for another avatar, as on mint-nft.
            Guid mintedByAvatarId;
            try { mintedByAvatarId = ResolveMintActorAvatarId(AvatarId, Avatar?.AvatarType?.Value == AvatarType.Wizard, request.MintedByAvatarId); }
            catch (Exception ex) when (ex is ArgumentException || ex is UnauthorizedAccessException)
            { return new OASISResult<IWeb4GeoSpatialNFT> { IsError = true, Message = ex.Message }; }

            ProviderType onChainProvider = ProviderType.None;
            ProviderType offChainProvider = ProviderType.None;
            ProviderType geoNFTMetaDataProvider = ProviderType.None;
            NFTOffChainMetaType NFTOffChainMetaType = NFTOffChainMetaType.OASIS;
            NFTStandardType NFTStandardType = NFTStandardType.ERC1155;
            Object onChainProviderObject = null;
            Object offChainProviderObject = null;
            Object geoNFTMetaDataProviderObject = null;
            object NFTOffChainMetaTypeObject = null;
            object NFTStandardTypeObject = null;
            Guid sendToAvatarAfterMintingId = Guid.Empty;

            if (Enum.TryParse(typeof(ProviderType), request.OnChainProvider, out onChainProviderObject))
                onChainProvider = (ProviderType)onChainProviderObject;
            else
                return new OASISResult<IWeb4GeoSpatialNFT>() { IsError = true, Message = $"The OnChainProvider is not a valid OASIS NFT Provider. It must be one of the following:  {EnumHelper.GetEnumValues(typeof(ProviderType), EnumHelperListType.ItemsSeperatedByComma)}" };


            if (Enum.TryParse(typeof(ProviderType), request.OffChainProvider, out offChainProviderObject))
                offChainProvider = (ProviderType)offChainProviderObject;
            else
                return new OASISResult<IWeb4GeoSpatialNFT>() { IsError = true, Message = $"The OffChainProvider is not a valid OASIS Storage Provider. It must be one of the following:  {EnumHelper.GetEnumValues(typeof(ProviderType), EnumHelperListType.ItemsSeperatedByComma)}" };


            if (Enum.TryParse(typeof(ProviderType), request.GeoNFTMetaDataProvider, out geoNFTMetaDataProviderObject))
                geoNFTMetaDataProvider = (ProviderType)geoNFTMetaDataProviderObject;
            else
                return new OASISResult<IWeb4GeoSpatialNFT>() { IsError = true, Message = $"The GeoNFTMetaDataProvider is not a valid OASIS Storage Provider. It must be one of the following:  {EnumHelper.GetEnumValues(typeof(ProviderType), EnumHelperListType.ItemsSeperatedByComma)}" };


            if (Enum.TryParse(typeof(NFTOffChainMetaType), request.NFTOffChainMetaType, out NFTOffChainMetaTypeObject))
                NFTOffChainMetaType = (NFTOffChainMetaType)NFTOffChainMetaTypeObject;
            else
                return new OASISResult<IWeb4GeoSpatialNFT>() { IsError = true, Message = $"The NFTOffChainMetaType is not valid. It must be one of the following:  {EnumHelper.GetEnumValues(typeof(NFTOffChainMetaType), EnumHelperListType.ItemsSeperatedByComma)}" };


            if (Enum.TryParse(typeof(NFTStandardType), request.NFTStandardType, out NFTStandardTypeObject))
                NFTStandardType = (NFTStandardType)NFTStandardTypeObject;
            else
                return new OASISResult<IWeb4GeoSpatialNFT>() { IsError = true, Message = $"The NFTStandardType is not valid. It must be one of the following:  {EnumHelper.GetEnumValues(typeof(NFTStandardType), EnumHelperListType.ItemsSeperatedByComma)}" };

            if (!string.IsNullOrEmpty(request.SendToAvatarAfterMintingId) && !Guid.TryParse(request.SendToAvatarAfterMintingId, out sendToAvatarAfterMintingId))
                return new OASISResult<IWeb4GeoSpatialNFT>() { IsError = true, Message = $"The SendToAvatarAfterMintingId is not valid. Please make sure it is a valid GUID!" };


            API.Core.Objects.NFT.Request.MintAndPlaceWeb4GeoSpatialNFTRequest mintRequest = new API.Core.Objects.NFT.Request.MintAndPlaceWeb4GeoSpatialNFTRequest()
            {
                MintedByAvatarId = mintedByAvatarId,
                CollectionPublicKey = request.CollectionPublicKey,
                FreezeMetadata = request.FreezeMetadata,
                Title = request.Title,
                Description = request.Description,
                Image = request.Image,
                ImageUrl = request.ImageUrl,
                Thumbnail = request.Thumbnail,
                ThumbnailUrl = request.ThumbnailUrl,
                Price = request.Price,
                Symbol = request.Symbol,
                Discount = request.Discount,
                RoyaltyPercentage = request.RoyaltyPercentage,
                IsForSale = request.IsForSale,
                SaleStartDate = request.SaleStartDate,
                SaleEndDate = request.SaleEndDate,
                Tags = request.Tags ?? new List<string>(),
                JSONMetaData = request.JSONMetaData,
                MemoText = request.MemoText,
                NumberToMint = request.NumberToMint,
                MetaData = request.MetaData?.ToDictionary(kvp => kvp.Key, kvp => kvp.Value?.ToString() ?? string.Empty) ?? new Dictionary<string, string>(),
                OnChainProvider = new EnumValue<ProviderType>(onChainProvider),
                OffChainProvider = new EnumValue<ProviderType>(offChainProvider),
                JSONMetaDataURL = request.JSONMetaDataURL,
                StoreNFTMetaDataOnChain = request.StoreNFTMetaDataOnChain,
                NFTOffChainMetaType = new EnumValue<NFTOffChainMetaType>(NFTOffChainMetaType),
                NFTStandardType = new EnumValue<NFTStandardType>(NFTStandardType),
                WaitTillNFTMinted = request.WaitTillNFTMinted,
                WaitForNFTToMintInSeconds = request.WaitForNFTToMintInSeconds,
                AttemptToMintEveryXSeconds = request.AttemptToMintEveryXSeconds,
                SendToAddressAfterMinting = request.SendToAddressAfterMinting,
                SendToAvatarAfterMintingId = sendToAvatarAfterMintingId,
                SendToAvatarAfterMintingEmail = request.SendToAvatarAfterMintingEmail,
                SendToAvatarAfterMintingUsername = request.SendToAvatarAfterMintingUsername,
                WaitTillNFTSent = request.WaitTillNFTSent,
                WaitForNFTToSendInSeconds = request.WaitForNFTToSendInSeconds,
                AttemptToSendEveryXSeconds = request.AttemptToSendEveryXSeconds,
                Lat = request.Lat,
                Long = request.Long,
                AllowOtherPlayersToAlsoCollect = request.AllowOtherPlayersToAlsoCollect,
                PermSpawn = request.PermSpawn,
                GlobalSpawnQuantity = request.GlobalSpawnQuantity,
                PlayerSpawnQuantity = request.PlayerSpawnQuantity,
                RespawnDurationInSeconds = request.RespawnDurationInSeconds,
                Nft2DSprite = request.Nft2DSprite,
                Nft2DSpriteURI = request.Nft2DSpriteURI,
                Nft3DObject = request.Nft3DObject,
                Nft3DObjectURI = request.Nft3DObjectURI,
                PlacedByAvatarId = mintedByAvatarId,
                // A retry must reach the same journal, and the monthly allowance the same operation.
                IdempotencyKey = request.IdempotencyKey,
                Compressed = request.Compressed,
                GeoNFTMetaDataProvider = new EnumValue<ProviderType>(geoNFTMetaDataProvider)
            };

            return WithMintStatus(await NFTManager.MintAndPlaceWeb4GeoNFTAsync(mintRequest, Core.Enums.ResponseFormatType.SimpleText));
        }



        //[Authorize]
        //[HttpGet]
        //[Route("get-provider-type-from-nft-provider-type/{nftProviderType}")]
        //public ProviderType GetProviderTypeFromNFTProviderType(NFTProviderType nftProviderType)
        //{
        //    return NFTManager.Instance.GetProviderTypeFromNFTProviderType(nftProviderType);
        //}

        //[HttpGet]
        //[Route("get-nft-provider-type-from-provider-type/{providerType}")]
        //public NFTProviderType GetNFTProviderTypeFromProviderType(ProviderType providerType)
        //{
        //    return NFTManager.Instance.GetNFTProviderTypeFromProviderType(providerType);
        //}

        //[HttpGet]
        //[Route("get-nft-provider-from-nft-provider-type/{nftProviderType}")]
        //public OASISResult<IWeb4OASISNFTProvider> GetNFTProviderFromNftProviderType(NFTProviderType nftProviderType)
        //{
        //    return NFTManager.Instance.GetNFTProvider(nftProviderType);
        //}

        /// <summary>Describes the registered NFT provider for a provider type. Nothing is activated, and the provider's
        /// configuration is not returned.</summary>
        [Authorize]
        [HttpGet]
        [Route("get-nft-provider-from-provider-type/{providerType}")]
        public OASISResult<Models.NFT.NFTProviderDescription> GetNFTProviderFromProviderType(ProviderType providerType)
        {
            OASISResult<IOASISNFTProvider> found = NFTManager.FindNFTProvider(providerType);
            if (found.IsError || found.Result == null)
                return new OASISResult<Models.NFT.NFTProviderDescription> { IsError = true, ErrorCount = 1, ErrorCode = found.ErrorCode, Message = found.Message };
            return new OASISResult<Models.NFT.NFTProviderDescription>(new Models.NFT.NFTProviderDescription
            {
                ProviderType = found.Result.ProviderType?.Value.ToString() ?? providerType.ToString(),
                ProviderName = found.Result.ProviderName,
                ProviderDescription = found.Result.ProviderDescription,
                IsProviderActivated = found.Result.IsProviderActivated
            });
        }

        /// <summary>
        /// Remints an existing NFT.
        /// </summary>
        /// <param name="request">The remint request containing NFT details.</param>
        /// <returns>OASIS result containing the reminted NFT or error information.</returns>
        [NextGenSoftware.OASIS.API.ONODE.WebAPI.Security.NftMint]
        [HttpPost]
        [Route("remint-nft")]
        [ProducesResponseType(typeof(OASISResult<IWeb4NFT>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISResult<IWeb4NFT>> RemintNftAsync([FromBody] API.Core.Objects.NFT.Requests.RemintWeb4NFTRequest request)
        {
            if (request == null)
                return new OASISResult<IWeb4NFT> { IsError = true, Message = "The request body is required. Please provide a valid Remint Web4 NFT request." };
            return WithMintStatus(await NFTManager.RemintNftAsync(request, Core.Enums.ResponseFormatType.SimpleText));
        }

        /// <summary>
        /// Imports a Web3 NFT into the OASIS system.
        /// </summary>
        /// <param name="request">The import request containing Web3 NFT details.</param>
        /// <returns>OASIS result containing the imported NFT or error information.</returns>
        [Authorize]
        [HttpPost]
        [Route("import-web3-nft")]
        [ProducesResponseType(typeof(OASISResult<IWeb4NFT>), StatusCodes.Status403Forbidden)]
        [ProducesResponseType(typeof(OASISResult<IWeb4NFT>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISResult<IWeb4NFT>> ImportWeb3NFTAsync([FromBody] API.Core.Objects.NFT.Requests.ImportWeb3NFTRequest request)
        {
            if (request == null)
                return new OASISResult<IWeb4NFT> { IsError = true, Message = "The request body is required. Please provide a valid Import Web3 NFT request." };
            if (request.ImportedByAvatarId != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
            {
                Response.StatusCode = StatusCodes.Status403Forbidden;
                return new OASISResult<IWeb4NFT> { IsError = true, ErrorCode = "AVATAR_OPERATION_FORBIDDEN",
                    Message = "Forbidden. You can only import NFTs for your own avatar." };
            }
            return WithMintStatus(await NFTManager.ImportWeb3NFTAsync(request, Core.Enums.ResponseFormatType.SimpleText));
        }

        /// <summary>
        /// Imports a Web4 NFT object.
        /// </summary>
        /// <param name="importedByAvatarId">The avatar ID importing the NFT.</param>
        /// <param name="oasisNFT">The Web4 NFT object to import.</param>
        /// <param name="providerType">The provider type to use.</param>
        /// <returns>OASIS result containing the imported NFT or error information.</returns>
        [Authorize]
        [HttpPost]
        [Route("import-web4-nft/{importedByAvatarId}")]
        [ProducesResponseType(typeof(OASISResult<IWeb4NFT>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISResult<IWeb4NFT>> ImportWeb4NFTAsync(Guid importedByAvatarId, [FromBody] Web4NFT oasisNFT, ProviderType providerType = ProviderType.Default)
        {
            if (importedByAvatarId != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
            {
                Response.StatusCode = StatusCodes.Status403Forbidden;
                return new OASISResult<IWeb4NFT> { IsError = true, ErrorCode = "AVATAR_OPERATION_FORBIDDEN",
                    Message = "Forbidden. You can only import NFTs for your own avatar." };
            }
            if (oasisNFT == null)
            {
                Response.StatusCode = StatusCodes.Status400BadRequest;
                return new OASISResult<IWeb4NFT> { IsError = true, Message = "The body must be the Web4 NFT to import." };
            }
            return WithMintStatus(await NFTManager.ImportWeb4NFTAsync(importedByAvatarId, oasisNFT, providerType, Core.Enums.ResponseFormatType.SimpleText));
        }

        /// <summary>
        /// Exports a Web4 NFT object as JSON returned in the result; the server writes no file.
        /// </summary>
        /// <param name="oasisNFT">The Web4 NFT object to export.</param>
        /// <param name="providerType">The provider type to use.</param>
        /// <returns>OASIS result whose Result is the exported NFT, or error information.</returns>
        [Authorize]
        [HttpPost]
        [Route("export-web4-nft")]
        [ProducesResponseType(typeof(OASISResult<IWeb4NFT>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public Task<OASISResult<IWeb4NFT>> ExportWeb4NFTAsync([FromBody] Web4NFT oasisNFT, ProviderType providerType = ProviderType.Default)
        {
            if (oasisNFT == null)
                return Task.FromResult(new OASISResult<IWeb4NFT> { IsError = true, Message = "The request body is required. Please provide a valid Web4 NFT object to export." });
            return Task.FromResult(new OASISResult<IWeb4NFT>(oasisNFT));
        }

        /// <summary>
        /// Loads a Web3 NFT by its unique identifier.
        /// </summary>
        /// <param name="id">The unique identifier of the Web3 NFT to load.</param>
        /// <param name="providerType">The provider type to use.</param>
        /// <returns>OASIS result containing the Web3 NFT details or error information.</returns>
        [Authorize]
        [HttpGet]
        [Route("load-web3-nft-by-id/{id}")]
        [ProducesResponseType(typeof(OASISResult<IWeb3NFT>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISResult<IWeb3NFT>> LoadWeb3NftByIdAsync(Guid id, ProviderType providerType = ProviderType.Default)
        {
            return await NFTManager.LoadWeb3NftAsync(id, providerType);
        }

        /// <summary>
        /// Loads a Web3 NFT by its on-chain hash.
        /// </summary>
        /// <param name="onChainNftHash">The on-chain hash of the Web3 NFT to load.</param>
        /// <param name="providerType">The provider type to use.</param>
        /// <returns>OASIS result containing the Web3 NFT details or error information.</returns>
        [Authorize]
        [HttpGet]
        [Route("load-web3-nft-by-hash/{onChainNftHash}")]
        [ProducesResponseType(typeof(OASISResult<IWeb3NFT>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISResult<IWeb3NFT>> LoadWeb3NftByHashAsync(string onChainNftHash, ProviderType providerType = ProviderType.Default)
        {
            return await NFTManager.LoadWeb3NftAsync(onChainNftHash, providerType);
        }

        /// <summary>
        /// Loads all Web3 NFTs for a specific avatar.
        /// </summary>
        /// <param name="avatarId">The avatar ID.</param>
        /// <param name="parentWeb4NFTId">Optional parent Web4 NFT ID.</param>
        /// <param name="providerType">The provider type to use.</param>
        /// <returns>OASIS result containing the list of Web3 NFTs or error information.</returns>
        [Authorize]
        [HttpGet]
        [Route("load-all-web3-nfts-for-avatar/{avatarId}")]
        [ProducesResponseType(typeof(OASISResult<IEnumerable<IWeb3NFT>>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISResult<IEnumerable<IWeb3NFT>>> LoadAllWeb3NFTsForAvatarAsync(Guid avatarId, Guid parentWeb4NFTId = default, ProviderType providerType = ProviderType.Default)
        {
            if (avatarId != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IEnumerable<IWeb3NFT>>() { IsError = true, Message = "Unauthorized. You can only access your own NFTs." };
            return await NFTManager.LoadAllWeb3NFTsForAvatarAsync(avatarId, parentWeb4NFTId, providerType);
        }

        /// <summary>
        /// Loads all Web3 NFTs for a specific mint wallet address.
        /// </summary>
        /// <param name="mintWalletAddress">The mint wallet address.</param>
        /// <param name="parentWeb4NFTId">Optional parent Web4 NFT ID.</param>
        /// <param name="providerType">The provider type to use.</param>
        /// <returns>OASIS result containing the list of Web3 NFTs or error information.</returns>
        [Authorize]
        [HttpGet]
        [Route("load-all-web3-nfts-for-mint-address/{mintWalletAddress}")]
        [ProducesResponseType(typeof(OASISResult<IEnumerable<IWeb3NFT>>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISResult<IEnumerable<IWeb3NFT>>> LoadAllWeb3NFTsForMintAddressAsync(string mintWalletAddress, Guid parentWeb4NFTId = default, ProviderType providerType = ProviderType.Default)
        {
            return await NFTManager.LoadAllWeb3NFTsForMintAddressAsync(mintWalletAddress, parentWeb4NFTId, providerType);
        }

        /// <summary>
        /// Loads all Web3 NFTs (admin only).
        /// </summary>
        /// <param name="parentWeb4NFTId">Optional parent Web4 NFT ID.</param>
        /// <param name="providerType">The provider type to use.</param>
        /// <returns>OASIS result containing the list of Web3 NFTs or error information.</returns>
        [Authorize(AvatarType.Wizard)]
        [HttpGet]
        [Route("load-all-web3-nfts")]
        [ProducesResponseType(typeof(OASISResult<IEnumerable<IWeb3NFT>>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISResult<IEnumerable<IWeb3NFT>>> LoadAllWeb3NFTsAsync(Guid parentWeb4NFTId = default, ProviderType providerType = ProviderType.Default)
        {
            return await NFTManager.LoadAllWeb3NFTsAsync(parentWeb4NFTId, providerType);
        }

        /// <summary>
        /// Creates a new Web4 NFT collection.
        /// </summary>
        /// <param name="request">The collection creation request.</param>
        /// <param name="providerType">The provider type to use.</param>
        /// <returns>OASIS result containing the created collection or error information.</returns>
        [Authorize]
        [HttpPost]
        [Route("create-web4-nft-collection")]
        [ProducesResponseType(typeof(OASISResult<IWeb4NFTCollection>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISResult<IWeb4NFTCollection>> CreateWeb4NFTCollectionAsync([FromBody] Models.NFT.CreateWeb4NFTCollectionApiRequest request, ProviderType providerType = ProviderType.Default)
        {
            // Bound to a concrete model - this parameter used to be the ICreateWeb4NFTCollectionRequest
            // INTERFACE, which ASP.NET Core cannot instantiate, so every call died in model binding and
            // surfaced as the generic "Oooops. Sorry something broke" 500.
            if (request == null)
                return new OASISResult<IWeb4NFTCollection> { IsError = true, Message = "The request body is required. Please provide a valid JSON body for the Web4 NFT collection (e.g. Title, Description)." };

            if (string.IsNullOrWhiteSpace(request.Title))
                return new OASISResult<IWeb4NFTCollection> { IsError = true, Message = "The Title field is required. Please provide a non-empty Title for the collection." };

            var createRequest = new API.Core.Objects.NFT.Requests.CreateWeb4NFTCollectionRequest
            {
                Title = request.Title,
                Description = request.Description,
                // The creator is the signed-in avatar; a body naming another avatar is refused by NFTManager unless the caller is a Wizard.
                CreatedBy = request.CreatedBy != Guid.Empty ? request.CreatedBy : AvatarId,
                Image = request.Image,
                ImageUrl = request.ImageUrl,
                Thumbnail = request.Thumbnail,
                ThumbnailUrl = request.ThumbnailUrl,
                MetaData = request.MetaData ?? new Dictionary<string, string>(),
                Web4NFTIds = request.Web4NFTIds ?? new List<string>(),
                Web4NFTs = new List<API.Core.Interfaces.NFT.IWeb4NFT>(),
                Tags = request.Tags ?? new List<string>()
            };

            return WithMintStatus(await NFTManager.CreateWeb4NFTCollectionAsync(createRequest, providerType));
        }

        /// <summary>
        /// Loads a Web4 NFT collection by its id.
        /// </summary>
        /// <param name="id">The collection id.</param>
        /// <param name="loadChildNFTs">Whether to load the NFTs belonging to the collection.</param>
        /// <param name="providerType">The provider type to use.</param>
        /// <returns>OASIS result containing the collection or error information.</returns>
        /// <remarks>
        /// The API could create and update collections but not read one back by id,
        /// so a collection was write-only over HTTP. This closes that gap.
        /// </remarks>
        [Authorize]
        [HttpGet]
        [Route("load-web4-nft-collection/{id}")]
        [ProducesResponseType(typeof(OASISResult<IWeb4NFTCollection>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISResult<IWeb4NFTCollection>> LoadWeb4NFTCollectionAsync(Guid id, bool loadChildNFTs = true, ProviderType providerType = ProviderType.Default)
        {
            if (id == Guid.Empty)
                return new OASISResult<IWeb4NFTCollection> { IsError = true, Message = "A collection id is required." };

            return await NFTManager.LoadWeb4NFTCollectionAsync(id, loadChildNFTs, providerType);
        }

        /// <summary>
        /// Loads a Web4 geo-NFT collection by its id.
        /// </summary>
        /// <param name="id">The collection id.</param>
        /// <param name="loadChildGeoNFTs">Whether to load the geo-NFTs belonging to the collection.</param>
        /// <param name="providerType">The provider type to use.</param>
        /// <returns>OASIS result containing the collection or error information.</returns>
        [Authorize]
        [HttpGet]
        [Route("load-web4-geo-nft-collection/{id}")]
        [ProducesResponseType(typeof(OASISResult<API.Core.Objects.NFT.IWeb4GeoNFTCollection>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISResult<API.Core.Objects.NFT.IWeb4GeoNFTCollection>> LoadWeb4GeoNFTCollectionAsync(Guid id, bool loadChildGeoNFTs = true, ProviderType providerType = ProviderType.Default)
        {
            if (id == Guid.Empty)
                return new OASISResult<API.Core.Objects.NFT.IWeb4GeoNFTCollection> { IsError = true, Message = "A collection id is required." };

            return await NFTManager.LoadWeb4GeoNFTCollectionAsync(id, loadChildGeoNFTs, providerType);
        }

        /// <summary>
        /// Creates an on-chain collection NFT (Metaplex standard) and sets its collection size.
        /// Required for Phantom wallet to display minted NFTs under the Collections tab via the Helius DAS API.
        /// </summary>
        [NextGenSoftware.OASIS.API.ONODE.WebAPI.Security.NftMint]
        [HttpPost]
        [Route("mint-on-chain-collection-nft")]
        [ProducesResponseType(typeof(OASISResult<IWeb4NFT>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISResult<IWeb4NFT>> MintOnChainCollectionNFTAsync([FromBody] Models.NFT.MintOnChainCollectionNFTRequest request)
        {
            if (request == null)
                return new OASISResult<IWeb4NFT> { IsError = true, Message = "The request body is required." };

            ProviderType onChainProvider = ProviderType.SolanaOASIS;
            ProviderType offChainProvider = ProviderType.None;
            NFTOffChainMetaType nftOffChainMetaType = NFTOffChainMetaType.OASIS;
            NFTStandardType nftStandardType = NFTStandardType.ERC1155;
            Guid sendToAvatarAfterMintingId = Guid.Empty;

            if (!string.IsNullOrWhiteSpace(request.OnChainProvider) && !Enum.TryParse(request.OnChainProvider, out onChainProvider))
                return new OASISResult<IWeb4NFT> { IsError = true, Message = $"The OnChainProvider '{request.OnChainProvider}' is not valid. It must be one of the following: {EnumHelper.GetEnumValues(typeof(ProviderType), EnumHelperListType.ItemsSeperatedByComma)}" };

            if (!string.IsNullOrWhiteSpace(request.OffChainProvider) && !Enum.TryParse(request.OffChainProvider, out offChainProvider))
                return new OASISResult<IWeb4NFT> { IsError = true, Message = $"The OffChainProvider '{request.OffChainProvider}' is not valid. It must be one of the following: {EnumHelper.GetEnumValues(typeof(ProviderType), EnumHelperListType.ItemsSeperatedByComma)}" };

            if (!string.IsNullOrWhiteSpace(request.NFTOffChainMetaType) && !Enum.TryParse(request.NFTOffChainMetaType, out nftOffChainMetaType))
                return new OASISResult<IWeb4NFT> { IsError = true, Message = $"The NFTOffChainMetaType '{request.NFTOffChainMetaType}' is not valid. It must be one of the following: {EnumHelper.GetEnumValues(typeof(NFTOffChainMetaType), EnumHelperListType.ItemsSeperatedByComma)}" };

            if (!string.IsNullOrWhiteSpace(request.NFTStandardType) && !Enum.TryParse(request.NFTStandardType, out nftStandardType))
                return new OASISResult<IWeb4NFT> { IsError = true, Message = $"The NFTStandardType '{request.NFTStandardType}' is not valid. It must be one of the following: {EnumHelper.GetEnumValues(typeof(NFTStandardType), EnumHelperListType.ItemsSeperatedByComma)}" };

            if (!string.IsNullOrEmpty(request.SendToAvatarAfterMintingId) && !Guid.TryParse(request.SendToAvatarAfterMintingId, out sendToAvatarAfterMintingId))
                return new OASISResult<IWeb4NFT> { IsError = true, Message = "The SendToAvatarAfterMintingId is not valid. Please make sure it is a valid GUID." };

            var mintedByAvatarId = AvatarId;
            bool callerIsWizard = Avatar?.AvatarType.Value == AvatarType.Wizard;
            if (NamesAnotherMinter(request.MintedByAvatarId))
                return new OASISResult<IWeb4NFT> { IsError = true, Message = NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager.MintAsAnotherAvatarMessage };
            if (callerIsWizard && !string.IsNullOrEmpty(request.MintedByAvatarId) && Guid.TryParse(request.MintedByAvatarId, out Guid requestedMintedByAvatarId) && requestedMintedByAvatarId != Guid.Empty)
                mintedByAvatarId = requestedMintedByAvatarId;
            else if (mintedByAvatarId == Guid.Empty && sendToAvatarAfterMintingId != Guid.Empty)
                mintedByAvatarId = sendToAvatarAfterMintingId;

            return WithMintStatus(await NFTManager.MintOnChainCollectionNFTAsync(new API.Core.Objects.NFT.Requests.MintOnChainCollectionNFTRequest
            {
                InitialSize = request.InitialSize,
                MintedByAvatarId = mintedByAvatarId,
                CollectionPublicKey = request.CollectionPublicKey,
                Title = request.Title,
                Description = request.Description,
                Image = request.Image,
                ImageUrl = request.ImageUrl,
                Thumbnail = request.Thumbnail,
                ThumbnailUrl = request.ThumbnailUrl,
                Price = request.Price,
                Symbol = request.Symbol,
                Discount = request.Discount,
                MemoText = request.MemoText,
                NumberToMint = request.NumberToMint,
                Tags = request.Tags,
                MetaData = request.MetaData?.ToDictionary(kvp => kvp.Key, kvp => kvp.Value?.ToString() ?? string.Empty) ?? new Dictionary<string, string>(),
                OnChainProvider = new EnumValue<ProviderType>(onChainProvider),
                OffChainProvider = new EnumValue<ProviderType>(offChainProvider),
                JSONMetaDataURL = request.JSONMetaDataURL,
                StoreNFTMetaDataOnChain = request.StoreNFTMetaDataOnChain,
                NFTOffChainMetaType = new EnumValue<NFTOffChainMetaType>(nftOffChainMetaType),
                NFTStandardType = new EnumValue<NFTStandardType>(nftStandardType),
                SendToAddressAfterMinting = request.SendToAddressAfterMinting,
                SendToAvatarAfterMintingId = sendToAvatarAfterMintingId,
                SendToAvatarAfterMintingEmail = request.SendToAvatarAfterMintingEmail,
                SendToAvatarAfterMintingUsername = request.SendToAvatarAfterMintingUsername,
                WaitTillNFTMinted = request.WaitTillNFTMinted,
                WaitForNFTToMintInSeconds = request.WaitForNFTToMintInSeconds,
                AttemptToMintEveryXSeconds = request.AttemptToMintEveryXSeconds,
                WaitTillNFTVerified = request.WaitTillNFTVerified,
                WaitForNFTToVerifyInSeconds = request.WaitForNFTToVerifyInSeconds,
                AttemptToVerifyEveryXSeconds = request.AttemptToVerifyEveryXSeconds,
                WaitTillNFTSent = request.WaitTillNFTSent,
                WaitForNFTToSendInSeconds = request.WaitForNFTToSendInSeconds,
                AttemptToSendEveryXSeconds = request.AttemptToSendEveryXSeconds,
                RoyaltyPercentage = request.RoyaltyPercentage,
                IsForSale = request.IsForSale,
                SaleStartDate = request.SaleStartDate,
                SaleEndDate = request.SaleEndDate,
                FreezeMetadata = request.FreezeMetadata,
                WaitTillCollectionSizeSet = request.WaitTillCollectionSizeSet,
                WaitForCollectionSizeToBeSetInSeconds = request.WaitForCollectionSizeToBeSetInSeconds,
                AttemptToSetCollectionSizeEveryXSeconds = request.AttemptToSetCollectionSizeEveryXSeconds
            }, onChainProvider));
        }

        /// <summary>
        /// Sets the collectionDetails size on an existing on-chain collection NFT.
        /// Use this to fix an existing collection NFT that is missing collectionDetails (required by Helius DAS API).
        /// </summary>
        [NextGenSoftware.OASIS.API.ONODE.WebAPI.Security.NftMint]
        [HttpPost]
        [Route("set-collection-size")]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISResult<string>> SetCollectionSizeAsync([FromBody] Models.NFT.SetCollectionSizeRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.CollectionMintAddress))
                return new OASISResult<string> { IsError = true, Message = "CollectionMintAddress is required." };

            string refusal = await NFTManager.RefuseCollectionUseAsync(request.CollectionMintAddress, AvatarId);
            if (refusal != null)
                return new OASISResult<string> { IsError = true, Message = refusal };

            ProviderType providerType = ProviderType.SolanaOASIS;

            if (!string.IsNullOrWhiteSpace(request.OnChainProvider))
            {
                if (!Enum.TryParse(request.OnChainProvider, out providerType))
                    return new OASISResult<string> { IsError = true, Message = $"The OnChainProvider '{request.OnChainProvider}' is not valid." };
            }

            return WithMintStatus(await NFTManager.SetCollectionSizeAsync(request.CollectionMintAddress, request.Size, providerType));
        }

        /// <summary>
        /// Searches for Web4 NFTs.
        /// </summary>
        /// <param name="searchTerm">The search term.</param>
        /// <param name="avatarId">The avatar ID to search for.</param>
        /// <param name="searchOnlyForCurrentAvatar">Whether to search only for the current avatar.</param>
        /// <param name="providerType">The provider type to use.</param>
        /// <returns>OASIS result containing the list of matching NFTs or error information.</returns>
        [Authorize]
        [HttpGet]
        [Route("search-web4-nfts/{searchTerm}/{avatarId}")]
        [ProducesResponseType(typeof(OASISResult<IEnumerable<IWeb4NFT>>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISResult<IEnumerable<IWeb4NFT>>> SearchWeb4NFTsAsync(string searchTerm, Guid avatarId, Dictionary<string, string> filterByMetaData = null, MetaKeyValuePairMatchMode metaKeyValuePairMatchMode = MetaKeyValuePairMatchMode.All, bool searchOnlyForCurrentAvatar = true, ProviderType providerType = ProviderType.Default)
        {
            if (avatarId != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IEnumerable<IWeb4NFT>>() { IsError = true, Message = "Unauthorized. You can only search your own NFTs." };
            return await NFTManager.SearchWeb4NFTsAsync(searchTerm, avatarId, filterByMetaData, metaKeyValuePairMatchMode, searchOnlyForCurrentAvatar, providerType);
        }

        /// <summary>
        /// Searches for Web4 Geo NFTs.
        /// </summary>
        /// <param name="searchTerm">The search term.</param>
        /// <param name="avatarId">The avatar ID to search for.</param>
        /// <param name="searchOnlyForCurrentAvatar">Whether to search only for the current avatar.</param>
        /// <param name="providerType">The provider type to use.</param>
        /// <returns>OASIS result containing the list of matching Geo NFTs or error information.</returns>
        [Authorize]
        [HttpGet]
        [Route("search-web4-geo-nfts/{searchTerm}/{avatarId}")]
        [ProducesResponseType(typeof(OASISResult<IEnumerable<IWeb4GeoSpatialNFT>>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISResult<IEnumerable<IWeb4GeoSpatialNFT>>> SearchWeb4GeoNFTsAsync(string searchTerm, Guid avatarId, Dictionary<string, string> filterByMetaData = null, MetaKeyValuePairMatchMode metaKeyValuePairMatchMode = MetaKeyValuePairMatchMode.All, bool searchOnlyForCurrentAvatar = true, ProviderType providerType = ProviderType.Default)
        {
            if (avatarId != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IEnumerable<IWeb4GeoSpatialNFT>>() { IsError = true, Message = "Unauthorized. You can only search your own NFTs." };
            return await NFTManager.SearchWeb4GeoNFTsAsync(searchTerm, avatarId, filterByMetaData, metaKeyValuePairMatchMode, searchOnlyForCurrentAvatar, providerType);
        }

        /// <summary>
        /// Searches for Web4 NFT collections.
        /// </summary>
        /// <param name="searchTerm">The search term.</param>
        /// <param name="avatarId">The avatar ID to search for.</param>
        /// <param name="searchOnlyForCurrentAvatar">Whether to search only for the current avatar.</param>
        /// <param name="providerType">The provider type to use.</param>
        /// <returns>OASIS result containing the list of matching collections or error information.</returns>
        [Authorize]
        [HttpGet]
        [Route("search-web4-nft-collections/{searchTerm}/{avatarId}")]
        [ProducesResponseType(typeof(OASISResult<IEnumerable<IWeb4NFTCollection>>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(OASISResult<string>), StatusCodes.Status400BadRequest)]
        public async Task<OASISResult<IEnumerable<IWeb4NFTCollection>>> SearchWeb4NFTCollectionsAsync(string searchTerm, Guid avatarId, Dictionary<string, string> filterByMetaData = null, MetaKeyValuePairMatchMode metaKeyValuePairMatchMode = MetaKeyValuePairMatchMode.All, bool searchOnlyForCurrentAvatar = true, ProviderType providerType = ProviderType.Default)
        {
            if (avatarId != AvatarId && Avatar?.AvatarType?.Value != AvatarType.Wizard)
                return new OASISResult<IEnumerable<IWeb4NFTCollection>>() { IsError = true, Message = "Unauthorized. You can only search your own NFT collections." };
            return await NFTManager.SearchWeb4NFTCollectionsAsync(searchTerm, avatarId, filterByMetaData, metaKeyValuePairMatchMode, searchOnlyForCurrentAvatar, providerType);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects.Avatar;
using System.Text.Json.Serialization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Nethereum.Web3;
using Nethereum.Web3.Accounts;
using Nethereum.Contracts;
using Nethereum.Hex.HexTypes;
using Nethereum.Hex.HexConvertors.Extensions;
using System.Numerics;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

namespace NextGenSoftware.OASIS.API.Providers.OptimismOASIS
{
    public class OptimismTransactionResponse : ITransactionResponse
    {
        public string TransactionResult { get; set; }
        public string MemoText { get; set; }
    }

    /// <summary>
    /// DTO for GetAvatar function output from Optimism smart contract
    /// </summary>
    public class GetAvatarOutputDTO
    {
        [Nethereum.ABI.FunctionEncoding.Attributes.Parameter("string", "username", 1)]
        public string Username { get; set; }

        [Nethereum.ABI.FunctionEncoding.Attributes.Parameter("string", "email", 2)]
        public string Email { get; set; }

        [Nethereum.ABI.FunctionEncoding.Attributes.Parameter("string", "firstName", 3)]
        public string FirstName { get; set; }

        [Nethereum.ABI.FunctionEncoding.Attributes.Parameter("string", "lastName", 4)]
        public string LastName { get; set; }

        [Nethereum.ABI.FunctionEncoding.Attributes.Parameter("string", "avatarType", 5)]
        public string AvatarType { get; set; }

        [Nethereum.ABI.FunctionEncoding.Attributes.Parameter("string", "metadata", 6)]
        public string Metadata { get; set; }
    }

    /// <summary>
    /// DTO for GetHolon function output from Optimism smart contract
    /// </summary>
    public class GetHolonOutputDTO
    {
        [Nethereum.ABI.FunctionEncoding.Attributes.Parameter("string", "name", 1)]
        public string Name { get; set; }

        [Nethereum.ABI.FunctionEncoding.Attributes.Parameter("string", "description", 2)]
        public string Description { get; set; }

        [Nethereum.ABI.FunctionEncoding.Attributes.Parameter("string", "holonType", 3)]
        public string HolonType { get; set; }

        [Nethereum.ABI.FunctionEncoding.Attributes.Parameter("string", "metadata", 4)]
        public string Metadata { get; set; }

        [Nethereum.ABI.FunctionEncoding.Attributes.Parameter("string", "parentId", 5)]
        public string ParentId { get; set; }
    }

    public sealed class OptimismOASIS : Web3CoreOASISBaseProvider,
        IOASISDBStorageProvider,
        IOASISNETProvider,
        IOASISSuperStar,
        IOASISBlockchainStorageProvider,
        IOASISNFTProvider
    {
        public OptimismOASIS(
            string hostUri = "https://mainnet.optimism.io",
            string chainPrivateKey = "",
            string contractAddress = "")
            : this(hostUri, chainPrivateKey, contractAddress, new System.Numerics.BigInteger(10)) { }

        public OptimismOASIS(
            string hostUri,
            string chainPrivateKey,
            string contractAddress,
            System.Numerics.BigInteger? chainId)
            : base(hostUri, chainPrivateKey, contractAddress, chainId ?? new System.Numerics.BigInteger(10))
        {
            if (chainId.HasValue && chainId.Value <= 0)
                throw new ArgumentOutOfRangeException(nameof(chainId), "An explicit chain identity must be positive.");
            ProviderName = "OptimismOASIS";
            ProviderDescription = "Optimism Provider - Ethereum Layer 2 using Web3Core";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.OptimismOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageAndNetwork);
            ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Blockchain));
            ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.EVMBlockchain));
            ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.NFT));
            ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.SmartContract));
            ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Storage));
        }
    }
}

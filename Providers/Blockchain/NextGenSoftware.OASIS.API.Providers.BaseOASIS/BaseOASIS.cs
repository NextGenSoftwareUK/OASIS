using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nethereum.ABI.FunctionEncoding.Attributes;
using Nethereum.Contracts;
using Nethereum.Contracts.ContractHandlers;
using Nethereum.Hex.HexTypes;
using Nethereum.JsonRpc.Client;
using Nethereum.RPC.Eth.DTOs;
using Nethereum.Web3;
using Nethereum.Web3.Accounts;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet;
using NextGenSoftware.OASIS.API.Core.Utilities;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using NextGenSoftware.Utilities.ExtentionMethods;
using Nethereum.Signer;
using Nethereum.Hex.HexConvertors.Extensions;
using Nethereum.Util;
using NextGenSoftware.OASIS.API.Core.Objects;
using System.IO;
using JsonSerializer = System.Text.Json.JsonSerializer;

namespace NextGenSoftware.OASIS.API.Providers.BaseOASIS;

public static class BaseOASISHelpers
{
    public static Avatar ParseBaseToAvatar(JsonElement jsonElement) => ParseRecord<Avatar>(jsonElement);

    public static AvatarDetail ParseBaseToAvatarDetail(JsonElement jsonElement) => ParseRecord<AvatarDetail>(jsonElement);

    public static IHolon ParseBaseToHolon(JsonElement jsonElement) => ParseRecord<Holon>(jsonElement);

    private static T ParseRecord<T>(JsonElement row) where T : HolonBase
    {
        if (row.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Base record must be a JSON object.");

        var keys = row.EnumerateObject().Where(property =>
            string.Equals(property.Name, "id", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (keys.Length != 1 || keys[0].Value.ValueKind != JsonValueKind.String ||
            !keys[0].Value.TryGetGuid(out var id) || id == Guid.Empty)
            throw new InvalidDataException("Base record must contain one nonempty GUID identity.");

        var json = row.GetRawText();
        if (typeof(T) == typeof(Holon) && row.TryGetProperty("holon_type", out var legacyType))
        {
            if (row.EnumerateObject().Any(property =>
                string.Equals(property.Name, "holonType", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Base record contains conflicting holon type fields.");

            var canonical = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
            canonical.Remove("holon_type");
            canonical["holonType"] = System.Text.Json.Nodes.JsonNode.Parse(legacyType.GetRawText());
            json = canonical.ToJsonString();
        }

        var record = NextGenSoftware.OASIS.API.Core.Serialization.StoredRecordJson.DeserializeStored<T>(json);
        if (record == null || record.Id != id)
            throw new InvalidDataException("Base record identity disagrees with its decoded payload.");
        return record;
    }
}

public sealed partial class BaseOASIS_Legacy : OASISStorageProviderBase, IOASISDBStorageProvider, IOASISNETProvider, IOASISSuperStar, IOASISBlockchainStorageProvider, IOASISNFTProvider
{
    public bool CanBeNFTBridgeSource => true;
    public bool CanBeNFTBridgeDestination => true;

    private readonly string _hostURI;
    private readonly string _chainPrivateKey;
    private readonly BigInteger _chainId;
    private readonly string _contractAddress;
    private readonly HexBigInteger _gasLimit = new(500000);

    private Web3 _web3Client;
    private Account _oasisAccount;
    private Contract _contract;
    private ContractHandler _contractHandler;
    private HttpClient _httpClient;
    private HttpClient _baseClient;
    private bool _isActivated { get => IsProviderActivated; set => IsProviderActivated = value; }

    // HttpClient extension methods for BaseOASIS API
    private async Task<HttpResponseMessage> GetAccountByEmailAsync(string email)
    {
        return await _httpClient.GetAsync($"/api/v1/accounts/by-email/{email}");
    }

    private async Task<HttpResponseMessage> GetAccountByProviderKeyAsync(string providerKey)
    {
        return await _httpClient.GetAsync($"/api/v1/accounts/by-provider-key/{providerKey}");
    }

    private async Task<HttpResponseMessage> GetAccountByUsernameAsync(string username)
    {
        return await _httpClient.GetAsync($"/api/v1/accounts/by-username/{username}");
    }

    private async Task<HttpResponseMessage> GetAvatarDetailByEmailAsync(string email)
    {
        return await _httpClient.GetAsync($"/api/v1/avatars/by-email/{email}");
    }

    private async Task<HttpResponseMessage> GetAvatarDetailByUsernameAsync(string username)
    {
        return await _httpClient.GetAsync($"/api/v1/avatars/by-username/{username}");
    }

    private async Task<HttpResponseMessage> GetHolonByProviderKeyAsync(string providerKey)
    {
        return await _httpClient.GetAsync($"/api/v1/holons/by-provider-key/{providerKey}");
    }

    private async Task<HttpResponseMessage> GetHolonsForParentAsync(string parentId)
    {
        return await _httpClient.GetAsync($"/api/v1/holons/parent/{parentId}");
    }

    private async Task<HttpResponseMessage> GetHolonsForParentByProviderKeyAsync(string parentProviderKey)
    {
        return await _httpClient.GetAsync($"/api/v1/holons/parent-by-provider-key/{parentProviderKey}");
    }

    private async Task<HttpResponseMessage> GetHolonsByMetaDataAsync(string metaData)
    {
        return await _httpClient.GetAsync($"/api/v1/holons/by-metadata/{metaData}");
    }

    private async Task<HttpResponseMessage> SearchAsync(string searchTerm)
    {
        return await _httpClient.GetAsync($"/api/v1/search?term={searchTerm}");
    }

    private async Task<HttpResponseMessage> SendTransactionAsync(string transactionData)
    {
        var content = new StringContent(transactionData, Encoding.UTF8, new MediaTypeHeaderValue("application/json"));
        return await _httpClient.PostAsync("/api/v1/transactions", content);
    }

    private async Task<HttpResponseMessage> GetNFTDataAsync(string nftId)
    {
        return await _httpClient.GetAsync($"/api/v1/nfts/{nftId}");
    }

    public BaseOASIS_Legacy(string hostUri, string chainPrivateKey, BigInteger chainId, string contractAddress)
    {
        this.ProviderName = "BaseOASIS";
        this.ProviderDescription = "Base Provider";
        
        _hostURI = hostUri;
        _chainPrivateKey = chainPrivateKey;
        _chainId = chainId;
        _contractAddress = contractAddress;
        
        _httpClient = new HttpClient();
        _baseClient = new HttpClient();
        _isActivated = false;
        this.ProviderType = new(Core.Enums.ProviderType.BaseOASIS);
        this.ProviderCategory = new(Core.Enums.ProviderCategory.StorageAndNetwork);
        this.ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Blockchain));
        this.ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.EVMBlockchain));
        this.ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.NFT));
        this.ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.SmartContract));
        this.ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Storage));
    }

    public bool IsVersionControlEnabled { get; set; }

}

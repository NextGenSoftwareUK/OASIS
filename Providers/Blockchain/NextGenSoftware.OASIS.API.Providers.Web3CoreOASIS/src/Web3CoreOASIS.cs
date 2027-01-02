using Nethereum.Web3;
using Nethereum.Contracts;
using Nethereum.Web3.Accounts;
using Nethereum.RPC.Eth.DTOs;
using Nethereum.Hex.HexTypes;
using System.Threading.Tasks;
using System;
using System.Numerics;
using System.Threading;
using Nethereum.Hex.HexConvertors.Extensions;

namespace NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

public sealed class Web3CoreOASIS
{
    private readonly Web3 _web3;
    private readonly string _contractAddress;
    private readonly string _abi;
    private readonly BigInteger? _chainId;
    private readonly NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.OwnedNativePreparationScope _preparation=new();
    private readonly SemaphoreSlim _mutationGate;
    private readonly string _blockchainUrl;
    private readonly bool _useLegacyGasPricing;
    // Chains whose gas schedule differs from Ethereum's (Filecoin FEVM meters in Filecoin gas units)
    // take each mutation's gas limit from the node's eth_estimateGas instead of the fixed EVM limits.
    private readonly bool _estimateContractGas;
    internal string SigningAddress=>_web3.TransactionManager.Account.Address;
    internal bool HasNativePreparation => _preparation.HasCurrent;
    internal async Task<BigInteger> ReadChainIdAsync()=> (await _web3.Eth.ChainId.SendRequestAsync()).Value;
    internal Task<TransactionReceipt> ReadOriginalReceiptAsync(string hash)=>_web3.Eth.Transactions.GetTransactionReceipt.SendRequestAsync(hash);

    internal Task<T> WithNativePreparationAsync<T>(Func<Task<T>> operation,Func<System.Text.Json.JsonElement,Task> persist)
        => WithCancellableNativePreparationAsync(operation,persist,default);

    internal Task<T> WithCancellableNativePreparationAsync<T>(Func<Task<T>> operation,Func<System.Text.Json.JsonElement,Task> persist,CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(operation);ArgumentNullException.ThrowIfNull(persist);
        return _preparation.RunAsync(operation,(evidence,_)=>persist(evidence),token);
    }

    public Task<TransactionReceipt> ApplyAvatarLifecycleAsync(AvatarLifecycleRequest request)
        =>SendAndWaitForReceiptAsync(_web3.Eth.GetContract(_abi,_contractAddress).GetFunction("applyAvatarLifecycle"),request);

    public async Task<(EntityOASIS Avatar,EntityOASIS Detail)> ReadAvatarPairAsync(uint id)
    {
        var block=new BlockParameter(await _web3.Eth.Blocks.GetBlockNumber.SendRequestAsync());
        var contract=_web3.Eth.GetContract(_abi,_contractAddress);
        var avatar=await contract.GetFunction("lookupAvatar").CallDeserializingToObjectAsync<EntityOASISOutput>(block,id);
        var detail=await contract.GetFunction("lookupAvatarDetail").CallDeserializingToObjectAsync<EntityOASISOutput>(block,id);
        return (avatar.Entity,detail.Entity);
    }

    public Task<TransactionReceipt> UpsertAvatarAsync(uint id,byte[] external,byte[] info)
        =>UpsertObservedAsync("avatar",id,external,info,()=>GetAvatarByIdAsync(id));
    public Task<TransactionReceipt> UpsertAvatarDetailAsync(uint id,byte[] external,byte[] info)
        =>UpsertObservedAsync("detail",id,external,info,()=>GetAvatarDetailByIdAsync(id));
    public Task<TransactionReceipt> UpsertHolonAsync(uint id,byte[] external,byte[] info)
        =>UpsertObservedAsync("holon",id,external,info,()=>GetHolonByIdAsync(id));

    private Task<TransactionReceipt> UpsertObservedAsync(string kind,uint id,byte[] external,byte[] info,Func<Task<EntityOASIS>> read)
    {
        ArgumentNullException.ThrowIfNull(info);
        var frozen=(byte[])info.Clone();
        return UpsertObservedPreparedAsync(kind,id,external,_=>Task.FromResult(frozen),read);
    }

    internal Task<TransactionReceipt> UpsertPreparedAsync(string kind,uint id,byte[] external,Func<EntityOASIS,Task<byte[]>> prepare)
    {
        Func<Task<EntityOASIS>> read=kind switch{
            "avatar"=>()=>GetAvatarByIdAsync(id),"detail"=>()=>GetAvatarDetailByIdAsync(id),"holon"=>()=>GetHolonByIdAsync(id),
            _=>throw new ArgumentException("Unknown Web3Core collection.",nameof(kind))};
        return UpsertObservedPreparedAsync(kind,id,external,prepare,read);
    }

    private async Task<TransactionReceipt> UpsertObservedPreparedAsync(string kind,uint id,byte[] external,Func<EntityOASIS,Task<byte[]>> prepare,Func<Task<EntityOASIS>> read)
    {
        ArgumentNullException.ThrowIfNull(prepare);ArgumentNullException.ThrowIfNull(external);
        var frozenExternal=(byte[])external.Clone();
        // A failed read is known to precede submission: retain its original error, not an uncertain-write marker.
        var previous=await read();
        if(previous==null || previous.Info==null || previous.ExternalId?.Length!=32)
            throw new System.IO.InvalidDataException("Malformed Web3Core pre-write snapshot.");
        var present=!Web3CoreOASISBaseProvider.IsPrivateRecordAbsent(previous);
        var hash=Nethereum.Util.Sha3Keccack.Current.CalculateHash(previous.Info);
        // Preparation sees a detached copy of exactly the native record bound by this condition.
        var snapshot=new EntityOASIS{EntityId=previous.EntityId,ExternalId=(byte[])previous.ExternalId.Clone(),Info=(byte[])previous.Info.Clone()};
        var info=await prepare(snapshot)??throw new System.IO.InvalidDataException("Web3Core preparation returned no payload.");
        return await UpsertCheckedAsync(kind,id,frozenExternal,present,hash,(byte[])info.Clone());
    }

    public Task<TransactionReceipt> UpsertCheckedAsync(string kind,uint id,byte[] external,bool expectedPresent,byte[] expectedHash,byte[] info)
    {
        var name=kind switch {"avatar"=>"upsertAvatarChecked","detail"=>"upsertAvatarDetailChecked","holon"=>"upsertHolonChecked",_=>throw new ArgumentException("Unknown Web3Core collection.",nameof(kind))};
        return SendAndWaitForReceiptAsync(_web3.Eth.GetContract(_abi,_contractAddress).GetFunction(name),id,external,expectedPresent,expectedHash,info);
    }

    internal async Task<System.Collections.Generic.List<EntityOASIS>> ReadCollectionAsync(string kind)
    {
        var functionName=kind switch {"avatar"=>"getAvatarsPage","detail"=>"getAvatarDetailsPage","holon"=>"getHolonsPage",_=>throw new ArgumentException("Unknown Web3Core collection.",nameof(kind))};
        var block=new BlockParameter(await _web3.Eth.Blocks.GetBlockNumber.SendRequestAsync());
        var function=_web3.Eth.GetContract(_abi,_contractAddress).GetFunction(functionName);
        var records=new System.Collections.Generic.List<EntityOASIS>();
        var seen=new System.Collections.Generic.HashSet<BigInteger>();
        const uint limit=128;
        for(BigInteger offset=0;;offset+=limit)
        {
            var page=await function.CallDeserializingToObjectAsync<EntityOASISPageOutput>(block,offset,limit);
            if(page?.Entities==null || page.Entities.Count>limit) throw new InvalidOperationException("Invalid Web3Core page response.");
            foreach(var record in page.Entities)
            {
                if(record==null || !seen.Add(record.EntityId)) throw new InvalidOperationException("Duplicate/null Web3Core page identity.");
                records.Add(record);
            }
            if(page.Entities.Count<limit) return records;
        }
    }

    internal Task<TransactionReceipt> SendContractCallAsync(string data)
        =>SendInputAndWaitForReceiptAsync(new TransactionInput {From=_web3.TransactionManager.Account.Address,To=_contractAddress,Gas=new HexBigInteger(600000),Data=data});

    private Task<TransactionReceipt> SendAndWaitForReceiptAsync(Function function, params object[] functionInput)
        =>SendInputAndWaitForReceiptAsync(new TransactionInput {From=_web3.TransactionManager.Account.Address,To=_contractAddress,
            Gas=new HexBigInteger(3_000_000),Data=function.GetData(functionInput)});

    private static string DecodeRevertReason(Nethereum.JsonRpc.Client.RpcResponseException rejected)
    {
        var data = rejected.RpcError?.Data?.ToString();
        if (!string.IsNullOrEmpty(data) && data.Trim('"').StartsWith("0x08c379a0", StringComparison.OrdinalIgnoreCase))
        {
            try { return new Nethereum.ABI.FunctionEncoding.FunctionCallDecoder().DecodeFunctionErrorMessage(data.Trim('"')); }
            catch (Exception) { /* undecodable data: report the node's own message below */ }
        }
        return rejected.RpcError?.Message ?? rejected.Message;
    }

    private async Task<TransactionReceipt> SendInputAndWaitForReceiptAsync(TransactionInput input, BigInteger? maximumFee = null)
    {
        if (_preparation.HasCurrent && !string.Equals(input.To, _contractAddress, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Contract transaction target differs from the admitted native preparation owner.");
        await _mutationGate.WaitAsync(_preparation.CurrentToken);
        try
        {
        if(_preparation.HasCurrent && (input.Value?.Value??BigInteger.Zero)!=BigInteger.Zero)
            throw new InvalidOperationException("Admitted native-value recovery requires a value-aware journal contract before submission.");
        // Signing must not consume a cached nonce if preparation fails before submission.
        input.Nonce=await _web3.Eth.Transactions.GetTransactionCount.SendRequestAsync(input.From,BlockParameter.CreatePending());
        // The node's estimate sizes the limit to the record: a fixed cap cannot store large records because stored bytes cost gas per word.
        // An estimate the node rejects means the call would revert: nothing is sent (no gas is spent) and the decoded revert reason is the error.
        // Any other estimate fault (node down, bad response) is a clear error too, never a guessed limit. Both keep the mutation fault contract with no hash.
        try
        {
            input.Gas = null;
            input.Gas = await _web3.Eth.Transactions.EstimateGas.SendRequestAsync(input);
            if (input.Gas == null || input.Gas.Value <= 0)
                throw new InvalidOperationException("The EVM RPC must estimate a positive gas limit for the contract transaction.");
        }
        catch (Nethereum.JsonRpc.Client.RpcResponseException rejected)
        {
            throw new Web3MutationReconciliationException(string.Empty, null,
                new InvalidOperationException("The node rejected the gas estimate because the call would revert; nothing was submitted. Reason: " + DecodeRevertReason(rejected), rejected));
        }
        catch (Exception cause) when (cause is not Web3MutationReconciliationException) { throw new Web3MutationReconciliationException(string.Empty, null, cause); }
        // With one fixed gas price, gas limit times price is the most a transaction can cost, so a fee limit can be kept.
        if (_useLegacyGasPricing || maximumFee != null)
        {
            input.GasPrice = await _web3.Eth.GasPrice.SendRequestAsync();
            if (input.GasPrice.Value <= 0)
                throw new InvalidOperationException("The EVM RPC must quote a positive gas price for legacy transactions.");
            if (maximumFee != null && input.Gas.Value * input.GasPrice.Value > maximumFee)
                throw new Core.Holons.OChain.OChainException(Core.Holons.OChain.OChainException.LimitCode, "The transaction could cost "
                    + Web3.Convert.FromWei(input.Gas.Value * input.GasPrice.Value) + ", more than the " + Web3.Convert.FromWei(maximumFee.Value) + " that is allowed. Nothing was sent.");
        }
        var signed=await _web3.TransactionManager.SignTransactionAsync(input);
        var bytes=signed.HexToByteArray();
        if(bytes.Length==0) throw new InvalidOperationException("EVM signer returned empty signed transaction.");
        var hash=Web3SignedPreparation.Hash(bytes);
        Web3SignedPreparation.Verify(bytes,hash,_chainId ?? throw new InvalidOperationException("Signed EVM mutations require an explicit chain identity."),input.From,input.To,input.Data.HexToByteArray(),input.Value?.Value??System.Numerics.BigInteger.Zero);
        var submission=await _preparation.PrepareCurrentAsync(()=>System.Text.Json.JsonSerializer.SerializeToElement(new {
                transactionHash=hash,chainId=_chainId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),sender=input.From,
                signedTransactionBase64=Convert.ToBase64String(bytes),contract=input.To,calldata=input.Data}));
        return await Web3TransactionOutcome.SubmitAndObserveAsync(
            ()=>submission.SubmitAsync(()=>_web3.Eth.Transactions.SendRawTransaction.SendRequestAsync(signed)),
            hash=>_web3.Eth.Transactions.GetTransactionReceipt.SendRequestAsync(hash),
            TimeSpan.FromSeconds(60),TimeSpan.FromMilliseconds(100),hash);
        }
        finally {_mutationGate.Release();}
    }

    public Web3CoreOASIS(string accountPrivateKey, string blockchainUrl, string contractAddress, string abi,BigInteger? chainId=null)
        : this(accountPrivateKey, blockchainUrl, contractAddress, abi, chainId, false) { }

    internal Web3CoreOASIS(string accountPrivateKey, string blockchainUrl, string contractAddress, string abi,
        BigInteger? chainId, bool useLegacyGasPricing, bool estimateContractGas = false)
        : this(accountPrivateKey, blockchainUrl, contractAddress, abi, chainId, new SemaphoreSlim(1, 1), useLegacyGasPricing, estimateContractGas) { }

    private Web3CoreOASIS(string accountPrivateKey, string blockchainUrl, string contractAddress, string abi,
        BigInteger? chainId, SemaphoreSlim mutationGate, bool useLegacyGasPricing, bool estimateContractGas)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(blockchainUrl);
        ArgumentException.ThrowIfNullOrEmpty(contractAddress);
        ArgumentException.ThrowIfNullOrEmpty(abi);

        _web3 = new(new Account(accountPrivateKey,chainId), blockchainUrl);
        _web3.TransactionManager.UseLegacyAsDefault = useLegacyGasPricing;
        _useLegacyGasPricing = useLegacyGasPricing;
        _estimateContractGas = estimateContractGas;
        _contractAddress = contractAddress;
        _abi = abi;
        _chainId = chainId;
        _blockchainUrl = blockchainUrl;
        _mutationGate = mutationGate;
    }

    internal Web3CoreOASIS ForNftTransaction(string privateKey, string contractAddress, string abi)
        =>ForContractTransaction(privateKey,contractAddress,abi);

    internal Web3CoreOASIS ForContractTransaction(string privateKey,string contractAddress,string abi)
    {
        var sdk = new Web3CoreOASIS(privateKey, _blockchainUrl, contractAddress, abi, _chainId, _mutationGate, _useLegacyGasPricing, _estimateContractGas);
        if (HasNativePreparation)
            throw new InvalidOperationException("Contract transaction target or signer differs from the admitted native preparation owner.");
        return sdk;
    }

    internal Task<TransactionReceipt> MintErc20Async(string recipient,BigInteger amount)
        =>SendAndWaitForReceiptAsync(_web3.Eth.GetContract(_abi,_contractAddress).GetFunction("mint"),recipient,amount);

    internal Task<TransactionReceipt> BurnErc20Async(BigInteger amount)
        =>SendAndWaitForReceiptAsync(_web3.Eth.GetContract(_abi,_contractAddress).GetFunction("burn"),amount);

    internal Task<TransactionReceipt> TransferErc20Async(string recipient,BigInteger amount)
        =>SendAndWaitForReceiptAsync(_web3.Eth.GetContract(_abi,_contractAddress).GetFunction("transfer"),recipient,amount);

    internal async Task<TransactionReceipt> SendNativeAsync(BigInteger wei)
    {
        var input=new TransactionInput {From=_web3.TransactionManager.Account.Address,To=_contractAddress,Value=new HexBigInteger(wei),Data="0x"};
        input.Gas=await _web3.Eth.Transactions.EstimateGas.SendRequestAsync(input);
        return await SendInputAndWaitForReceiptAsync(input);
    }

    /// <summary>Sends bytes to the signing account itself: no contract is called and no value moves, only the fee is paid.</summary>
    /// <param name="maximumFee">In wei. When given, nothing is signed or sent that could cost more.</param>
    internal Task<TransactionReceipt> SendDataAsync(byte[] data, BigInteger? maximumFee = null)
        => SendInputAndWaitForReceiptAsync(new TransactionInput { From = SigningAddress, To = SigningAddress, Value = new HexBigInteger(0), Data = data.ToHex(true) }, maximumFee);

    /// <summary>The newest block and the newest one the chain can no longer replace. Fails when the node does not report final blocks.</summary>
    internal async Task<(BigInteger Newest, BigInteger Final)> ReadBlockHeightsAsync()
    {
        var final = await _web3.Eth.Blocks.GetBlockWithTransactionsHashesByNumber.SendRequestAsync(BlockParameter.CreateFinalized());
        if (final?.Number == null) throw new InvalidOperationException("The node does not report which blocks are final.");
        return ((await _web3.Eth.Blocks.GetBlockNumber.SendRequestAsync()).Value, final.Number.Value);
    }

    internal Task<Transaction> ReadTransactionAsync(string hash) => _web3.Eth.Transactions.GetTransactionByHash.SendRequestAsync(hash);

    internal Task<TransactionReceipt> TransferErc721Async(string from, string to, BigInteger tokenId)
        => SendAndWaitForReceiptAsync(_web3.Eth.GetContract(_abi, _contractAddress).GetFunction("transferFrom"), from, to, tokenId);

    internal Task<TransactionReceipt> BurnErc721Async(BigInteger tokenId)
        => SendAndWaitForReceiptAsync(_web3.Eth.GetContract(Web3Erc721Burn.Abi, _contractAddress).GetFunction("burn"), tokenId);

    public Task<TransactionReceipt> CreateAvatarAsync(uint entityId, byte[] avatarId, byte[] info)
    {
        Contract contract = _web3.Eth.GetContract(_abi, _contractAddress);
        Function createAvatarFunction = contract.GetFunction(Web3CoreOASISHelper.CreateAvatarFuncName);
        return SendAndWaitForReceiptAsync(createAvatarFunction, entityId, avatarId, info);
    }

    public Task<TransactionReceipt> CreateHolonAsync(uint entityId, byte[] holonId, byte[] info)
    {
        Contract contract = _web3.Eth.GetContract(_abi, _contractAddress);
        Function createHolonFunction = contract.GetFunction(Web3CoreOASISHelper.CreateHolonFuncName);
        return SendAndWaitForReceiptAsync(createHolonFunction, entityId, holonId, info);
    }

    public Task<TransactionReceipt> CreateAvatarDetailAsync(uint entityId, byte[] avatarId, byte[] info)
    {
        Contract contract = _web3.Eth.GetContract(_abi, _contractAddress);
        Function createAvatarDetailFunction = contract.GetFunction(Web3CoreOASISHelper.CreateAvatarDetailFuncName);
        return SendAndWaitForReceiptAsync(createAvatarDetailFunction, entityId, avatarId, info);
    }

    public async Task<bool> UpdateAvatarAsync(uint entityId, byte[] info)
    {
        Contract contract = _web3.Eth.GetContract(_abi, _contractAddress);
        Function updateAvatarFunction = contract.GetFunction(Web3CoreOASISHelper.UpdateAvatarFuncName);
        var receipt = await SendAndWaitForReceiptAsync(updateAvatarFunction, entityId, info);
        return receipt.Succeeded();
    }

    public async Task<bool> UpdateAvatarDetailAsync(uint entityId, byte[] info)
    {
        Contract contract = _web3.Eth.GetContract(_abi, _contractAddress);
        Function updateAvatarDetailFunction = contract.GetFunction(Web3CoreOASISHelper.UpdateAvatarDetailFuncName);
        var receipt = await SendAndWaitForReceiptAsync(updateAvatarDetailFunction, entityId, info);
        return receipt.Succeeded();
    }

    public async Task<bool> UpdateHolonAsync(uint entityId, byte[] info)
    {
        Contract contract = _web3.Eth.GetContract(_abi, _contractAddress);
        Function updateHolonFunction = contract.GetFunction(Web3CoreOASISHelper.UpdateHolonFuncName);
        var receipt = await SendAndWaitForReceiptAsync(updateHolonFunction, entityId, info);
        return receipt.Succeeded();
    }

    public async Task<bool> DeleteAvatarAsync(uint entityId)
    {
        Contract contract = _web3.Eth.GetContract(_abi, _contractAddress);
        Function deleteAvatarFunction = contract.GetFunction(Web3CoreOASISHelper.DeleteAvatarFuncName);
        var receipt = await SendAndWaitForReceiptAsync(deleteAvatarFunction, entityId);
        return receipt.Succeeded();
    }

    public async Task<bool> DeleteAvatarDetailAsync(uint entityId)
    {
        Contract contract = _web3.Eth.GetContract(_abi, _contractAddress);
        Function deleteAvatarDetailFunction = contract.GetFunction(Web3CoreOASISHelper.DeleteAvatarDetailFuncName);
        var receipt = await SendAndWaitForReceiptAsync(deleteAvatarDetailFunction, entityId);
        return receipt.Succeeded();
    }

    public async Task<bool> DeleteHolonAsync(uint entityId)
    {
        Contract contract = _web3.Eth.GetContract(_abi, _contractAddress);
        Function deleteHolonFunction = contract.GetFunction(Web3CoreOASISHelper.DeleteHolonFuncName);
        var receipt = await SendAndWaitForReceiptAsync(deleteHolonFunction, entityId);
        return receipt.Succeeded();
    }

    public Task<TransactionReceipt> DeleteHolonCheckedAsync(uint entityId,byte[] externalId,byte[] expectedHash)
    {
        var function=_web3.Eth.GetContract(_abi,_contractAddress).GetFunction("deleteHolonChecked");
        return SendAndWaitForReceiptAsync(function,entityId,externalId,expectedHash);
    }

    public async Task<EntityOASIS> GetAvatarByIdAsync(uint entityId)
    {
        Contract contract = _web3.Eth.GetContract(_abi, _contractAddress);
        Function getAvatarByIdFunction = contract.GetFunction(Web3CoreOASISHelper.GetAvatarByIdFuncName);
        return (await getAvatarByIdFunction.CallDeserializingToObjectAsync<EntityOASISOutput>(entityId)).Entity;
    }

    public async Task<EntityOASIS> GetAvatarDetailByIdAsync(uint entityId)
    {
        Contract contract = _web3.Eth.GetContract(_abi, _contractAddress);
        Function getAvatarDetailByIdFunction = contract.GetFunction(Web3CoreOASISHelper.GetAvatarDetailByIdFuncName);
        return (await getAvatarDetailByIdFunction.CallDeserializingToObjectAsync<EntityOASISOutput>(entityId)).Entity;
    }

    public async Task<EntityOASIS> GetHolonByIdAsync(uint entityId)
    {
        Contract contract = _web3.Eth.GetContract(_abi, _contractAddress);
        Function getHolonByIdFunction = contract.GetFunction(Web3CoreOASISHelper.GetHolonByIdFuncName);
        return (await getHolonByIdFunction.CallDeserializingToObjectAsync<EntityOASISOutput>(entityId)).Entity;
    }

    public Task<uint> GetAvatarsCountAsync()
    {
        Contract contract = _web3.Eth.GetContract(_abi, _contractAddress);
        Function getAvatarsCountFunction = contract.GetFunction(Web3CoreOASISHelper.GetAvatarsCountFuncName);
        return getAvatarsCountFunction.CallAsync<uint>();
    }

    public Task<uint> GetAvatarDetailsCountAsync()
    {
        Contract contract = _web3.Eth.GetContract(_abi, _contractAddress);
        Function getAvatarDetailsCountFunction = contract.GetFunction(Web3CoreOASISHelper.GetAvatarDetailsCountFuncName);
        return getAvatarDetailsCountFunction.CallAsync<uint>();
    }

    public Task<uint> GetHolonsCountAsync()
    {
        Contract contract = _web3.Eth.GetContract(_abi, _contractAddress);
        Function getHolonsCountFunction = contract.GetFunction(Web3CoreOASISHelper.GetHolonsCountFuncName);
        return getHolonsCountFunction.CallAsync<uint>();
    }

    public Task<TransactionReceipt> SendTransactionAsync(string receiverAddress, decimal etherAmount) =>
        _web3.Eth.GetEtherTransferService().TransferEtherAndWaitForReceiptAsync(receiverAddress, etherAmount);
    

    public Task<bool> SupportsErc1155Async(string collectionAddress)
    {
        const string interfaceAbi = "[{\"inputs\":[{\"name\":\"interfaceId\",\"type\":\"bytes4\"}],\"name\":\"supportsInterface\",\"outputs\":[{\"type\":\"bool\"}],\"stateMutability\":\"view\",\"type\":\"function\"}]";
        var supports = _web3.Eth.GetContract(interfaceAbi, collectionAddress).GetFunction("supportsInterface");
        return supports.CallAsync<bool>(new byte[] { 0xd9, 0xb6, 0x7a, 0x26 });
    }

    public Task<TransactionReceipt> MintAsync(string toAddress, string metadataJson)
        => MintAsync(toAddress, metadataJson, null);

    public Task<TransactionReceipt> MintAsync(string toAddress, string metadataJson, string? collectionAddress)
    {
        var target = collectionAddress ?? _contractAddress;
        Contract contract = _web3.Eth.GetContract(_abi, target);
        Function mintFunction = contract.GetFunction(Web3CoreOASISHelper.MintFuncName);
        return SendInputAndWaitForReceiptAsync(new TransactionInput {From=SigningAddress,To=target,
            Gas=new HexBigInteger(3_000_000),Data=mintFunction.GetData(toAddress,metadataJson)});
    }

    public Task<TransactionReceipt> SendNFTAsync(
        string fromAddress, 
        string toAddress, 
        BigInteger tokenId, 
        string fromProviderType, 
        string toProviderType, 
        BigInteger amount, 
        string memoText)
    {
        Contract contract = _web3.Eth.GetContract(_abi, _contractAddress);
        Function sendNFTFunction = contract.GetFunction(Web3CoreOASISHelper.SendNFTFuncName);
        return SendAndWaitForReceiptAsync(sendNFTFunction,
            fromAddress,
            toAddress,
            tokenId,
            fromProviderType,
            toProviderType,
            amount,
            memoText
        );
    }
}

file static class Web3CoreOASISHelper
{
    public const string CreateAvatarFuncName = "createAvatar";
    public const string CreateAvatarDetailFuncName = "createAvatarDetail";
    public const string CreateHolonFuncName = "createHolon";
    public const string UpdateAvatarFuncName = "updateAvatar";
    public const string UpdateAvatarDetailFuncName = "updateAvatarDetail";
    public const string UpdateHolonFuncName = "updateHolon";
    public const string DeleteAvatarFuncName = "deleteAvatar";
    public const string DeleteAvatarDetailFuncName = "deleteAvatarDetail";
    public const string DeleteHolonFuncName = "deleteHolon";
    public const string GetAvatarByIdFuncName = "lookupAvatar";
    public const string GetAvatarDetailByIdFuncName = "lookupAvatarDetail";
    public const string GetHolonByIdFuncName = "lookupHolon";
    public const string GetAvatarsCountFuncName = "getAvatarsCount";
    public const string GetAvatarDetailsCountFuncName = "getAvatarDetailsCount";
    public const string GetHolonsCountFuncName = "getHolonsCount";
    public const string MintFuncName = "mint";
    public const string SendNFTFuncName = "sendNFT";
}

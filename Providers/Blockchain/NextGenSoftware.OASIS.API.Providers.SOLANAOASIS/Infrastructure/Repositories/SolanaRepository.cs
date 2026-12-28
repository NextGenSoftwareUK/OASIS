namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Repositories;

public partial class SolanaRepository : ISolanaRepository
{
    private readonly Account oasisAccount;
    private readonly IRpcClient rpcClient;
    private readonly Func<byte[]> storageKeyResolver;
    private readonly Func<string,Task<TransactionMetaSlotInfo>> transactionReader;
    public SolanaRepository(Account oasisAccount, IRpcClient rpcClient, Func<byte[]> storageKeyResolver)
        : this(oasisAccount,rpcClient,storageKeyResolver, signature => Infrastructure.SolanaTransactionReader.ReadAsync(rpcClient.NodeAddress,signature)) { }
    internal SolanaRepository(Account owner, IRpcClient client, Func<byte[]> keyResolver, Func<string,Task<TransactionMetaSlotInfo>> readTransaction)
    {
        oasisAccount=owner;rpcClient=client;storageKeyResolver=keyResolver;
        if(readTransaction==null)throw new ArgumentNullException(nameof(readTransaction));
        // Includes root and chunk reads performed by the canonical decoder.
        transactionReader=signature=>NextGenSoftware.OASIS.API.Core.Queries.CosmicIndexedReadAttempts.ExecuteSourceRpcAsync(
            NextGenSoftware.OASIS.API.Core.Enums.ProviderType.SolanaOASIS,
            NextGenSoftware.OASIS.API.Core.Queries.CosmicIndexedReadOperation.SourceTransaction,
            ()=>readTransaction(signature));
    }
    public SolanaRepository(Account oasisAccount, IRpcClient rpcClient) : this(oasisAccount, rpcClient, null) { }
    private const string MemoIdentity = "oasis/solana/private-memo/v1";
    // Finalization requires additional rooted slots after confirmation. Observe up
    // to ~60s rather than assuming the earlier ~15s window always suffices.
    // This is a read-only observation policy, never permission to resubmit.
    private const int FinalityObservationAttempts = 120;
    private const int FinalityObservationIntervalMs = 500;
    private NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.EncryptedRecordCodec OpenCodec()
    {
        var key = storageKeyResolver != null ? storageKeyResolver()
            : NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.PersistedPrivateKeyValueBackend.ResolveEnvironmentKey("OASIS_SOLANA_STORAGE_ENCRYPTION_KEY");
        try { return new NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.EncryptedRecordCodec(key, compress:true); }
        finally { if (key != null) System.Security.Cryptography.CryptographicOperations.ZeroMemory(key); }
    }
    public async Task<string> CreateAsync<T>(T entity)
        where T : SolanaBaseDto, new()
    {
        ValidateStorageEntity(entity);
        var serializedEntity = EncodeEntity(entity);
        return await WriteEncryptedRecordAsync(serializedEntity);
    }

    public async Task<string> UpdateAsync<T>(T entity)
        where T : SolanaBaseDto, new()
    {
        ValidateStorageEntity(entity);
        var nextVersion=checked(entity.Version + 1);
        var snapshot=NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.OasisJson.ParseStoredObject(NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.OasisJson.Serialize(entity));
        snapshot["Version"]=nextVersion;
        snapshot["PreviousVersionId"]=entity.Id;
        var serializedEntity = EncodeEntity(snapshot);
        var signature=await WriteEncryptedRecordAsync(serializedEntity);
        entity.Version=nextVersion;
        entity.PreviousVersionId=entity.Id;
        return signature;
    }

    public async Task<bool> DeleteAsync(string transactionHashReference)
    {
        await CreateTombstoneAsync(transactionHashReference);
        return true;
    }

    public async Task<string> CreateTombstoneAsync(string transactionHashReference)
    {
        var transactionContent = await ReadStoredRecordAsync(transactionHashReference);
        var deserializedEntity = NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.OasisJson.ParseStoredObject(transactionContent);
        if(deserializedEntity.Value<string>("RecordKind") is not ("oasis.avatar.v1" or "oasis.avatar-detail.v1" or "oasis.holon.v1"))
            throw new InvalidOperationException("Solana tombstone requires a canonical typed storage record.");

        var identity = deserializedEntity["Id"]?.ToObject<Guid?>();
        var version = deserializedEntity.Value<int?>("Version");
        if (!identity.HasValue || identity.Value == Guid.Empty || !version.HasValue || version.Value < 0)
            throw new InvalidOperationException("Stored Solana record has invalid identity/version.");
        // A signature identifies an immutable revision, not necessarily the current record.
        // Reject known stale revisions before signing; this is not atomic chain-side CAS.
        var kind=deserializedEntity.Value<string>("RecordKind");
        if(kind=="oasis.avatar.v1") await RequireCurrentTombstoneReferenceAsync<SolanaAvatarDto>(identity.Value,transactionHashReference);
        else if(kind=="oasis.avatar-detail.v1") await RequireCurrentTombstoneReferenceAsync<SolanaAvatarDetailDto>(identity.Value,transactionHashReference);
        else await RequireCurrentTombstoneReferenceAsync<SolanaHolonDto>(identity.Value,transactionHashReference);
        deserializedEntity["IsDeleted"] = true;
        deserializedEntity["DeletedDate"] = DateTime.UtcNow;
        deserializedEntity["Version"] = checked(version.Value + 1);
        deserializedEntity["PreviousVersionId"] = identity.Value;
        var serializedEntity = EncodeEntity(deserializedEntity);
        return await WriteEncryptedRecordAsync(serializedEntity);
    }

    private async Task RequireCurrentTombstoneReferenceAsync<T>(Guid id,string signature) where T:SolanaBaseDto,new()
    {
        var current=(await GetAllAsync<T>()).SingleOrDefault(entry=>entry.Record.Id==id);
        if(current.Record==null) throw new KeyNotFoundException("No current nondeleted Solana record matches the deletion identity.");
        if(!string.Equals(current.Signature,signature,StringComparison.Ordinal))
            throw new InvalidOperationException("Solana deletion signature is stale; no transaction submitted.");
    }

    public async Task<T> GetAsync<T>(string transactionHashReference)
        where T : SolanaBaseDto, new()
    {
        var transactionContent = await ReadStoredRecordAsync(transactionHashReference);
        return DeserializeStoredRecord<T>(transactionContent);
    }

    private static T DeserializeStoredRecord<T>(string content) where T : SolanaBaseDto,new()
    {
        var document=NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.OasisJson.ParseStoredObject(content);
        if(document.Value<string>("RecordKind") != new T().RecordKind)
            throw new InvalidOperationException("Solana storage record kind does not match the requested type; untyped historical memos require explicit review.");
        var record=NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.OasisJson.DeserializeMetadataRecord<T>(content) ?? throw new InvalidOperationException("Finalized Solana memo has no record content.");
        if(record.Id == Guid.Empty || record.Version < 0)
            throw new InvalidOperationException("Solana storage record has invalid identity/version.");
        if(!record.HasValidCreationOrigin())
            throw new System.IO.InvalidDataException("Stored Solana record has an invalid creation origin.");
        return record;
    }

    private static void ValidateStorageEntity(SolanaBaseDto entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if(!entity.HasValidCreationOrigin()) throw new SolanaOriginValidationException();
        if(entity.Id==Guid.Empty || entity.Version<0)
            throw new ArgumentException("Solana storage requires a nonempty identity and nonnegative version.",nameof(entity));
    }

    private async Task<string> ReadStoredRecordAsync(string signature)
    {
        var queried = await transactionReader(signature);
        var memo = ValidateStoredTransaction(queried, signature, oasisAccount.PublicKey.Key);
        return await DecodeStoredMemoAsync(signature,memo);
    }

    private async Task<string> GetWritableBlockHashAsync()
    {
        var response=await rpcClient.GetLatestBlockHashAsync();
        if(response == null || !response.WasSuccessful || response.HttpStatusCode != HttpStatusCode.OK
            || string.IsNullOrWhiteSpace(response.Result?.Value?.Blockhash))
            throw new InvalidOperationException("Solana blockhash lookup failed before transaction submission.");
        var hash=response.Result.Value.Blockhash;
        if(Encoders.Base58.DecodeData(hash).Length != 32)
            throw new InvalidOperationException("Solana blockhash lookup returned an invalid native hash.");
        return hash;
    }

    private static byte[] ValidateStoredTransaction(TransactionMetaSlotInfo native, string signature, string writer)
    {
        if (native?.Meta == null || native.Meta.Error != null)
            throw new InvalidOperationException("Solana storage transaction is missing success metadata or failed execution.");
        var transaction = native.Transaction;
        if (transaction?.Signatures == null || transaction.Signatures.Length != 1 || transaction.Signatures[0] != signature)
            throw new InvalidOperationException("Solana storage transaction signature does not match its reference.");
        var message = transaction.Message;
        if (message?.AccountKeys == null || message.AccountKeys.Length == 0 || message.AccountKeys[0] != writer
            || message.Instructions == null)
            throw new InvalidOperationException("Solana storage transaction has an unexpected writer or missing message.");
        var memos = new List<InstructionInfo>();
        foreach (var instruction in message.Instructions)
        {
            if (instruction == null || instruction.ProgramIdIndex >= message.AccountKeys.Length)
                throw new InvalidOperationException("Solana storage instruction has an invalid program index.");
            if (message.AccountKeys[instruction.ProgramIdIndex] == "MemoSq4gqABAXKb96qnH8TysNcWxMyWCqXgDLGmfcHr")
                memos.Add(instruction);
        }
        if (memos.Count != 1 || string.IsNullOrWhiteSpace(memos[0].Data))
            throw new InvalidOperationException("Solana storage requires exactly one Memo-v2 payload.");
        return Encoders.Base58.DecodeData(memos[0].Data);
    }

    internal Task<string> SubmitSignedTransactionAsync(byte[] signedTransaction) => SubmitAndConfirmAsync(signedTransaction);

    private async Task<string> SubmitAndConfirmAsync(byte[] signedTransaction)
    {
        // The first (fee-payer) signature is the native transaction identity, including
        // multisigner mint transactions. Decode canonical Solana compact-u16 first.
        if(signedTransaction==null) throw new ArgumentNullException(nameof(signedTransaction));
        var prefix=0;var count=0;var shift=0;byte tag;
        do
        {
            if(prefix>=signedTransaction.Length || prefix==3) throw new ArgumentException("Invalid Solana signature-count encoding.");
            tag=signedTransaction[prefix++];
            if(prefix==3 && tag>3) throw new ArgumentException("Solana signature count exceeds compact-u16.");
            count|=(tag&127)<<shift;shift+=7;
        } while((tag&128)!=0);
        if(count==0 || (prefix>1 && (tag&127)==0) || signedTransaction.Length<=prefix+count*64)
            throw new ArgumentException("Solana transaction has a noncanonical or incomplete signature section.");
        // The current signature-prefix parser covers legacy/v0 packets. Enforce
        // their shared limit for SDK token/NFT sends as well as storage frames.
        RequirePacketSize(signedTransaction);
        var signature = Encoders.Base58.EncodeData(signedTransaction.AsSpan(prefix,64).ToArray());
        try
        {
            var submitted = await rpcClient.SendTransactionAsync(signedTransaction);
            if (submitted.WasHttpRequestSuccessful && !submitted.WasRequestSuccessfullyHandled
                && Infrastructure.Compression.SolanaPreflight.IsRejection(true, submitted.ServerErrorCode, submitted.Reason))
                throw new SolanaPreflightRejectedException(submitted.Reason);
            if (!submitted.WasSuccessful || submitted.HttpStatusCode != HttpStatusCode.OK || submitted.Result != signature)
                throw new InvalidOperationException("Solana submission did not acknowledge the signed transaction: " + submitted.RawRpcResponse);
            // Bounded status reads only; never rebroadcast. A missing/pending status
            // is not proof of failure or permission to replay on another provider.
            string lastStatus = "not observed";
            for (var attempt = 0; attempt < FinalityObservationAttempts; attempt++)
            {
                var statuses = await rpcClient.GetSignatureStatusesAsync(new List<string> { signature }, true);
                if (!statuses.WasSuccessful || statuses.HttpStatusCode != HttpStatusCode.OK || statuses.Result?.Value == null || statuses.Result.Value.Count != 1)
                    throw new InvalidOperationException("Solana status response was unavailable or malformed.");
                var status = statuses.Result.Value[0];
                lastStatus = status?.ConfirmationStatus ?? "not found";
                if (status?.Error != null) throw new InvalidOperationException("Solana transaction reports native execution error: " + status.Error);
                if (status?.ConfirmationStatus == "finalized") return signature;
                if (attempt < FinalityObservationAttempts - 1) await Task.Delay(FinalityObservationIntervalMs);
            }
            throw new TimeoutException("Solana transaction has not reached finalized status within the observation window; last status: " + lastStatus);
        }
        catch (Exception error) { throw new SolanaTransactionReconciliationException(signature, error); }
    }

    private string EncodeEntity<T>(T entity)
    {
        using var codec = OpenCodec();
        return codec.Encrypt(MemoIdentity, NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.OasisJson.Serialize(entity));
    }

    private string DecodeEntity(byte[] transactionData)
    {
        using var codec = OpenCodec();
        return codec.Decrypt(MemoIdentity, new UTF8Encoding(false,true).GetString(transactionData));
    }

    private static TransactionInstruction SetComputeUnitLimit(uint units)
    {
        byte[] data = new byte[5];
        data[0] = 2;
        BitConverter.GetBytes(units).CopyTo(data, 1);
        return new TransactionInstruction
        {
            ProgramId = new PublicKey("ComputeBudget111111111111111111111111111111").KeyBytes,
            Keys = new List<AccountMeta>(),
            Data = data
        };
    }
}

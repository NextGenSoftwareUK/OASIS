using NextGenSoftware.OASIS.API.Core.Interfaces.Avatar;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Entities.DTOs.Requests;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Entities.DTOs.Requests;
using Solnet.Metaplex.Utilities;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Compression;
using Solnet.Wallet;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Services.Solana;

public sealed partial class SolanaService
{
    public MetadataClient MetadataClient => new(rpcClient);

    public async Task<OASISResult<decimal>> GetAccountBalanceAsync(IGetWeb3WalletBalanceRequest request)
    {
        OASISResult<decimal> result = new OASISResult<decimal>();
        string errorMessage = "Error occured in SolanaService calling GetAccountBalance. Reason: ";

        try
        {
            if (request == null || string.IsNullOrWhiteSpace(request.WalletAddress))
                throw new ArgumentException("A Solana wallet address is required.", nameof(request));
            var address = new PublicKey(request.WalletAddress);
            // Force address decoding before any RPC; Solnet string constructors are lazy.
            if (address.KeyBytes.Length != 32) throw new ArgumentException("Invalid Solana wallet address.", nameof(request));
            var balance = await rpcClient.GetBalanceAsync(address.Key, Solnet.Rpc.Types.Commitment.Finalized);
            if (!balance.WasSuccessful)
                throw new InvalidOperationException($"Solana balance RPC failed: {balance.Reason}");
            if (balance.Result == null) throw new System.IO.InvalidDataException("Solana balance RPC returned no result.");
            result.Result = balance.Result.Value / Lamports;
        }
        catch (Exception e)
        {
            OASISErrorHandling.HandleError(ref result, $"{errorMessage} {e.Message}", e);
        }

        return result;
    }

    public async Task<OASISResult<MintNftResult>> MintNftAsync(IMintWeb3NFTRequest mintNftRequest)
    {
        FinalizedSolanaRpc submissionState=null;
        // True while an earlier recorded transaction has landed or still may.
        var earlierMayHaveMinted = mintNftRequest?.MintJournal?.PriorAttempt != null;
        try
        {
            ArgumentNullException.ThrowIfNull(mintNftRequest);
            var royaltyPercentage=mintNftRequest.RoyaltyPercentage;
            if(royaltyPercentage is <0 or >100)
                throw new ArgumentOutOfRangeException(nameof(mintNftRequest.RoyaltyPercentage),"NFT royalty percentage must be between 0 and 100 inclusive.");
            var royaltyBasisPoints=royaltyPercentage.HasValue?checked((uint)royaltyPercentage.Value*100):SellerFeeBasisPoints;
            string verifyTransaction = null;
            string verifyWarning = null;
            var journal = mintNftRequest.MintJournal;
            if (journal?.PriorAttempt is { } prior)
            {
                var settled = await CompressedMintService.SettleAsync(new SolanaMintRpc(rpcClient), prior,
                    TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(90));
                if (settled == RecordedMintState.Succeeded)
                    return await RecordedMintResultAsync(mintNftRequest, prior);
                if (settled == RecordedMintState.Unknown)
                {
                    var unknown = new InvalidOperationException($"The mint {prior.Signature} is not finalized yet, so its outcome is unknown. Reconcile it before retrying; it is not minted again.");
                    return HandleError<MintNftResult>(unknown.Message, unknown);
                }
                // It failed, or its blockhash expired without it landing: sign a new one.
                earlierMayHaveMinted = false;
            }
            Account mintAccount = new();

            Metadata tokenMetadata = new()
            {
                name = mintNftRequest.Title,
                symbol = mintNftRequest.Symbol,
                sellerFeeBasisPoints = royaltyBasisPoints,
                uri = mintNftRequest.JSONMetaDataURL,
                creators = _creators,
                collection = string.IsNullOrEmpty(mintNftRequest.CollectionPublicKey) ? null : new Collection(new PublicKey(mintNftRequest.CollectionPublicKey))
            };

            {
                var finalized=FinalizedSolanaRpc.Wrap(rpcClient,oasisAccount);
                submissionState=finalized.State;
                if (journal != null)
                    submissionState.BeforeSend = signed => RecordSignedMintAsync(journal, signed);
                RequestResult<string> createNftResult = await new MetadataClient(finalized.Client).CreateNFT(
                    ownerAccount: oasisAccount,
                    mintAccount: mintAccount,
                    TokenStandard.NonFungible,
                    tokenMetadata,
                    isMasterEdition: true,
                    isMutable: mintNftRequest.FreezeMetadata != true);

                if(submissionState.SubmissionFailure!=null) throw submissionState.SubmissionFailure;

                if (!createNftResult.WasSuccessful)
                {
                    bool isBalanceError =
                        createNftResult.ErrorData?.Error.Type is TransactionErrorType.InsufficientFundsForFee
                            or TransactionErrorType.InvalidRentPayingAccount;

                    bool isLamportError = createNftResult.ErrorData?.Logs?.Any(log =>
                        log.Contains("insufficient lamports", StringComparison.OrdinalIgnoreCase)) == true;

                    if (isBalanceError || isLamportError)
                        throw new InvalidOperationException($"{createNftResult.Reason}.\n Insufficient SOL to cover the transaction fee or rent.");

                    throw new InvalidOperationException(createNftResult.Reason);
                }
                if(!submissionState.FinalizedSignatures.Contains(createNftResult.Result))
                    throw new InvalidOperationException("Metaplex SDK mint returned no independently finalized native receipt.");

                if (!string.IsNullOrEmpty(mintNftRequest.CollectionPublicKey))
                {
                    if (mintNftRequest.WaitTillNFTVerified == true)
                    {
                        var (txSig, error) = await VerifyCollectionWithRetryAsync(
                            mintNftRequest.CollectionPublicKey,
                            mintAccount.PublicKey.Key,
                            timeout: mintNftRequest.WaitForNFTToVerifyInSeconds.HasValue
                                ? TimeSpan.FromSeconds(mintNftRequest.WaitForNFTToVerifyInSeconds.Value)
                                : null,
                            retryInterval: mintNftRequest.AttemptToVerifyEveryXSeconds.HasValue
                                ? TimeSpan.FromSeconds(mintNftRequest.AttemptToVerifyEveryXSeconds.Value)
                                : null);

                        if (error != null)
                            throw new InvalidOperationException($"NFT minted (mint: {mintAccount.PublicKey.Key}) but collection verification failed: {error}");

                        verifyTransaction = txSig;
                    }
                    else
                    {
                        // Single attempt, no retries — still awaited
                        try
                        {
                            verifyTransaction = await SetAndVerifyCollectionAsync(
                                mintNftRequest.CollectionPublicKey,
                                mintAccount.PublicKey.Key);
                        }
                        catch (Exception ex)
                        {
                            if(NextGenSoftware.OASIS.API.Core.Helpers.NativeMutationReconciliation.IsRequired(ex)) throw;
                            verifyWarning = $"NFT minted successfully but collection verification failed (no retries requested): {ex.Message}. " +
                                            $"You can retry verification manually for mint: {mintAccount.PublicKey.Key}";
                        }
                    }
                }

                var result = SuccessResult(new(mintAccount.PublicKey.Key, Solana, createNftResult.Result, verifyTransaction));

                if (verifyWarning != null)
                    OASISErrorHandling.HandleWarning(ref result, verifyWarning);

                // RevokeTokenAuthorities is intentionally disabled.
                // For standard Metaplex NFTs, CreateMasterEditionV3 (called internally by CreateNFT) transfers
                // the SPL token Mint Authority and Freeze Authority to the Master Edition PDA before we get here.
                // The PDA has no private key, so SetAuthority with our wallet as signer always fails with 0x4
                // OwnerMismatch. RugCheck flagging these as DANGER is a false positive — the Master Edition
                // enforces supply=1 permanently and nobody can mint more. Nothing we can do about this score.
                // if (mintNftRequest.RevokeTokenAuthorities == true)
                // {
                //     try { await RevokeTokenAuthoritiesAsync(mintAccount.PublicKey.Key); }
                //     catch (Exception revokeEx) { OASISErrorHandling.HandleWarning(ref result, $"RevokeTokenAuthorities failed (non-fatal): {revokeEx.Message}"); }
                // }

                // FreezeMetadata is already encoded in the SDK creation instruction's isMutable.

                return result;
            }
        }
        catch (Exception ex)
        {
            var evidence=submissionState?.DescribeFailure(ex) ?? ex;
            var failed = HandleError<MintNftResult>(evidence.Message,evidence);
            if (!earlierMayHaveMinted && submissionState?.SendStarted != true)
                failed.ErrorCode = NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests.NftMintErrorCodes.NothingSent;
            return failed;
        }
    }

    private async Task RecordSignedMintAsync(INftMintJournal journal, byte[] signed)
    {
        // Read after signing, so it is never earlier than the transaction's own expiry.
        var latest = await new SolanaMintRpc(rpcClient).GetLatestBlockhashAsync();
        var recorded = await journal.RecordSignedAsync(new NftMintAttempt
        {
            // The first signature of the wire format: one count byte, then 64 bytes.
            Signature = Solnet.Wallet.Utilities.Encoders.Base58.EncodeData(signed.AsSpan(1, 64).ToArray()),
            SignedTransactionBase64 = Convert.ToBase64String(signed),
            LastValidBlockHeight = latest.LastValidBlockHeight
        });
        if (recorded.IsError)
            throw new InvalidOperationException($"The signed mint could not be recorded, so it was not sent. {recorded.Message}");
    }

    /// <summary>The result of a recorded mint that landed, read from the signed transaction itself.</summary>
    private async Task<OASISResult<MintNftResult>> RecordedMintResultAsync(IMintWeb3NFTRequest request, NftMintAttempt attempt)
    {
        var signed = Convert.FromBase64String(attempt.SignedTransactionBase64);
        var transaction = Solnet.Rpc.Models.Transaction.Deserialize(signed);
        // The stored body must be the transaction that was looked up: same signature, paid for and signed by this server.
        var signature = signed.Length > 1 + 64 * signed[0] && signed[0] > 0 ? signed.AsSpan(1, 64).ToArray() : null;
        if (signature == null || Solnet.Wallet.Utilities.Encoders.Base58.EncodeData(signature) != attempt.Signature
            || transaction.FeePayer?.Key != oasisAccount.PublicKey.Key
            || !oasisAccount.PublicKey.Verify(signed.AsSpan(1 + 64 * signed[0]).ToArray(), signature))
            return HandleError<MintNftResult>($"The recorded mint {attempt.Signature} does not match its transaction, so nothing was delivered.");
        // Keys are the fee payer, then the only other signer: the new mint account.
        var mint = Solnet.Rpc.Models.Message.Deserialize(transaction.CompileMessage()).AccountKeys[1].Key;
        string verifyTransaction = null, warning = null;
        if (!string.IsNullOrEmpty(request.CollectionPublicKey))
        {
            try
            {
                verifyTransaction = await SetAndVerifyCollectionAsync(request.CollectionPublicKey, mint);
            }
            catch (Exception ex) when (!NextGenSoftware.OASIS.API.Core.Helpers.NativeMutationReconciliation.IsRequired(ex))
            {
                warning = $"NFT {mint} was already minted; its collection could not be verified now (it may already be). {ex.Message}";
            }
        }

        var result = SuccessResult(new(mint, Solana, attempt.Signature, verifyTransaction));
        if (warning != null)
            OASISErrorHandling.HandleWarning(ref result, warning);
        return result;
    }

    /// <summary>
    /// Attempts SetAndVerifyCollection every 5 seconds for up to 1 minute by default.
    /// Returns (txSignature, null) on success or (null, errorMessage) on failure.
    /// </summary>
    private async Task<(string TxSignature, string Error)> VerifyCollectionWithRetryAsync(
        string collectionMintAddress,
        string nftMintAddress,
        TimeSpan? timeout = null,
        TimeSpan? retryInterval = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromMinutes(1));
        var interval = retryInterval ?? TimeSpan.FromSeconds(5);
        string lastError = null;
        int attempt = 0;

        while (DateTime.UtcNow < deadline)
        {
            attempt++;
            try
            {
                string txSig = await SetAndVerifyCollectionAsync(collectionMintAddress, nftMintAddress);
                return (txSig, null); // success
            }
            catch (Exception ex)
            {
                if(NextGenSoftware.OASIS.API.Core.Helpers.NativeMutationReconciliation.IsRequired(ex)) throw;
                lastError = $"Attempt {attempt}: {ex.Message}";
                var remaining = deadline - DateTime.UtcNow;
                if (remaining > interval)
                    await Task.Delay(interval);
                else
                    break;
            }
        }

        return (null, $"Gave up after {attempt} attempt(s) over {(timeout ?? TimeSpan.FromMinutes(1)).TotalSeconds}s. Last error: {lastError}");
    }

    public async Task<string> SetAndVerifyCollectionAsync(string collectionMintAddress, string nftMintAddress)
    {
        PublicKey metadataProgram = new("metaqbxxUerdq28cj1RbAWkYQm3ybzjb6a8bt518x1s");
        PublicKey nftMint         = new(nftMintAddress);
        PublicKey collectionMint  = new(collectionMintAddress);

        PublicKey nftMetadataPda             = DeriveMetadataPda(nftMint, metadataProgram);
        PublicKey collectionMetadataPda      = DeriveMetadataPda(collectionMint, metadataProgram);
        PublicKey collectionMasterEditionPda = DeriveMasterEditionPda(collectionMint, metadataProgram);

        // Instruction 32 = SetAndVerifySizedCollectionItem (deployed mpl-token-metadata program enum).
        // Instruction 25 (SetAndVerifyCollection) is blocked for sized collections with error 0x66.
        // Instruction 32 also increments collectionDetails.size, so collectionMetadata must be writable.
        byte[] instructionData = new byte[] { 32 };

        List<AccountMeta> accounts = new()
        {
            AccountMeta.Writable(nftMetadataPda, false),              // 0 NFT metadata
            AccountMeta.Writable(oasisAccount.PublicKey, true),       // 1 collection authority (signer)
            AccountMeta.Writable(oasisAccount.PublicKey, true),       // 2 payer (signer)
            AccountMeta.ReadOnly(oasisAccount.PublicKey, false),      // 3 update authority of NFT + collection
            AccountMeta.ReadOnly(collectionMint, false),              // 4 collection mint
            AccountMeta.Writable(collectionMetadataPda, false),       // 5 collection metadata (writable — increments size)
            AccountMeta.ReadOnly(collectionMasterEditionPda, false),  // 6 collection master edition
        };

        TransactionInstruction verifyInstruction = new()
        {
            ProgramId = metadataProgram.KeyBytes,
            Keys = accounts,
            Data = instructionData
        };

        var blockHash = await rpcClient.GetLatestBlockHashAsync();
        if (!blockHash.WasSuccessful || blockHash.Result?.Value == null)
            throw new Exception($"Failed to get latest blockhash: {blockHash.Reason}");

        byte[] txBytes = new TransactionBuilder()
            .SetRecentBlockHash(blockHash.Result.Value.Blockhash)
            .SetFeePayer(oasisAccount)
            .AddInstruction(verifyInstruction)
            .Build(oasisAccount);

        // Simulate first so we can surface the actual program error logs if it fails
        var simResult = await rpcClient.SimulateTransactionAsync(txBytes);
        if(simResult==null || !simResult.WasSuccessful || simResult.Result?.Value==null)
            throw new InvalidOperationException("SetAndVerifyCollection simulation result is unavailable; no transaction submitted.");
        if (simResult.Result.Value.Error != null)
        {
            string logs = simResult.Result.Value.Logs != null
                ? string.Join(" | ", simResult.Result.Value.Logs)
                : "no logs";
            throw new Exception($"SetAndVerifyCollection simulation failed [ix={string.Join(",", instructionData)} accounts={accounts.Count}]: {simResult.Result.Value.Error} — logs: {logs}");
        }

        return await new NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Repositories.SolanaRepository(
            oasisAccount,rpcClient).SubmitSignedTransactionAsync(txBytes);
    }

    // DISABLED — see comment at call site in MintNftAsync for explanation.
    // private async Task RevokeTokenAuthoritiesAsync(string nftMintAddress) { ... }

    // PDA derivation — seeds: ["metadata", programId, mintPubkey]
    private static PublicKey DeriveMetadataPda(PublicKey mint, PublicKey metadataProgram)
    {
        bool success = PublicKey.TryFindProgramAddress(
            new[]
            {
            System.Text.Encoding.UTF8.GetBytes("metadata"),
            metadataProgram.KeyBytes,
            mint.KeyBytes
            },
            metadataProgram,
            out PublicKey pda,
            out _);

        if (!success) throw new Exception($"Failed to derive metadata PDA for {mint}");
        return pda;
    }

    // PDA derivation — seeds: ["metadata", programId, mintPubkey, "edition"]
    private static PublicKey DeriveMasterEditionPda(PublicKey mint, PublicKey metadataProgram)
    {
        bool success = PublicKey.TryFindProgramAddress(
            new[]
            {
            System.Text.Encoding.UTF8.GetBytes("metadata"),
            metadataProgram.KeyBytes,
            mint.KeyBytes,
            System.Text.Encoding.UTF8.GetBytes("edition")
            },
            metadataProgram,
            out PublicKey pda,
            out _);

        if (!success) throw new Exception($"Failed to derive master edition PDA for {mint}");
        return pda;
    }

    public async Task<OASISResult<CreateCollectionNftResult>> CreateCollectionNftAsync(
        string name, string symbol, string metadataUri, ulong initialSize = 0, bool freezeMetadata = false)
    {
        FinalizedSolanaRpc submissionState=null;
        try
        {
            Account collectionMintAccount = new();

            Metadata tokenMetadata = new()
            {
                name = name,
                symbol = symbol,
                sellerFeeBasisPoints = SellerFeeBasisPoints,
                uri = metadataUri,
                creators = _creators,
                collection = null  // collection NFTs have no parent
            };

            {
                var finalized=FinalizedSolanaRpc.Wrap(rpcClient,oasisAccount);
                submissionState=finalized.State;
                RequestResult<string> createResult = await new MetadataClient(finalized.Client).CreateNFT(
                    ownerAccount: oasisAccount,
                    mintAccount: collectionMintAccount,
                    TokenStandard.NonFungible,
                    tokenMetadata,
                    isMasterEdition: true,
                    isMutable: !freezeMetadata);
                if(submissionState.SubmissionFailure!=null) throw submissionState.SubmissionFailure;

                if (!createResult.WasSuccessful)
                {
                    bool isBalanceError =
                        createResult.ErrorData?.Error.Type is TransactionErrorType.InsufficientFundsForFee
                            or TransactionErrorType.InvalidRentPayingAccount;

                    bool isLamportError = createResult.ErrorData?.Logs?.Any(log =>
                        log.Contains("insufficient lamports", StringComparison.OrdinalIgnoreCase)) == true;

                    if (isBalanceError || isLamportError)
                        throw new InvalidOperationException($"{createResult.Reason}.\n Insufficient SOL to cover the transaction fee or rent.");

                    throw new InvalidOperationException(createResult.Reason);
                }
                if(!submissionState.FinalizedSignatures.Contains(createResult.Result))
                    throw new InvalidOperationException("Metaplex SDK collection mint returned no independently finalized native receipt.");

                // Immediately set collectionDetails so Phantom/DAS API recognises this as a collection parent.
                string setSizeTxHash = await SetCollectionSizeAsync(collectionMintAccount.PublicKey.Key, initialSize);

                return new OASISResult<CreateCollectionNftResult>
                {
                    IsSaved = true,
                    IsError = false,
                    Result = new CreateCollectionNftResult(
                        collectionMintAccount.PublicKey.Key,
                        Solana,
                        createResult.Result,
                        setSizeTxHash)
                };
            }
        }
        catch (Exception ex)
        {
            var evidence=submissionState?.DescribeFailure(ex) ?? ex;
            return HandleError<CreateCollectionNftResult>(evidence.Message,evidence);
        }
    }
}

using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.XRPLOASIS;

/// <summary>
/// Token operations. Tokens are XRPL issued currencies named "CODE.rIssuer": mint issues them from the storage account
/// to a holder that already trusts it, and burn redeems them to their issuer. Lock and unlock apply to native XRP,
/// held in an on-ledger conditional escrow that can only be returned to its owner, once.
/// </summary>
public sealed partial class XRPLOASIS
{
    private static string LockKey(Guid lockId) => "xrpl-lock/" + lockId.ToString("N");

    public OASISResult<ITransactionResponse> MintToken(IMintWeb3TokenRequest request) => MintTokenAsync(request).GetAwaiter().GetResult();

    public Task<OASISResult<ITransactionResponse>> MintTokenAsync(IMintWeb3TokenRequest request) =>
        RunAsync<ITransactionResponse>(nameof(MintTokenAsync), async () =>
        {
            var issuer = Ledger.StorageSigner;
            if (!string.IsNullOrWhiteSpace(request.TokenAddress) && request.TokenAddress != $"{request.Symbol}.{issuer.Address}")
                throw new ArgumentException($"Only tokens issued by the storage account ({issuer.Address}) can be minted.");
            if (string.IsNullOrWhiteSpace(request.ToWalletAddress))
                throw new ArgumentException("ToWalletAddress is required: XRPL tokens exist only on a holder's trust line.");
            var hash = await Ledger.TokenPayAsync(issuer, request.ToWalletAddress, request.Amount, request.Symbol, issuer.Address, default);
            return new TransactionResponse { TransactionResult = hash };
        });

    public OASISResult<ITransactionResponse> BurnToken(IBurnWeb3TokenRequest request) => BurnTokenAsync(request).GetAwaiter().GetResult();

    public Task<OASISResult<ITransactionResponse>> BurnTokenAsync(IBurnWeb3TokenRequest request) =>
        RunAsync<ITransactionResponse>(nameof(BurnTokenAsync), async () =>
        {
            var token = request.TokenAddress?.Split('.');
            if (token is not { Length: 2 })
                throw new ArgumentException("TokenAddress must be \"CODE.rIssuer\".");
            var privateKey = !string.IsNullOrWhiteSpace(request.OwnerPrivateKey)
                ? request.OwnerPrivateKey
                : XrplEd25519Signer.PrivateKeyFromSeed(request.OwnerSeedPhrase);
            var hash = await Ledger.TokenPayAsync(new XrplEd25519Signer(privateKey), token[1], request.Amount, token[0], token[1], default);
            return new TransactionResponse { TransactionResult = hash };
        });

    public OASISResult<ITransactionResponse> LockToken(ILockWeb3TokenRequest request) => LockTokenAsync(request).GetAwaiter().GetResult();

    public Task<OASISResult<ITransactionResponse>> LockTokenAsync(ILockWeb3TokenRequest request) =>
        RunAsync<ITransactionResponse>(nameof(LockTokenAsync), async () =>
        {
            RequireNativeXrp(request.TokenAddress);
            if (request.LockId == Guid.Empty) throw new ArgumentException("LockId is required: it is how the lock is released.");
            var owner = Sender(request.FromWalletPrivateKey, request.FromWalletAddress);
            var drops = Drops(request.Amount);
            var (condition, _) = Ledger.StorageSigner.LockCondition(request.LockId);
            var recorded = await Backend.GetAsync(LockKey(request.LockId));
            if (recorded != null && (recorded != owner.Address || await Ledger.EscrowSequenceAsync(recorded, condition, default) != null))
                throw new InvalidOperationException("This LockId has already been used.");
            // The owner is recorded before the funds move, so a held escrow can always be found again.
            await Backend.PutAsync(LockKey(request.LockId), owner.Address);
            var hash = await Ledger.EscrowCreateAsync(owner, drops, condition, default);
            return new TransactionResponse { TransactionResult = hash };
        });

    public OASISResult<ITransactionResponse> UnlockToken(IUnlockWeb3TokenRequest request) => UnlockTokenAsync(request).GetAwaiter().GetResult();

    public Task<OASISResult<ITransactionResponse>> UnlockTokenAsync(IUnlockWeb3TokenRequest request) =>
        RunAsync<ITransactionResponse>(nameof(UnlockTokenAsync), async () =>
        {
            RequireNativeXrp(request.TokenAddress);
            var owner = await Backend.GetAsync(LockKey(request.LockId))
                ?? throw new InvalidOperationException("No lock is recorded for this LockId.");
            var (condition, fulfillment) = Ledger.StorageSigner.LockCondition(request.LockId);
            var sequence = await Ledger.EscrowSequenceAsync(owner, condition, default)
                ?? throw new InvalidOperationException("No funds are held for this LockId.");
            var hash = await Ledger.EscrowFinishAsync(owner, sequence, condition, fulfillment, default);
            return new TransactionResponse { TransactionResult = hash };
        });

    private static void RequireNativeXrp(string tokenAddress)
    {
        if (!string.IsNullOrWhiteSpace(tokenAddress) && tokenAddress != "XRP")
            throw new ArgumentException("Only native XRP can be locked: leave TokenAddress empty.");
    }
}

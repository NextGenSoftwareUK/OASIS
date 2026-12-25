using System;
using System.Net.Http;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Compression;
using Solnet.Rpc;
using Solnet.Wallet;

namespace NextGenSoftware.OASIS.Providers.TestHarnessSupport;

/// <summary>
/// On a local validator running the real Bubblegum, account compression, noop and MPL-Core programs: mints straight
/// to a buyer (once, however often asked), mints to the OASIS wallet and transfers to the buyer, burns as the buyer,
/// and shows the refusals. Owners are read back through Scripts/Solana/cnft/local-das.mjs, which derives them from
/// the chain. The tree and collection come from Scripts/Solana/cnft/create-tree.mjs.
/// </summary>
public static class CompressedNftRoundTrip
{
    public static async Task RunAsync()
    {
        var rpc = Required("OASIS_CNFT_RPC");
        var oasis = Required("OASIS_CNFT_PUBLIC_KEY");
        var dasUrl = Required("OASIS_CNFT_DAS");
        var settings = new SolanaOASISSettings
        {
            MerkleTree = Required("OASIS_CNFT_TREE"), CoreCollection = Required("OASIS_CNFT_COLLECTION"), DasRpcUrl = dasUrl
        };
        OASISDNAManager.OASISDNA = new OASISDNA
        {
            OASIS = new API.DNA.OASIS
            {
                StorageProviders = new StorageProviderSettings
                {
                    SolanaOASIS = settings
                }
            }
        };

        var provider = new SolanaOASIS(rpc, Required("OASIS_CNFT_PRIVATE_KEY"), oasis);
        Check(await provider.ActivateProviderAsync(), "activate");

        var buyer = new Account();
        var request = Mint(buyer.PublicKey.Key);
        var first = await provider.MintNFTAsync(request);
        if (first.IsError) await DescribeAsync(rpc, ((Journal)request.MintJournal).PriorAttempt);
        var minted = Check(first, "mint");
        var repeated = Check(await provider.MintNFTAsync(request), "repeat");
        if (minted.Result.TransactionResult != repeated.Result.TransactionResult
            || minted.Result.Web3NFT.NFTTokenAddress != repeated.Result.Web3NFT.NFTTokenAddress)
            throw new InvalidOperationException("Repeating the request minted a second NFT.");

        var das = new DasClient(new HttpClient(), dasUrl);
        var direct = minted.Result.Web3NFT.NFTTokenAddress;
        await OwnedBy(das, direct, buyer.PublicKey.Key, "minted straight to the buyer");
        if (buyer.PublicKey.Key == oasis || (await das.GetAssetAsync(direct)).Owner == oasis)
            throw new InvalidOperationException("The NFT minted to a buyer must not be the OASIS wallet's.");

        // A missing or invalid buyer is refused before anything is sent: the tree's mint count does not move.
        var mintedSoFar = await TreeMintedAsync(rpc, settings.MerkleTree);
        foreach (var address in new[] { null, "", "not-an-address" })
        {
            var refused = await provider.MintNFTAsync(Mint(address));
            if (!refused.IsError || !refused.Message.Contains("Nothing was sent"))
                throw new InvalidOperationException($"A mint to '{address}' must be refused: {refused.Message}");
        }
        if (await TreeMintedAsync(rpc, settings.MerkleTree) != mintedSoFar)
            throw new InvalidOperationException("A refused mint still minted.");

        // The chain accepts the mint and the reply is lost: the retry reads the journalled transaction and mints nothing more.
        var lossy = Mint(buyer.PublicKey.Key);
        var journal = (Journal)lossy.MintJournal;
        var losing = new CompressedMintService(new LostReplyRpc(new SolanaMintRpc(ClientFactory.GetClient(rpc))),
            new Account(Required("OASIS_CNFT_PRIVATE_KEY"), oasis), () => settings) { ConfirmTimeout = TimeSpan.Zero };
        var lost = await losing.MintAsync(lossy);
        if (!lost.IsError || lost.ErrorCode != CompressedMintService.ReconcileErrorCode)
            throw new InvalidOperationException($"A mint whose reply was lost must say its outcome is unknown: {lost.Message}");
        var retry = Mint(buyer.PublicKey.Key);
        retry.MintJournal = journal;
        var recovered = Check(await provider.MintNFTAsync(retry), "retry after the lost reply");
        if (recovered.Result.TransactionResult != journal.PriorAttempt.Signature
            || await TreeMintedAsync(rpc, settings.MerkleTree) != mintedSoFar + 1)
            throw new InvalidOperationException("The retry after a lost reply did not leave exactly one NFT.");

        // Mint to the OASIS wallet, then transfer to the buyer.
        var held = Check(await provider.MintNFTAsync(Mint(oasis)), "mint to the OASIS wallet").Result.Web3NFT.NFTTokenAddress;
        await OwnedBy(das, held, oasis, "minted to the OASIS wallet");
        Check(await provider.SendNFTAsync(Send(oasis, buyer.PublicKey.Key, held)), "transfer");
        await OwnedBy(das, held, buyer.PublicKey.Key, "transferred to the buyer");

        // A transfer that cannot be made says so, names the asset and moves nothing.
        Refused(await provider.SendNFTAsync(Send(oasis, new Account().PublicKey.Key, held)), held, "transfer by a former owner");
        Refused(await provider.BurnNFTAsync(Burn(held, null)), held, "burn by someone who is not the owner");
        await OwnedBy(das, held, buyer.PublicKey.Key, "still the buyer's after the refusals");

        var funded = await ClientFactory.GetClient(rpc).RequestAirdropAsync(buyer.PublicKey.Key, 1_000_000_000);
        if (!funded.WasSuccessful) throw new InvalidOperationException($"Airdrop failed: {funded.Reason}");
        var balance = 0UL;
        for (var i = 0; i < 60 && balance == 0; i++)
        {
            await Task.Delay(1000);
            balance = (await ClientFactory.GetClient(rpc).GetBalanceAsync(buyer.PublicKey.Key)).Result?.Value ?? 0;
        }

        // The program only accepts this signature if the tree on chain says the buyer owns the leaf.
        Check(await provider.BurnNFTAsync(Burn(held, buyer)), "burn");
        if (!(await das.GetAssetAsync(held)).Burnt)
            throw new InvalidOperationException("The burnt NFT is still in the tree.");
        Refused(await provider.BurnNFTAsync(Burn(held, buyer)), held, "second burn");

        // Compressed asked for without a tree: an error, never a token mint instead.
        var tree = settings.MerkleTree;
        settings.MerkleTree = "";
        var unset = await provider.MintNFTAsync(Mint(buyer.PublicKey.Key));
        settings.MerkleTree = tree;
        if (!unset.IsError || !unset.Message.Contains("not set up"))
            throw new InvalidOperationException($"A compressed mint without a tree must fail: {unset.Message}");

        Console.WriteLine($"Compressed NFTs {direct} and {held}: minted, transferred, read back and burnt.");
    }

    /// <summary>What the node says about a mint that did not confirm, so a failed run shows why.</summary>
    private static async Task DescribeAsync(string rpc, NftMintAttempt attempt)
    {
        if (attempt == null) return;
        var chain = new SolanaMintRpc(ClientFactory.GetClient(rpc));
        try
        {
            var block = await chain.GetFinalizedBlockAsync();
            var status = await chain.GetSignatureStatusAsync(attempt.Signature);
            Console.WriteLine($"Mint {attempt.Signature}: found {status.Found}, finalized {status.Finalized}, error {status.Error}, " +
                $"status slot {status.Slot}, finalized slot {block.Slot}, block height {block.Height}, last valid {attempt.LastValidBlockHeight}.");
        }
        catch (Exception e)
        {
            Console.WriteLine($"Mint {attempt.Signature}: the node could not be read: {e.Message}");
        }
    }

    private static MintWeb3NFTRequest Mint(string to) => new()
    {
        Title = "OASIS compressed NFT", Symbol = "OASISNFT", JSONMetaDataURL = "https://example.invalid/n.json",
        SendToAddressAfterMinting = to, Compressed = true, MintJournal = new Journal()
    };

    private static SendWeb3NFTRequest Send(string from, string to, string asset) =>
        new() { FromWalletAddress = from, ToWalletAddress = to, TokenAddress = asset, Amount = 1 };

    private static BurnWeb3NFTRequest Burn(string asset, Account owner) => new()
    {
        NFTTokenAddress = asset, OwnerPrivateKey = owner?.PrivateKey.Key ?? "",
        OwnerPublicKey = owner?.PublicKey.Key ?? "", OwnerSeedPhrase = ""
    };

    private static async Task<ulong> TreeMintedAsync(string rpc, string tree)
    {
        var chain = new SolanaMintRpc(ClientFactory.GetClient(rpc));
        return BubblegumV2.ReadTreeConfig(await chain.GetAccountDataAsync(BubblegumV2.TreeConfigAddress(new PublicKey(tree)))).Minted;
    }

    private static async Task OwnedBy(DasClient das, string asset, string owner, string when)
    {
        var actual = (await das.GetAssetAsync(asset)).Owner;
        if (actual != owner) throw new InvalidOperationException($"{asset} {when}: owner is {actual}, expected {owner}.");
        Console.WriteLine($"{asset} {when}: owner {actual}.");
    }

    private static void Refused<T>(OASISResult<T> result, string asset, string what)
    {
        if (!result.IsError || !result.Message.Contains(asset))
            throw new InvalidOperationException($"The {what} must be refused naming the asset: {result.Message}");
    }

    private static OASISResult<T> Check<T>(OASISResult<T> result, string what) =>
        result.IsError ? throw new InvalidOperationException($"Compressed NFT {what} failed: {result.Message}") : result;

    private static string Required(string name) =>
        Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"{name} is required.");

    /// <summary>The real node, except that nothing is heard back about a transaction it was sent.</summary>
    private sealed class LostReplyRpc(ISolanaMintRpc node) : ISolanaMintRpc
    {
        public Task<byte[]> GetAccountDataAsync(PublicKey account) => node.GetAccountDataAsync(account);
        public Task<bool> AccountExistsAsync(PublicKey account) => node.AccountExistsAsync(account);
        public Task<(string Blockhash, ulong LastValidBlockHeight)> GetLatestBlockhashAsync() => node.GetLatestBlockhashAsync();
        public Task<string> SendAsync(byte[] transaction) => node.SendAsync(transaction);
        public Task<(bool Found, bool Finalized, string Error, ulong Slot)> GetSignatureStatusAsync(string signature) =>
            throw new InvalidOperationException("The reply was lost.");
        public Task<(ulong Height, ulong Slot)> GetFinalizedBlockAsync() => node.GetFinalizedBlockAsync();
        public Task<System.Collections.Generic.IReadOnlyList<byte[]>> GetNoopInstructionDataAsync(string signature) =>
            node.GetNoopInstructionDataAsync(signature);
    }

    private sealed class Journal : INftMintJournal
    {
        public NftMintAttempt PriorAttempt { get; private set; }

        public Task<OASISResult<bool>> RecordSignedAsync(NftMintAttempt attempt)
        {
            PriorAttempt = attempt;
            return Task.FromResult(new OASISResult<bool>(true));
        }
    }
}

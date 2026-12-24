using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS;
using NextGenSoftware.OASIS.Common;
using Solnet.Wallet;

namespace NextGenSoftware.OASIS.Providers.TestHarnessSupport;

/// <summary>
/// Mints one compressed NFT to a fresh wallet on a local validator running the real Bubblegum, account compression,
/// noop and MPL-Core programs, then repeats the request to show it is not minted twice. The tree and collection come
/// from Scripts/Solana/cnft/create-tree.mjs.
/// </summary>
public static class CompressedNftRoundTrip
{
    public static async Task RunAsync()
    {
        var rpc = Required("OASIS_CNFT_RPC");
        OASISDNAManager.OASISDNA = new OASISDNA
        {
            OASIS = new API.DNA.OASIS
            {
                StorageProviders = new StorageProviderSettings
                {
                    SolanaOASIS = new SolanaOASISSettings { MerkleTree = Required("OASIS_CNFT_TREE"), CoreCollection = Required("OASIS_CNFT_COLLECTION") }
                }
            }
        };

        var provider = new SolanaOASIS(rpc, Required("OASIS_CNFT_PRIVATE_KEY"), Required("OASIS_CNFT_PUBLIC_KEY"));
        Check(await provider.ActivateProviderAsync(), "activate");

        var request = new MintWeb3NFTRequest
        {
            Title = "OASIS compressed NFT", Symbol = "OASISNFT", JSONMetaDataURL = "https://example.invalid/n.json",
            SendToAddressAfterMinting = new Account().PublicKey.Key, Compressed = true, MintJournal = new Journal()
        };
        var minted = Check(await provider.MintNFTAsync(request), "mint");
        var repeated = Check(await provider.MintNFTAsync(request), "repeat");
        if (minted.Result.TransactionResult != repeated.Result.TransactionResult
            || minted.Result.Web3NFT.NFTTokenAddress != repeated.Result.Web3NFT.NFTTokenAddress)
            throw new InvalidOperationException("Repeating the request minted a second NFT.");

        Console.WriteLine($"Compressed NFT {minted.Result.Web3NFT.NFTTokenAddress} minted in {minted.Result.TransactionResult}.");
    }

    private static OASISResult<T> Check<T>(OASISResult<T> result, string what) =>
        result.IsError ? throw new InvalidOperationException($"Compressed NFT {what} failed: {result.Message}") : result;

    private static string Required(string name) =>
        Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"{name} is required.");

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

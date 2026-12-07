using System;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Providers.LayerZeroV2OASIS;
using NextGenSoftware.OASIS.API.Providers.WormholeOASIS;

namespace NextGenSoftware.OASIS.Providers.Shared.CrossChain.TestSupport;

/// <summary>
/// The ICrossChainTracker contract held by real implementations against their public indexers (no key): blank input is an
/// error, listed transfers are identified, and a listed transfer is found again by its source transaction.
/// Signed: Tess (Claude).
/// </summary>
public static class TrackerContract
{
    // Wallets with permanent history on each indexer.
    private static readonly (ICrossChainTracker Tracker, string Wallet)[] Trackers =
    {
        (new WormholeOASIS(), "0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045"),
        (new LayerZeroV2OASIS(), "0x8eaa9a91e3b955265daec069e7ef4fd090bb5fdc")
    };

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Cross-chain tracker check failed: " + what);
    }

    public static async Task RunAsync(Action<string> report)
    {
        foreach (var (tracker, wallet) in Trackers)
        {
            var name = tracker.GetType().Name;
            Check((await tracker.GetTransfersByAddressAsync(" ")).IsError, name + " accepts a blank address");
            Check((await tracker.GetTransfersBySourceTxAsync("")).IsError, name + " accepts a blank transaction");

            var listed = await tracker.GetTransfersByAddressAsync(wallet, 10);
            Check(!listed.IsError && listed.Result is { Count: > 0 }, name + " lists no transfers: " + listed.Message);
            Check(listed.Result.All(t => !string.IsNullOrEmpty(t.Id) && !string.IsNullOrEmpty(t.Protocol)), name + " returns unidentified transfers");

            var sample = listed.Result.FirstOrDefault(t => !string.IsNullOrEmpty(t.SourceTxHash));
            Check(sample != null, name + " lists no source transaction");
            var found = await tracker.GetTransfersBySourceTxAsync(sample!.SourceTxHash);
            Check(!found.IsError && found.Result.Any(t => t.Id == sample.Id), name + " does not find a listed transfer by its source transaction: " + found.Message);
            report($"{name}: {listed.Result.Count} transfer(s)");
        }
    }
}

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Repositories;

public partial class SolanaRepository
{
    /// <summary>
    /// Writes readable text as one memo and waits until it is finalized. The record scans skip memos that are not storage frames,
    /// so an anchor is never taken for a holon.
    /// </summary>
    internal async Task<string> WriteTextMemoAsync(string text)
    {
        var packet = BuildStorageMemo(text, await GetWritableBlockHashAsync());
        RequirePacketSize(packet);
        return await SubmitAndObserveStorageMemoAsync(packet, text);
    }

    /// <summary>The text of a finalized memo this account wrote, or null when the chain has no such transaction or it failed.</summary>
    internal async Task<string> ReadTextMemoAsync(string signature)
    {
        var transaction = await transactionReader(signature);
        if (transaction == null || transaction.Meta?.Error != null) return null;
        return new UTF8Encoding(false, true).GetString(ValidateStoredTransaction(transaction, signature, oasisAccount.PublicKey.Key));
    }
}

namespace NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.Entities.DTOs.Transaction
{
    /// <summary>What the chain did with a transaction: "executed", "soft_fail", "hard_fail", "delayed" or "expired", and the block it is in.</summary>
    public sealed record TransactionReceiptDto(string Id, string Status, long BlockNumber);
}

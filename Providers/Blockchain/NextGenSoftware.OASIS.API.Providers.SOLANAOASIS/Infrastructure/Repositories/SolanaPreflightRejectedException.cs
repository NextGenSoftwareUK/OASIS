using System;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Repositories;

/// <summary>The node refused a transaction in preflight and did not send it.</summary>
public sealed class SolanaPreflightRejectedException(string reason)
    : InvalidOperationException("The node rejected the transaction before sending it: " + reason)
{
    public string Reason { get; } = reason;
}

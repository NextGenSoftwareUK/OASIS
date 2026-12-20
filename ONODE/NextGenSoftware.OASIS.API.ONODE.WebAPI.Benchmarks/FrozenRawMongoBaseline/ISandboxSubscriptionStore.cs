// FROZEN BASELINE: copy of ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/Subscription/ISandboxSubscriptionStore.cs at commit 7d394d8166 (last raw-MongoDB billing code, before the holon ledger port). Namespace and class names are the only edits.
// Used ONLY by the holon billing benchmark as the 'old' side of the comparison. Never reference from production code; do not edit.
using System;
using System.Threading;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks.FrozenRawMongoBaseline;

/// <summary>Host-only lifecycle on the existing billing authority, never a caller-selected plan.</summary>
public interface ISandboxSubscriptionStore
{
    Task CreateSandboxSubscriptionAsync(string avatarId, DateTime createdUtc, DateTime expiresUtc, CancellationToken token);
    Task<SandboxSubscriptionSweep> RetireSandboxSubscriptionsAsync(int maximumRecords, CancellationToken token);
}

public sealed record SandboxSubscriptionSweep(int Removed, int Deferred);

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.UpstashOASIS;

public partial class UpstashOASIS : ICosmicStorageIdentityProvider, ICommittedHolonReplicaReceiptStorageProvider
{
    private const Core.Enums.ProviderType ReplicaAuthority = Core.Enums.ProviderType.UpstashOASIS;
    private string ReplicaIdentityKey => KeyPrefix + "replica/store-identity";
    private string ReplicaReceiptKey(Guid operation) => KeyPrefix + "replica/receipt/" + operation.ToString("N");
    private IConditionalKeyValueBackend ReplicaObservations => (IConditionalKeyValueBackend)_private;

    public async Task<OASISResult<CosmicStorageIdentity>> CaptureStorageIdentityAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsProviderActivated)
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_STORAGE_IDENTITY_NOT_READY",
                Message = "Activate Upstash before enrolling its database for replica delivery." };

        try
        {
            var observation = await ReplicaObservations.ReadObservedAsync(ReplicaIdentityKey, cancellationToken).ConfigureAwait(false);
            if (observation == null)
            {
                var id = Guid.NewGuid().ToString("D");
                await _private.ApplyAtomicChangesAsync(new[]
                {
                    new AtomicKeyValueChange(ReplicaIdentityKey, null, AtomicKeyValueAction.Put, id)
                }, cancellationToken).ConfigureAwait(false);
                observation = await ReplicaObservations.ReadObservedAsync(ReplicaIdentityKey, cancellationToken).ConfigureAwait(false);
            }
            return new(ReplicaIdentity(observation));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception cause)
        {
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_STORAGE_IDENTITY_CAPTURE_FAILED",
                Exception = cause, Message = "The Upstash store identity could not be captured." };
        }
    }

    public async Task<OASISResult<CommittedHolonReplicaReceiptEvidence>> ReadCommittedHolonReplicaReceiptAsync(
        CommittedHolonReplicaReceiptReadRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request == null || request.ExpectedStorage.Authority != ReplicaAuthority)
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_REPLICA_RECEIPT_OPTIONS_INVALID",
                Message = "An exact Upstash replica receipt intent and binding are required." };
        try
        {
            if (!IsProviderActivated)
                throw new InvalidOperationException("Activate Upstash before inspecting replica receipts.");
            var plan = CommittedHolonReplicaReceiptProjection.Prepare(request);
            var identity = await ReplicaObservations.ReadObservedAsync(ReplicaIdentityKey, cancellationToken).ConfigureAwait(false);
            if (ReplicaIdentity(identity).BindingFingerprint != request.ExpectedStorage.BindingFingerprint)
                return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_REPLICA_RECEIPT_STORAGE_MISMATCH",
                    Message = "The Upstash database differs from the reviewed replica store." };

            var key = ReplicaReceiptKey(plan.OperationId);
            var receipt = await ReplicaObservations.ReadObservedAsync(key, cancellationToken).ConfigureAwait(false);
            var consistent = await _private.ApplyAtomicChangesAsync(new[]
            {
                new AtomicKeyValueChange(ReplicaIdentityKey, identity!.Revision, AtomicKeyValueAction.Check),
                new AtomicKeyValueChange(key, receipt?.Revision, AtomicKeyValueAction.Check)
            }, cancellationToken).ConfigureAwait(false);
            if (!consistent)
                throw new InvalidDataException("The Upstash replica binding or receipt changed while being observed.");

            var persisted = receipt == null ? null : DecodeReplicaReceipt(receipt.Value);
            var evidence = CommittedHolonReplicaReceiptProjection.Project(request, plan,
                persisted?.Fingerprint, persisted?.Result, HolonReplicaHeadReadConsistency.NativeSnapshot);
            return new(evidence) { IsLoaded = true };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception cause)
        {
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_REPLICA_RECEIPT_UNVERIFIED",
                Exception = cause, Message = "The Upstash replica receipt could not be verified." };
        }
    }

    private CosmicStorageIdentity ReplicaIdentity(KeyValueObservation? observation)
    {
        if (observation == null || !Guid.TryParseExact(observation.Value, "D", out var id) || id == Guid.Empty)
            throw new InvalidDataException("The Upstash native store identity is missing or invalid.");
        return new(ReplicaAuthority, Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(NativeBackend.StorageEndpoint))), id);
    }

    private static UpstashReplicaReceipt DecodeReplicaReceipt(string value)
        => System.Text.Json.JsonSerializer.Deserialize<UpstashReplicaReceipt>(value)
            ?? throw new InvalidDataException("The Upstash native replica receipt is invalid.");

    private sealed record UpstashReplicaReceipt(string Fingerprint, string Result);
}

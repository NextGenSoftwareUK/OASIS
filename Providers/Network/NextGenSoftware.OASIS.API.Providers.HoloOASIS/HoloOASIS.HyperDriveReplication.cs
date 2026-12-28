using NextGenSoftware.Holochain.HoloNET.Client;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MessagePack;
using NextGenSoftware.Holochain.HoloNET.Client.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.Common;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests")]

namespace NextGenSoftware.OASIS.API.Providers.HoloOASIS
{
    public partial class HoloOASIS
    {
        private const string HYPERDRIVE_ZOME = "oasis";
        private const string APPLY_HYPERDRIVE_MUTATION = "apply_hyperdrive_mutation";
        private const string GET_HYPERDRIVE_MUTATION = "get_hyperdrive_mutation";

        /// <summary>
        /// One write at a time: every instance writes to one agent's source chain, and Holochain rejects a write whose chain
        /// moved while it was being made, so two at once would lose one of them.
        /// </summary>
        internal static readonly SemaphoreSlim SourceChain = new(1, 1);

        /// <summary>The longest a write waits for its turn: longer than one stuck call, which HoloNET gives up on after 60 s.</summary>
        internal static TimeSpan SourceChainWait { get; set; } = TimeSpan.FromSeconds(90);    // shortened only by tests
        internal static string SourceChainBusy =>
            $"Nothing was saved to HoloOASIS: earlier writes were still running after {SourceChainWait.TotalSeconds:0.#} seconds. Try again shortly.";

        public string ReplicationTargetId => "HoloOASIS";

        /// <summary>
        /// Called before this provider changes anything, with the record's id (empty when it is not known) and whether it is a
        /// delete. The host of a conductor uses it to record that the conductor's state now holds data. Throwing refuses the change.
        /// </summary>
        public static Action<Guid, bool> BeforeWrite { get; set; }

        public async Task<OASISResult<bool>> ApplyReplicatedMutationAsync(HostedSyncFanOutItem item,
            CancellationToken cancellationToken)
        {
            var result = new OASISResult<bool>();
            try
            {
                if (item == null || item.OperationId == Guid.Empty || item.AvatarId == Guid.Empty ||
                    item.EntityId == Guid.Empty || item.VersionId == Guid.Empty ||
                    string.IsNullOrWhiteSpace(item.EntityType))
                    throw new ArgumentException("A complete hosted fan-out item is required.", nameof(item));
                if (item.Kind != SyncOperationKind.Upsert && item.Kind != SyncOperationKind.Delete)
                    throw new ArgumentException("Only entity upserts and deletes can be replicated.", nameof(item));
                if (item.Kind == SyncOperationKind.Upsert && string.IsNullOrWhiteSpace(item.PayloadJson))
                    throw new ArgumentException("A replicated upsert requires a payload.", nameof(item));
                cancellationToken.ThrowIfCancellationRequested();

                if (!IsProviderActivated)
                {
                    var activation = await ActivateProviderAsync().ConfigureAwait(false);
                    if (activation == null || activation.IsError || !activation.Result)
                    {
                        OASISErrorHandling.HandleError(ref result,
                            activation?.Message ?? "HoloOASIS could not be activated for replication.",
                            activation?.Exception);
                        result.ErrorCode = activation?.ErrorCode ?? "HOLO_HYPERDRIVE_ACTIVATION_FAILED";
                        return result;
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();
                // Before anything is sent: without a usable key this throws and the delivery fails.
                // The entry has an id only this node can work out, so nobody else can take it first and a retry finds it again.
                var operationIds = HostedOperationIds(item.OperationId);
                var operationId = operationIds[0];
                var sealedPayload = SealPayload(item, operationId);
                foreach (var earlier in operationIds.Skip(1))       // delivered before a key change
                    if (await FindDeliveredAsync(item, earlier).ConfigureAwait(false) != null)
                        return new OASISResult<bool>(true) { IsSaved = true, Message = "Holochain already holds this HyperDrive mutation." };
                BeforeWrite?.Invoke(item.EntityId, item.Kind == SyncOperationKind.Delete);
                ZomeFunctionCallBackEventArgs response;
                if (!await SourceChain.WaitAsync(SourceChainWait, cancellationToken).ConfigureAwait(false))
                    throw new TimeoutException(SourceChainBusy);
                try
                {
                    response = await HoloNETClientAppAgent.CallZomeFunctionAsync(HYPERDRIVE_ZOME,
                        APPLY_HYPERDRIVE_MUTATION, new
                        {
                            operation_id = operationId.ToString("D"),
                            avatar_id = item.AvatarId.ToString("D"),
                            entity_id = item.EntityId.ToString("D"),
                            entity_type = item.EntityType,
                            kind = (byte)item.Kind,
                            version_id = item.VersionId.ToString("D"),
                            payload_json = sealedPayload
                        }).ConfigureAwait(false);
                }
                finally
                {
                    SourceChain.Release();
                }
                cancellationToken.ThrowIfCancellationRequested();
                if (response == null || response.IsError)
                {
                    // Sealing gives different bytes each time, so the zome refuses a retry of a write whose reply was lost.
                    // The mutation it already holds settles whether that write was this one.
                    response = await FindDeliveredAsync(item, operationId).ConfigureAwait(false) ?? response;
                }
                if (response == null || response.IsError)
                {
                    OASISErrorHandling.HandleError(ref result,
                        response?.Message ?? "The Holochain HyperDrive zome returned no response.",
                        response?.Exception);
                    result.ErrorCode = "HOLO_HYPERDRIVE_REPLICATION_FAILED";
                    return result;
                }
                var receipt = response.Records?.Count == 1 ? response.Records[0] : null;
                if (!ReceiptMatchesMutation(receipt, item, operationId))
                {
                    OASISErrorHandling.HandleError(ref result,
                        "Holochain did not return the native receipt for the submitted mutation.");
                    result.ErrorCode = "HOLO_HYPERDRIVE_RECEIPT_INVALID";
                    return result;
                }

                result.Result = true;
                result.IsSaved = true;
                result.Message = "The HyperDrive mutation was durably applied by Holochain.";
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result,
                    $"The HyperDrive mutation was not applied by Holochain. Reason: {ex.Message}", ex);
                result.ErrorCode = "HOLO_HYPERDRIVE_REPLICATION_FAILED";
            }
            return result;
        }

        /// <summary>The ids an operation is stored under, one for each key this node holds, the current key's first.</summary>
        internal IReadOnlyList<Guid> HostedOperationIds(Guid operationId) =>
            Sealer().DerivedIds("Mutation", "operation_id", operationId);

        private async Task<ZomeFunctionCallBackEventArgs> FindDeliveredAsync(HostedSyncFanOutItem item, Guid operationId)
        {
            var stored = await HoloNETClientAppAgent.CallZomeFunctionAsync(HYPERDRIVE_ZOME,
                GET_HYPERDRIVE_MUTATION, operationId.ToString("D")).ConfigureAwait(false);
            return stored is { IsError: false } && stored.Records?.Count == 1 &&
                ReceiptMatchesMutation(stored.Records[0], item, operationId) ? stored : null;
        }

        private string SealPayload(HostedSyncFanOutItem item, Guid operationId)
        {
            if (item.PayloadJson == null)
                return null;
            return Sealer().Seal(PayloadRecordType(item), operationId, "payload_json", item.PayloadJson);
        }

        private bool PayloadMatches(JsonElement entry, HostedSyncFanOutItem item, Guid operationId)
        {
            if (item.PayloadJson == null)
                return ReceiptTextMatches(entry, "payload_json", null);
            if (!entry.TryGetProperty("payload_json", out var value) || value.ValueKind != JsonValueKind.String)
                return false;
            try
            {
                return string.Equals(item.PayloadJson, Sealer().Open(PayloadRecordType(item),
                    operationId, "payload_json", value.GetString()), StringComparison.Ordinal);
            }
            catch (System.Security.Cryptography.CryptographicException) { return false; }
        }

        private static string PayloadRecordType(HostedSyncFanOutItem item) => "Mutation-" + item.EntityType;

        private Core.Security.SharedStoreSealer Sealer() =>
            new Core.Security.SharedStoreSealer("HoloOASIS", _oasisDNA?.OASIS?.Security?.HolonDataEncryption?.Rijndael256Key,
                _oasisDNA?.OASIS?.Security?.HolonDataEncryption?.PreviousRijndael256Keys);

        /// <summary>Whether the DNA names a key at all. One that cannot be used still counts, so it is refused and not taken for none.</summary>
        private bool HasSealingKey()
        {
            var keys = _oasisDNA?.OASIS?.Security?.HolonDataEncryption;
            return !string.IsNullOrWhiteSpace(keys?.Rijndael256Key) ||
                keys?.PreviousRijndael256Keys?.Any(key => !string.IsNullOrWhiteSpace(key)) == true;
        }

        /// <summary>Whether this node's own agent, or one the DNA names as trusted, wrote the record.</summary>
        private bool IsOwnRecord(IRecord record)
        {
            if (string.IsNullOrWhiteSpace(record?.Author)) return false;
            return string.Equals(record.Author, HoloNETClientAppAgent?.HoloNETDNA?.AgentPubKey, StringComparison.Ordinal) ||
                _oasisDNA?.OASIS?.StorageProviders?.HoloOASIS?.TrustedAgentKeys?
                    .Any(key => string.Equals(key?.Trim(), record.Author, StringComparison.Ordinal)) == true;
        }

        private bool ReceiptMatchesMutation(IRecord receipt, HostedSyncFanOutItem item, Guid operationId)
        {
            // A delete carries nothing sealed, so who wrote the receipt is what shows it is this node's.
            if (string.IsNullOrWhiteSpace(receipt?.ActionHash) || receipt.Bytes is not { Length: > 0 } || !IsOwnRecord(receipt))
                return false;

            try
            {
                // Use the native entry so a null payload cannot match a JSON string containing "null".
                var options = MessagePackSerializerOptions.Standard.WithSecurity(MessagePackSecurity.UntrustedData);
                using var document = JsonDocument.Parse(MessagePackSerializer.ConvertToJson(receipt.Bytes, options));
                var entry = document.RootElement;
                return entry.ValueKind == JsonValueKind.Object &&
                    ReceiptTextMatches(entry, "operation_id", operationId.ToString("D")) &&
                    ReceiptTextMatches(entry, "avatar_id", item.AvatarId.ToString("D")) &&
                    ReceiptTextMatches(entry, "entity_id", item.EntityId.ToString("D")) &&
                    ReceiptTextMatches(entry, "entity_type", item.EntityType) &&
                    ReceiptTextMatches(entry, "version_id", item.VersionId.ToString("D")) &&
                    entry.TryGetProperty("kind", out var kind) && kind.ValueKind == JsonValueKind.Number &&
                    kind.TryGetByte(out var operation) && operation == (byte)item.Kind &&
                    PayloadMatches(entry, item, operationId);
            }
            catch (MessagePackSerializationException) { return false; }
            catch (JsonException) { return false; }
        }

        private static bool ReceiptTextMatches(JsonElement entry, string key, string expected)
        {
            if (!entry.TryGetProperty(key, out var value))
                return false;

            return expected == null
                ? value.ValueKind == JsonValueKind.Null
                : value.ValueKind == JsonValueKind.String && string.Equals(value.GetString(), expected, StringComparison.Ordinal);
        }
    }
}

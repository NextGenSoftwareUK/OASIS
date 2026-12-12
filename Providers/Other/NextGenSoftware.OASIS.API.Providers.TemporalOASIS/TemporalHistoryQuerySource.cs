using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.TemporalOASIS
{
    /// <summary>Read-only native CQL over chosen events (by event id) of one Temporal workflow run's history.</summary>
    public sealed class TemporalHistoryQuerySource : PublicRecordQuerySource
    {
        private readonly NativeConnection connection;
        private readonly TemporalNativeDataReader reader = new TemporalNativeDataReader();

        public TemporalHistoryQuerySource(NativeConnection connection, Guid sourceOwner, IEnumerable<string> eventIds)
            : base(global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType.TemporalOASIS, sourceOwner, "temporal-workflow-events", eventIds, null)
            => this.connection = connection ?? throw new ArgumentNullException(nameof(connection));

        protected override async Task<IReadOnlyDictionary<string, object>> ReadRecordAsync(string key, CancellationToken cancellationToken)
        {
            if (!long.TryParse(key, out var eventId))
                throw new ArgumentException("A Temporal catalogue key is an event id.");
            var found = await reader.QueryNativeRecordsAsync("workflow-events", "eventId", eventId,
                new[] { "eventId", "eventType", "eventTime", "workflowId", "runId" }, 2, connection, cancellationToken);
            if (found.IsError || found.Result.Count != 1)
                throw new InvalidDataException("Temporal did not return event " + key + ". " + found.Message);
            return found.Result.Single().Fields.ToDictionary(field => field.Key, field => field.Value);
        }
    }
}

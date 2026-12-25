using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.PgVectorOASIS
{
    /// <summary>Atomic optimistic concurrency, unit of work, unique keys and recovery over the pgvector JSONB
    /// document table, using the engine shared with PostgreSQLOASIS.</summary>
    public partial class PgVectorOASIS : NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore, IConditionalHolonStorageProvider, IConditionalHolonUnitOfWorkStorageProvider,
        ICosmicUniqueKeyStorageProvider, IConditionalHolonWriteRecoveryStorageProvider
    {
        private PostgresConditionalEngine? _conditionalEngine;
        private PostgresConditionalEngine Conditional => _conditionalEngine ??= new(new ConditionalRows(this));

        public OASISResult<IEnumerable<IHolon>> ExecuteConditionalHolonWrite(ConditionalHolonWriteRequest request)
            => ExecuteConditionalHolonWriteAsync(request).GetAwaiter().GetResult();

        public Task<OASISResult<IEnumerable<IHolon>>> ExecuteConditionalHolonWriteAsync(
            ConditionalHolonWriteRequest request, CancellationToken cancellationToken = default)
            => Conditional.ExecuteWriteAsync(request, cancellationToken);

        public Task<OASISResult<IEnumerable<IHolon>>> ExecuteConditionalHolonUnitOfWorkAsync(
            ConditionalHolonUnitOfWorkRequest request, CancellationToken cancellationToken = default)
            => Conditional.ExecuteUnitOfWorkAsync(request, cancellationToken);

        public Task<OASISResult<Guid>> FindUniqueKeyHolderAsync(string scope, string value, CancellationToken cancellationToken = default)
            => Conditional.FindUniqueKeyHolderAsync(scope, value, cancellationToken);

        public Task<OASISResult<ConditionalHolonWriteOutcome>> ReadConditionalHolonWriteOutcomeAsync(
            ConditionalHolonWriteRequest original, CancellationToken cancellationToken = default)
            => Conditional.ReadOutcomeAsync(original, cancellationToken);

        private sealed class ConditionalRows : IPostgresConditionalRowStore
        {
            private readonly PgVectorOASIS _owner;
            public ConditionalRows(PgVectorOASIS owner) => _owner = owner;
            public NextGenSoftware.OASIS.API.Core.Enums.ProviderType Authority => NextGenSoftware.OASIS.API.Core.Enums.ProviderType.PgVectorOASIS;
            public bool IsActivated => _owner.IsProviderActivated;
            public NpgsqlConnection CreateConnection() => new(_owner._connectionString);

            public async Task<(Holon? Record, string? Original)> ReadLockedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid id)
            {
                await using var read = new NpgsqlCommand($"SELECT doc::text FROM {CollHolons} WHERE id=@id FOR UPDATE", connection, transaction);
                read.Parameters.AddWithValue("id", id);
                var original = (string?)await read.ExecuteScalarAsync().ConfigureAwait(false);
                return (original == null ? null : StoredRecordJson.DeserializeStored<Holon>(original), original);
            }

            public async Task<IHolon> SaveAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, PlannedHolonWrite node, Holon stamped, Action mutationStarting)
            {
                var json = StoredRecordJson.Serialize(stamped);
                await using var command = new NpgsqlCommand($@"INSERT INTO {CollHolons}(id,doc,username,email,parent_holon_id,updated_at)
VALUES(@id,@doc::jsonb,'','',@parent,NOW())
ON CONFLICT(id) DO UPDATE SET doc=EXCLUDED.doc,parent_holon_id=EXCLUDED.parent_holon_id,updated_at=NOW()
RETURNING doc::text", connection, transaction);
                command.Parameters.AddWithValue("id", stamped.Id);
                command.Parameters.AddWithValue("doc", json);
                command.Parameters.AddWithValue("parent", stamped.ParentHolonId == Guid.Empty ? "" : stamped.ParentHolonId.ToString());
                mutationStarting();
                return StoredRecordJson.DeserializeStored<Holon>((string)(await command.ExecuteScalarAsync().ConfigureAwait(false))!);
            }

            public async Task<IHolon> TombstoneAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Holon stamped, string original, Action mutationStarting)
            {
                await using var command = new NpgsqlCommand($"UPDATE {CollHolons} SET doc=@doc::jsonb,updated_at=NOW() WHERE id=@id RETURNING doc::text", connection, transaction);
                command.Parameters.AddWithValue("id", stamped.Id);
                command.Parameters.AddWithValue("doc", StoredRecordJson.Serialize(stamped));
                mutationStarting();
                return StoredRecordJson.DeserializeStored<Holon>((string)(await command.ExecuteScalarAsync().ConfigureAwait(false))!);
            }

            public async Task HardDeleteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid id, string original, Action mutationStarting)
            {
                await using var command = new NpgsqlCommand($"DELETE FROM {CollHolons} WHERE id=@id RETURNING doc::text", connection, transaction);
                command.Parameters.AddWithValue("id", id);
                mutationStarting();
                if (await command.ExecuteScalarAsync().ConfigureAwait(false) is not string acknowledged || !string.Equals(acknowledged, original, StringComparison.Ordinal))
                    throw new InvalidOperationException("pgvector delete did not acknowledge the exact locked original record.");
            }
        }
    }
}

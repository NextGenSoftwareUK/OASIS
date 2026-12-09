using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;

/// <summary>
/// Atomic optimistic concurrency, unit of work, unique keys and recovery for PostgreSQL and every product built on
/// it (Neon, Timescale, CockroachDB, Fly, Nile). The logic lives in <see cref="PostgresConditionalEngine"/>, shared
/// with pgvector; this class supplies only the row operations over `oasis_holons(data_json)`.
/// </summary>
public partial class PostgreSQLOASIS : IConditionalHolonStorageProvider, IConditionalHolonUnitOfWorkStorageProvider,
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
        private readonly PostgreSQLOASIS _owner;
        public ConditionalRows(PostgreSQLOASIS owner) => _owner = owner;
        public ProviderType Authority => _owner.ProviderType.Value;
        public bool IsActivated => _owner.IsProviderActivated;
        public NpgsqlConnection CreateConnection() => _owner.CreateConnection();

        public async Task<(Holon? Record, string? Original)> ReadLockedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid id)
        {
            var original = await ReadLockedRecordAsync(connection, transaction, "oasis_holons", id).ConfigureAwait(false);
            return (original == null ? null : await ReadKeyedStoredRecordAsync<Holon>(id, original, 0).ConfigureAwait(false), original);
        }

        public async Task<IHolon> SaveAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, PlannedHolonWrite node, Holon stamped, Action mutationStarting)
        {
            const string sql = @"INSERT INTO oasis_holons(id,parent_holon_id,holon_type,is_deleted,data_json)
VALUES(@id,@parent_holon_id,@holon_type,@is_deleted,@data_json)
ON CONFLICT(id) DO UPDATE SET parent_holon_id=EXCLUDED.parent_holon_id,holon_type=EXCLUDED.holon_type,
is_deleted=EXCLUDED.is_deleted,modified_date=NOW(),data_json=EXCLUDED.data_json";
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue("id", stamped.Id);
            command.Parameters.AddWithValue("parent_holon_id", stamped.ParentHolonId == Guid.Empty ? (object)DBNull.Value : stamped.ParentHolonId);
            command.Parameters.AddWithValue("holon_type", (int)stamped.HolonType);
            command.Parameters.AddWithValue("is_deleted", stamped.IsDeleted);
            command.Parameters.AddWithValue("data_json", string.Empty);
            return await _owner.WriteRecordInTransactionAsync<IHolon>(command, "oasis_holons", stamped, static () => { }, node, mutationStarting).ConfigureAwait(false);
        }

        public Task<IHolon> TombstoneAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Holon stamped, string original, Action mutationStarting)
            => _owner.WriteTombstoneAsync(connection, transaction, "oasis_holons", (IHolon)stamped, original, mutationStarting);

        public Task HardDeleteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid id, string original, Action mutationStarting)
            => DeleteObservedRecordAsync(connection, transaction, "oasis_holons", id, original, mutationStarting);
    }
}

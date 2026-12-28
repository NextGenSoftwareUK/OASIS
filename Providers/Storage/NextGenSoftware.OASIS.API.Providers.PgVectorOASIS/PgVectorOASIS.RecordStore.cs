using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;
using Npgsql;

namespace NextGenSoftware.OASIS.API.Providers.PgVectorOASIS
{
    /// <summary>HyperDrive's record store, on the same table code as PostgreSQLOASIS.</summary>
    public partial class PgVectorOASIS : IOASISRecordStore
    {
        private PostgreSqlRecordTable _records;
        private PostgreSqlRecordTable Records => _records ??= new PostgreSqlRecordTable(() => new NpgsqlConnection(_connectionString));

        public RecordStoreCapabilities RecordStoreCapabilities => Records.Capabilities;

        public Task<StoredRecord> GetAsync(string id, CancellationToken cancellationToken = default) => Records.GetAsync(id, cancellationToken);

        public Task<StoredRecordPage> ListIdsAsync(string prefix, string cursor, int pageSize, CancellationToken cancellationToken = default) =>
            Records.ListIdsAsync(prefix, cursor, pageSize, cancellationToken);

        public Task<RecordWriteResult> CreateIfAbsentAsync(string id, byte[] data, CancellationToken cancellationToken = default) =>
            Records.CreateIfAbsentAsync(id, data, cancellationToken);

        public Task<RecordWriteResult> ReplaceIfRevisionAsync(string id, string expectedRevision, byte[] data, CancellationToken cancellationToken = default) =>
            Records.ReplaceIfRevisionAsync(id, expectedRevision, data, cancellationToken);

        public Task<RecordWriteResult> DeleteIfRevisionAsync(string id, string expectedRevision, CancellationToken cancellationToken = default) =>
            Records.DeleteIfRevisionAsync(id, expectedRevision, cancellationToken);
    }
}

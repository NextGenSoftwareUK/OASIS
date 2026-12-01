#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.PgVectorOASIS
{
    /// <summary>Native data import and virtual queries through the PostgreSQL reader, which speaks the same protocol.</summary>
    public partial class PgVectorOASIS : INativeDataSnapshotQueryProvider, INativeDataProjectionQueryProvider
    {
        // The reader builds its own connection from the caller's settings; this placeholder is never contacted.
        private static readonly Lazy<PostgreSQLOASIS.PostgreSQLOASIS> SharedReader = new(() => new PostgreSQLOASIS.PostgreSQLOASIS("Host=reader.invalid"));

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.PgVectorOASIS;

        public string DescribeNativeConnection(NativeConnection connection) => SharedReader.Value.DescribeNativeConnection(connection);

        public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default) => SharedReader.Value.ListNativeDataSourcesAsync(connection, cancellationToken);

        public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            SharedReader.Value.ReadNativeRecordsAsync(sourceName, continuationToken, pageSize, connection, cancellationToken);

        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            SharedReader.Value.DescribeVirtualQueryConnection(connection);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
            object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection connection = null!,
            CancellationToken cancellationToken = default) =>
            SharedReader.Value.QueryNativeRecordsAsync(sourceName, matchField, matchValue, fields, limit, connection, cancellationToken);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
            IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            SharedReader.Value.QueryNativeRecordsAsync(sourceName, matches, fields, limit, connection, cancellationToken);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
            IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            SharedReader.Value.QueryNativePredicateRecordsAsync(sourceName, filters, fields, limit, connection, cancellationToken);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeSnapshotRecordsAsync(string sourceName,
            IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            SharedReader.Value.QueryNativeSnapshotRecordsAsync(sourceName, filters, fields, limit, connection, cancellationToken);

        public Task<OASISResult<IReadOnlyList<NativeProjectionRow>>> QueryNativeProjectionRecordsAsync(string sourceName,
            IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<NativeProjectionColumn> columns, int limit,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            SharedReader.Value.QueryNativeProjectionRecordsAsync(sourceName, filters, columns, limit, connection, cancellationToken);
    }
}

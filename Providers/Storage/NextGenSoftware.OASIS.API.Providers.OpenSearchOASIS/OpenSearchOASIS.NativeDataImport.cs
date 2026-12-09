#nullable enable
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.OpenSearchOASIS
{
    /// <summary>Native data import and virtual queries over a caller-supplied OpenSearch server. See Providers/Shared/NativeImport.</summary>
    public partial class OpenSearchOASIS : INativeDataQueryProvider
    {
        private static readonly SearchIndexNativeReader NativeReader = new SearchIndexNativeReader("OpenSearch", pointInTime: false);

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.OpenSearchOASIS;

        public string DescribeNativeConnection(NativeConnection connection) => NativeReader.Describe(connection);

        public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default) => NativeReader.ListAsync(connection, cancellationToken);

        public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            NativeReader.ReadAsync(sourceName, continuationToken, pageSize, connection, cancellationToken);

        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("OpenSearch virtual mappings require a named source connection.")
                : NativeReader.Describe(connection);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
            object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection connection = null!,
            CancellationToken cancellationToken = default) =>
            QueryNativeRecordsAsync(sourceName, new[] { new KeyValuePair<string, object>(matchField, matchValue) },
                fields, limit, connection, cancellationToken);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
            IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            QueryNativePredicateRecordsAsync(sourceName, NativeRecordFilter.CaptureEqualities(matches), fields, limit,
                connection, cancellationToken);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
            IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            NativeReader.QueryAsync(sourceName, filters, fields, limit, connection, cancellationToken);
    }
}

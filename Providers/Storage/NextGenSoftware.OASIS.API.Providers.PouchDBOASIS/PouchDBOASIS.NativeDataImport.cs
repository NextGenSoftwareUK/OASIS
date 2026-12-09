#nullable enable
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.PouchDBOASIS
{
    /// <summary>PouchDB servers speak the CouchDB protocol, so native data import and virtual queries use the CouchDB reader.</summary>
    public partial class PouchDBOASIS : INativeDataQueryProvider
    {
        private static INativeDataQueryProvider CouchReader() => new CouchDBOASIS.CouchDBOASIS { NativeRegexIsJavaScript = true };

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.PouchDBOASIS;

        public string DescribeNativeConnection(NativeConnection connection) => CouchReader().DescribeNativeConnection(connection);

        public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default) => CouchReader().ListNativeDataSourcesAsync(connection, cancellationToken);

        public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            CouchReader().ReadNativeRecordsAsync(sourceName, continuationToken, pageSize, connection, cancellationToken);

        public string DescribeVirtualQueryConnection(NativeConnection connection) => CouchReader().DescribeVirtualQueryConnection(connection);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
            object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection connection = null!,
            CancellationToken cancellationToken = default) =>
            CouchReader().QueryNativeRecordsAsync(sourceName, matchField, matchValue, fields, limit, connection, cancellationToken);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
            IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            CouchReader().QueryNativeRecordsAsync(sourceName, matches, fields, limit, connection, cancellationToken);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
            IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            CouchReader().QueryNativePredicateRecordsAsync(sourceName, filters, fields, limit, connection, cancellationToken);
    }
}

#nullable enable
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.PouchDBOASIS
{
    /// <summary>PouchDB servers speak the CouchDB protocol, so native data import uses the CouchDB reader.</summary>
    public partial class PouchDBOASIS : INativeDataImportProvider
    {
        private static INativeDataImportProvider CouchReader() => new CouchDBOASIS.CouchDBOASIS();

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.PouchDBOASIS;

        public string DescribeNativeConnection(NativeConnection connection) => CouchReader().DescribeNativeConnection(connection);

        public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default) => CouchReader().ListNativeDataSourcesAsync(connection, cancellationToken);

        public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            CouchReader().ReadNativeRecordsAsync(sourceName, continuationToken, pageSize, connection, cancellationToken);
    }
}

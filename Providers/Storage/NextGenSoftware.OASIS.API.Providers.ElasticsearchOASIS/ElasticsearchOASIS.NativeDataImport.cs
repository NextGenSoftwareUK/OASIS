#nullable enable
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.ElasticsearchOASIS
{
    /// <summary>Native data import from a caller-supplied Elasticsearch server. See Providers/Shared/NativeImport.</summary>
    public partial class ElasticsearchOASIS : INativeDataImportProvider
    {
        private static readonly SearchIndexNativeReader NativeReader = new SearchIndexNativeReader("Elasticsearch", pointInTime: true);

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.ElasticsearchOASIS;

        public string DescribeNativeConnection(NativeConnection connection) => NativeReader.Describe(connection);

        public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default) => NativeReader.ListAsync(connection, cancellationToken);

        public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            NativeReader.ReadAsync(sourceName, continuationToken, pageSize, connection, cancellationToken);
    }
}

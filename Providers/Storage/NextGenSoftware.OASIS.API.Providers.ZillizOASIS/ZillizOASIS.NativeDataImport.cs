#nullable enable
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using Reader = NextGenSoftware.OASIS.API.Providers.MilvusOASIS.MilvusNativeImportReader;

namespace NextGenSoftware.OASIS.API.Providers.ZillizOASIS
{
    /// <summary>Native data import from a caller-supplied cluster, through the shared Milvus REST v2 reader.</summary>
    public partial class ZillizOASIS : INativeDataImportProvider
    {
        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.ZillizOASIS;

        public string DescribeNativeConnection(NativeConnection connection) => Reader.Describe(connection);

        public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default) => Reader.ListAsync(connection, cancellationToken);

        public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            Reader.ReadAsync(sourceName, continuationToken, pageSize, connection, cancellationToken);
    }
}

#nullable enable
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.ScyllaDBOASIS
{
    /// <summary>Native data import from a caller-supplied ScyllaDB cluster. See Providers/Shared/NativeImport.</summary>
    public partial class ScyllaDBOASIS : INativeDataImportProvider
    {
        private static readonly CqlNativeReader NativeReader = new CqlNativeReader("ScyllaDB");

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.ScyllaDBOASIS;

        public string DescribeNativeConnection(NativeConnection connection) => NativeReader.Describe(connection);

        public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default) => NativeReader.ListAsync(connection, cancellationToken);

        public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            NativeReader.ReadAsync(sourceName, continuationToken, pageSize, connection, cancellationToken);
    }
}

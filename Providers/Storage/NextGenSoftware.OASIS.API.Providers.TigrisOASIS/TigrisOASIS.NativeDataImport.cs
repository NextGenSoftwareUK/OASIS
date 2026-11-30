#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Amazon.Runtime;
using Amazon.S3;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.TigrisOASIS
{
    /// <summary>Tigris speaks the S3 protocol, so native data import uses the shared S3 reader with the caller's own keys.</summary>
    public partial class TigrisOASIS : INativeDataImportProvider
    {
        // The reader builds its own client from the connection; this one is a placeholder that is never contacted.
        private static readonly Lazy<INativeDataImportProvider> S3Reader = new(() => new MinIOOASIS.MinIOOASIS(
            new AmazonS3Client(new AnonymousAWSCredentials(),
                new AmazonS3Config { RegionEndpoint = Amazon.RegionEndpoint.USEast1, MaxErrorRetry = 0 }),
            "reader", () => new byte[32]));

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.TigrisOASIS;

        public string DescribeNativeConnection(NativeConnection connection) => S3Reader.Value.DescribeNativeConnection(connection);

        public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default) => S3Reader.Value.ListNativeDataSourcesAsync(connection, cancellationToken);

        public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            S3Reader.Value.ReadNativeRecordsAsync(sourceName, continuationToken, pageSize, connection, cancellationToken);
    }
}

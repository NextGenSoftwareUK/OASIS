#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Amazon.Runtime;
using Amazon.S3;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.S3;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.TigrisOASIS
{
    /// <summary>Tigris speaks the S3 protocol, so native data import uses the shared signed and public S3 reader.</summary>
    public partial class TigrisOASIS : INativeDataQueryProvider
    {
        // The reader builds its own client from the connection; this one is a placeholder that is never contacted.
        private static readonly Lazy<INativeDataQueryProvider> S3Reader = new(() => new TigrisNativeReader());

        private sealed class TigrisNativeReader : S3StorageProviderBase
        {
            internal TigrisNativeReader() : base(new AmazonS3Client(new AnonymousAWSCredentials(),
                new AmazonS3Config { RegionEndpoint = Amazon.RegionEndpoint.USEast1, MaxErrorRetry = 0 }),
                "reader", () => throw new InvalidOperationException("A native data reader cannot use an OASIS storage key."),
                ownsClient: true)
            {
                ProviderType = new EnumValue<Core.Enums.ProviderType>(Core.Enums.ProviderType.TigrisOASIS);
            }
        }

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.TigrisOASIS;

        public string DescribeNativeConnection(NativeConnection connection) => S3Reader.Value.DescribeNativeConnection(connection);

        public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default) => S3Reader.Value.ListNativeDataSourcesAsync(connection, cancellationToken);

        public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            S3Reader.Value.ReadNativeRecordsAsync(sourceName, continuationToken, pageSize, connection, cancellationToken);

        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            S3Reader.Value.DescribeVirtualQueryConnection(connection);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
            string matchField, object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
            CancellationToken cancellationToken = default) =>
            S3Reader.Value.QueryNativeRecordsAsync(sourceName, matchField, matchValue, fields, limit, connection, cancellationToken);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
            IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
            NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
            S3Reader.Value.QueryNativeRecordsAsync(sourceName, matches, fields, limit, connection, cancellationToken);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
            IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
            NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
            S3Reader.Value.QueryNativePredicateRecordsAsync(sourceName, filters, fields, limit, connection, cancellationToken);
    }
}

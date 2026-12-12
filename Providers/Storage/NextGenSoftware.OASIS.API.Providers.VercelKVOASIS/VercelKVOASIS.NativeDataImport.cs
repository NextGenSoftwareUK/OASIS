#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.VercelKVOASIS
{
    /// <summary>Native data import through the Upstash reader, which speaks the same protocol.</summary>
    public partial class VercelKVOASIS : INativeDataImportProvider
    {
        // The reader builds its own connection from the caller's settings; this placeholder is never contacted.
        private static readonly Lazy<INativeDataImportProvider> SharedReader = new(() => new UpstashOASIS.UpstashOASIS("https://reader.invalid", "unused"));

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.VercelKVOASIS;

        public string DescribeNativeConnection(NativeConnection connection) => SharedReader.Value.DescribeNativeConnection(connection);

        public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default) => SharedReader.Value.ListNativeDataSourcesAsync(connection, cancellationToken);

        public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) =>
            SharedReader.Value.ReadNativeRecordsAsync(sourceName, continuationToken, pageSize, connection, cancellationToken);
    }
}

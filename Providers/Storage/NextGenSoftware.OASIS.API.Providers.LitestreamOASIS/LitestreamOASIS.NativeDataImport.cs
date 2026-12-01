#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.LitestreamOASIS
{
    /// <summary>
    /// A Litestream replica restores to an ordinary SQLite file, so native data import takes that file uploaded by the caller
    /// and reads it with the SQLite reader. There is no configured store.
    /// </summary>
    public partial class LitestreamOASIS : INativeDataImportProvider
    {
        private static INativeDataImportProvider SqliteReader() => new SQLLiteDBOASIS.SQLLiteDBOASIS("Data Source=:memory:");

        public Core.Enums.ProviderType NativeDataProviderType => Core.Enums.ProviderType.LitestreamOASIS;

        public string DescribeNativeConnection(NativeConnection connection) => SqliteReader().DescribeNativeConnection(connection);

        public Task<OASISResult<IReadOnlyList<NativeDataSource>>> ListNativeDataSourcesAsync(NativeConnection connection = null!,
            CancellationToken cancellationToken = default) => connection == null
            ? Task.FromResult(Refused<IReadOnlyList<NativeDataSource>>())
            : SqliteReader().ListNativeDataSourcesAsync(connection, cancellationToken);

        public Task<OASISResult<NativeRecordPage>> ReadNativeRecordsAsync(string sourceName, string continuationToken, int pageSize,
            NativeConnection connection = null!, CancellationToken cancellationToken = default) => connection == null
            ? Task.FromResult(Refused<NativeRecordPage>())
            : SqliteReader().ReadNativeRecordsAsync(sourceName, continuationToken, pageSize, connection, cancellationToken);

        private static OASISResult<T> Refused<T>()
        {
            var result = new OASISResult<T>();
            OASISErrorHandling.HandleError(ref result,
                "Litestream native import has no configured store: upload the restored SQLite file as fileName and fileBase64.");
            result.ErrorCode = "NATIVE_IMPORT_CONNECTION_REFUSED";
            return result;
        }
    }
}

#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.LitestreamOASIS
{
    /// <summary>
    /// A Litestream replica restores to an ordinary SQLite file, so native data import takes that file uploaded by the caller
    /// and reads it with the SQLite reader. There is no configured store.
    /// </summary>
    public partial class LitestreamOASIS : INativeDataQueryProvider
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

        public string DescribeVirtualQueryConnection(NativeConnection connection) => connection == null
            ? throw new NativeConnectionRefusedException("Upload a restored SQLite file as fileName and fileBase64.")
            : DescribeNativeConnection(connection);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
            object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
            CancellationToken cancellationToken = default) =>
            QueryNativeRecordsAsync(sourceName, new[] { new KeyValuePair<string, object>(matchField, matchValue) },
                fields, limit, connection, cancellationToken);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
            IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
            NativeConnection? connection = null, CancellationToken cancellationToken = default)
        {
            try
            {
                return QueryNativePredicateRecordsAsync(sourceName, NativeRecordFilter.CaptureEqualities(matches),
                    fields, limit, connection, cancellationToken);
            }
            catch (ArgumentException)
            {
                return Task.FromResult(new OASISResult<IReadOnlyList<NativeRecord>> { IsError = true, ErrorCount = 1,
                    ErrorCode = "NATIVE_QUERY_INVALID", Message = "Select one to eight typed source predicates." });
            }
        }

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
            IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
            NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
            NativeScanQuery.RunAsync(this, sourceName, filters, fields, limit, connection, cancellationToken);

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

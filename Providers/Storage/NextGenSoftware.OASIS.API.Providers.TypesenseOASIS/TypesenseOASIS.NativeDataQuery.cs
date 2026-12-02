#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.NativeImport;

namespace NextGenSoftware.OASIS.API.Providers.TypesenseOASIS
{
    /// <summary>Virtual mappings: the caller's Typesense data is read in import order and checked against the typed predicates, up to a
    /// bounded scan (see NativeScanQuery). Nothing is imported or written.</summary>
    public partial class TypesenseOASIS : INativeDataQueryProvider
    {
        public string DescribeVirtualQueryConnection(NativeConnection connection) =>
            connection == null
                ? throw new NativeConnectionRefusedException("Typesense virtual mappings require a named source connection.")
                : DescribeNativeConnection(connection)!;

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName, string matchField,
            object matchValue, IReadOnlyList<string> fields, int limit, NativeConnection? connection = null,
            CancellationToken cancellationToken = default) =>
            QueryNativeRecordsAsync(sourceName, new[] { new KeyValuePair<string, object>(matchField, matchValue) },
                fields, limit, connection, cancellationToken);

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativeRecordsAsync(string sourceName,
            IReadOnlyList<KeyValuePair<string, object>> matches, IReadOnlyList<string> fields, int limit,
            NativeConnection? connection = null, CancellationToken cancellationToken = default)
        {
            IReadOnlyList<NativeRecordFilter> filters;
            try { filters = NativeRecordFilter.CaptureEqualities(matches); }
            catch (ArgumentException)
            {
                return Task.FromResult(new OASISResult<IReadOnlyList<NativeRecord>> { IsError = true, ErrorCount = 1,
                    ErrorCode = "NATIVE_QUERY_INVALID", Message = "Select one to eight typed source predicates." });
            }
            return QueryNativePredicateRecordsAsync(sourceName, filters, fields, limit, connection, cancellationToken);
        }

        public Task<OASISResult<IReadOnlyList<NativeRecord>>> QueryNativePredicateRecordsAsync(string sourceName,
            IReadOnlyList<NativeRecordFilter> filters, IReadOnlyList<string> fields, int limit,
            NativeConnection? connection = null, CancellationToken cancellationToken = default) =>
            NativeScanQuery.RunAsync(this, sourceName, filters, fields, limit, connection, cancellationToken);
    }
}

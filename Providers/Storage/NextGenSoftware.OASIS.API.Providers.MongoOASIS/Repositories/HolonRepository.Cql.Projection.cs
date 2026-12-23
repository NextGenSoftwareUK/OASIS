using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class HolonRepository
{
    internal Task<IReadOnlyList<CosmicProjectionRow>> ExecuteNativeCqlProjectionAsync(MongoCqlProjectionCommand command,
        IReadOnlyList<CosmicProjectionColumn> columns, int maximumResults, int maximumPayloadBytes, CancellationToken cancellationToken,
        Func<IClientSessionHandle,Func<AggregateOptions>,IReadOnlyList<CosmicProjectionRow>,CancellationToken,Task> selectedContinuation=null,
        IClientSessionHandle held=null,TimeSpan? duration=null)
        => ExecuteNativeCqlSelectedRowsAsync(command, maximumResults, maximumPayloadBytes,
            document => ReadNativeCqlProjectionRow(document, columns), cancellationToken,selectedContinuation,held,duration);

    internal Task<IReadOnlyList<CosmicGroupedRow>> ExecuteNativeCqlGroupedAsync<T, TKey, TResult>(MongoCqlProjectionCommand command,
        CosmicGroupedSelection<T, TKey, TResult> query, int maximumGroups, int maximumPayloadBytes,
        CancellationToken cancellationToken,IClientSessionHandle held=null,TimeSpan? duration=null) where T : Core.Interfaces.IHolon
        => ExecuteNativeCqlSelectedRowsAsync(command, maximumGroups, maximumPayloadBytes,
            document => ReadNativeCqlGrouped(document, query), cancellationToken,held:held,duration:duration);

    private async Task<IReadOnlyList<TRow>> ExecuteNativeCqlSelectedRowsAsync<TRow>(MongoCqlProjectionCommand command,
        int maximumResults, int maximumPayloadBytes, Func<BsonDocument, TRow> decode, CancellationToken cancellationToken,
        Func<IClientSessionHandle,Func<AggregateOptions>,IReadOnlyList<TRow>,CancellationToken,Task> selectedContinuation=null,
        IClientSessionHandle held=null,TimeSpan? duration=null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var maximumDuration=duration??TimeSpan.FromSeconds(30);
        if(maximumDuration<=TimeSpan.Zero)throw new MongoCqlGraphTimeoutException();
        deadline.CancelAfter(maximumDuration);
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        AggregateOptions Options()
        {
            deadline.Token.ThrowIfCancellationRequested();
            var remaining = maximumDuration - elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero) throw new MongoCqlGraphTimeoutException();
            return new AggregateOptions { Collation = Collation.Simple, AllowDiskUse = false, BatchSize = 1,
                MaxTime = TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds)) };
        }
        try
        {
            using var ownedSession = held==null
                ? await OpenCqlReadSessionAsync(command.RequiresSnapshot,command.ConcreteTypeManifests,deadline.Token).ConfigureAwait(false)
                : null;
            var session=held??ownedSession;
            var concreteOwner=await CaptureConcreteReadOwnerAsync(session,Options,deadline.Token,command.ConcreteTypeManifests,skipWhenUnenrolled:true).ConfigureAwait(false);
            var rows=await ReadNativeCqlSelectedRowsWithinOwnerAsync(command,maximumResults,maximumPayloadBytes,decode,session,Options,deadline.Token,concreteOwner).ConfigureAwait(false);
            deadline.Token.ThrowIfCancellationRequested();
            if(selectedContinuation!=null)
            {
                if(session==null || !command.RequiresSnapshot)
                    throw new InvalidDataException("Selected set continuation requires its admitted native snapshot owner.");
                await selectedContinuation(session,Options,rows,deadline.Token).ConfigureAwait(false);
                deadline.Token.ThrowIfCancellationRequested();
            }
            return rows;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && deadline.IsCancellationRequested)
        { throw new MongoCqlGraphTimeoutException(); }
    }

    internal Task<IReadOnlyList<CosmicProjectionRow>> ReadNativeCqlProjectionWithinOwnerAsync(
        MongoCqlProjectionCommand command,IReadOnlyList<CosmicProjectionColumn> columns,int maximumResults,int maximumPayloadBytes,
        IClientSessionHandle session,Func<AggregateOptions> options,CancellationToken token)
        =>ReadNativeCqlSelectedRowsWithinOwnerAsync(command,maximumResults,maximumPayloadBytes,
            document=>ReadNativeCqlProjectionRow(document,columns),session,options,token);

    private async Task<IReadOnlyList<TRow>> ReadNativeCqlSelectedRowsWithinOwnerAsync<TRow>(MongoCqlProjectionCommand command,
        int maximumResults,int maximumPayloadBytes,Func<BsonDocument,TRow> decode,
        IClientSessionHandle session,Func<AggregateOptions> options,CancellationToken token,ConcreteReadOwner concreteOwner=null)
    {
        token.ThrowIfCancellationRequested();
        concreteOwner??=await CaptureConcreteReadOwnerAsync(session,options,token,command.ConcreteTypeManifests,skipWhenUnenrolled:true).ConfigureAwait(false);
        if(command.IsEmpty&&!command.RequiresSnapshot)return Array.Empty<TRow>();
        if(command.RequiresSnapshot&&session==null)
            throw new InvalidDataException("A guarded native projection requires its admitted snapshot owner.");
            if (command.RequiresMembership)
            {
                if (session == null) throw new InvalidOperationException("Projection membership validation requires its snapshot owner.");
                await ValidateCqlMembershipAsync(session, options, token).ConfigureAwait(false);
            }
            if(command.EntityComposition!=null)
                await ValidateNativeEntityStagesAsync(command.EntityComposition,session,options,token,concreteOwner).ConfigureAwait(false);
            using var cursor=await _dbContext.Holon.AggregateAsync<BsonDocument>(session,concreteOwner.Pipeline(MongoRevisionArchiveProjection.Without(command.Pipeline)),options(),token).ConfigureAwait(false);
            var rows = new List<TRow>(); long bytes = 0;
            while (await cursor.MoveNextAsync(token).ConfigureAwait(false))
                foreach (var document in cursor.Current)
                {
                    token.ThrowIfCancellationRequested();
                    var data = document;
                    if (command.HasTraversalEnvelope)
                    {
                        if (document.ElementCount != 2 || !document.TryGetValue("error", out var error) || !error.IsInt32
                            || !document.TryGetValue("row", out var wrapped))
                            throw new InvalidDataException("Native projection traversal envelope is invalid.");
                        if (error.AsInt32 == 1) throw new InvalidDataException("Projection traversal found a cycle or conflicting identity.");
                        if (error.AsInt32 == 2) throw new MongoCqlLimitException();
                        if (error.AsInt32 != 0 || !wrapped.IsBsonDocument) throw new InvalidDataException("Projection traversal outcome is invalid.");
                        data = wrapped.AsBsonDocument;
                    }
                    if (rows.Count >= maximumResults) throw new MongoCqlLimitException();
                    bytes += document.ToBson().Length;
                    if (bytes > maximumPayloadBytes) throw new MongoCqlLimitException();
                    rows.Add(decode(data));
                }
        token.ThrowIfCancellationRequested();
        return rows.AsReadOnly();
    }

    internal static CosmicProjectionRow ReadNativeCqlProjectionRow(BsonDocument document, IReadOnlyList<CosmicProjectionColumn> columns)
    {
        if (document.ElementCount != 1 || !document.TryGetValue("cells", out var array) || !array.IsBsonArray
            || array.AsBsonArray.Count != columns.Count)
            throw new InvalidDataException("Native projection columns do not match the admitted shape.");
        var values = new object[columns.Count];
        for (var index = 0; index < columns.Count; index++)
        {
            if (!array[index].IsBsonDocument) throw new InvalidDataException("Native projection cell is invalid.");
            var cell = array[index].AsBsonDocument;
            if (cell.ElementCount != 2 || !cell.TryGetValue("s", out var state) || !state.IsInt32
                || !cell.TryGetValue("v", out var value) || state.AsInt32 < 0 || state.AsInt32 > 2)
                throw new InvalidDataException("Selected projection path is ambiguous or has an invalid domain.");
            var declared = columns[index].ValueType;
            if (state.AsInt32 < 2)
            {
                if (!value.IsBsonNull || declared.IsValueType && Nullable.GetUnderlyingType(declared) == null)
                    throw new InvalidDataException("Required projection value is null or missing.");
                values[index] = null;
            }
            else values[index] = DecodeNativeProjectionCell(value, Nullable.GetUnderlyingType(declared) ?? declared);
        }
        return new CosmicProjectionRow(values);
    }

    private static object DecodeNativeProjectionCell(BsonValue value, Type type)
    {
        if (type == typeof(string) && value.IsString) return value.AsString;
        if (type == typeof(bool) && value.IsBoolean) return value.AsBoolean;
        if (type == typeof(Guid))
        {
            if (value.IsString && Guid.TryParseExact(value.AsString, "D", out var id)) return id;
            if (value.IsBsonBinaryData && value.AsBsonBinaryData.Bytes.Length == 16)
            {
                var binary = value.AsBsonBinaryData;
                if (binary.SubType == BsonBinarySubType.UuidStandard) return binary.ToGuid(GuidRepresentation.Standard);
                if (binary.SubType == BsonBinarySubType.UuidLegacy) return binary.ToGuid(GuidRepresentation.CSharpLegacy);
            }
        }
        if (type == typeof(DateTime) && value.IsInt64 && value.AsInt64 >= DateTime.MinValue.Ticks && value.AsInt64 <= DateTime.MaxValue.Ticks)
            return new DateTime(value.AsInt64, DateTimeKind.Utc);
        if (type == typeof(ulong) && (value.IsInt32 || value.IsInt64 || value.IsDecimal128))
        {
            var number = DecodeExactNativeDecimal(value);
            if (number >= 0m && number <= ulong.MaxValue && decimal.Truncate(number) == number)
                return (ulong)number;
            throw new InvalidDataException("Selected UInt64 is fractional or outside its declared range.");
        }
        if (type == typeof(float) && value.IsDouble)
        {
            var number = value.AsDouble;
            var single = (float)number;
            if (!float.IsNaN(single) && !float.IsInfinity(single) && (double)single == number)
                return single == 0f ? 0f : single;
            throw new InvalidDataException("Selected Single packet is not an exact widened binary32 value.");
        }
        if (type == typeof(double) && value.IsDouble && !double.IsNaN(value.AsDouble) && !double.IsInfinity(value.AsDouble))
            return value.AsDouble == 0d ? 0d : value.AsDouble;
        if (type == typeof(decimal) && (value.IsDecimal128 || value.IsInt32 || value.IsInt64))
            return DecodeExactNativeDecimal(value);
        if (value.IsInt32 || value.IsInt64)
        {
            var integer = value.ToInt64();
            if (type.IsEnum)
            {
                var member = Convert.ChangeType(integer, Enum.GetUnderlyingType(type), CultureInfo.InvariantCulture);
                if (Enum.IsDefined(type, member)) return Enum.ToObject(type, member);
            }
            else if (type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort)
                || type == typeof(uint) || type == typeof(int) || type == typeof(long))
                return Convert.ChangeType(integer, type, CultureInfo.InvariantCulture);
        }
        throw new InvalidDataException("Selected native projection value does not match its exact CLR domain.");
    }
    private static decimal DecodeExactNativeDecimal(BsonValue value)
    {
        decimal number;
        try
        {
            if (value.IsDecimal128 && (Decimal128.IsNaN(value.AsDecimal128) || Decimal128.IsInfinity(value.AsDecimal128)))
                throw new InvalidDataException("Selected Decimal must be finite.");
            number = value.IsDecimal128 ? Decimal128.ToDecimal(value.AsDecimal128) : (decimal)value.ToInt64();
        }
        catch (OverflowException cause) { throw new InvalidDataException("Selected Decimal exceeds its exact CLR domain.", cause); }
        if (value.IsDecimal128 && value.AsDecimal128.CompareTo(new Decimal128(number)) != 0)
            throw new InvalidDataException("Selected Decimal cannot round its native packet.");
        return number;
    }

}

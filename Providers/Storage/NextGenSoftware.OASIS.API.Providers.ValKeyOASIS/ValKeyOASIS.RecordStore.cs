using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using StackExchange.Redis;

namespace NextGenSoftware.OASIS.API.Providers.ValKeyOASIS;

/// <summary>
/// HyperDrive's record store on Valkey. Each record is a hash (r = revision, d = data) and every id is also a member
/// of one sorted set with score 0, which Valkey orders bytewise (https://valkey.io/commands/zrangebylex/). Each write
/// is one Lua script, which Valkey runs atomically (https://valkey.io/topics/eval-intro/), so record and index cannot
/// disagree. All keys carry one hash tag, so a cluster keeps them in one slot.
/// </summary>
public partial class ValKeyOASIS : IOASISRecordStore
{
    private const string Index = "oasis/records/{valkey}/index";
    private const string RecordPrefix = "oasis/records/{valkey}/r/";

    // Values above this are chunked by Core; a Valkey string may hold 512 MB (proto-max-bulk-len).
    public const int MaxRecordStoreBytes = 64 * 1024 * 1024;

    private const string CreateScript = @"
if redis.call('EXISTS', KEYS[1]) == 1 then return 0 end
redis.call('HSET', KEYS[1], 'r', ARGV[1], 'd', ARGV[2])
redis.call('ZADD', KEYS[2], 0, ARGV[3])
return 1";

    private const string ReplaceScript = @"
local current = redis.call('HGET', KEYS[1], 'r')
if not current then return -1 end
if current ~= ARGV[1] then return 0 end
redis.call('HSET', KEYS[1], 'r', ARGV[2], 'd', ARGV[3])
return 1";

    private const string DeleteScript = @"
local current = redis.call('HGET', KEYS[1], 'r')
if not current then return -1 end
if current ~= ARGV[1] then return 0 end
redis.call('DEL', KEYS[1])
redis.call('ZREM', KEYS[2], ARGV[2])
return 1";

    private RecordStoreCapabilities _recordStoreCapabilities = new RecordStoreCapabilities();

    /// <summary>Weakest answers until activation has read what the server is actually set to.</summary>
    public RecordStoreCapabilities RecordStoreCapabilities => _recordStoreCapabilities;

    /// <summary>
    /// What may be claimed from the server's own settings. A confirmed write survives a crash only with the append-only
    /// file synced on every write (https://valkey.io/topics/persistence/), and records must never be evicted
    /// (https://valkey.io/topics/lru-cache/). A setting the server does not report counts against it. "primaries" is
    /// the number of primaries the settings were read from.
    /// </summary>
    public static RecordStoreCapabilities CapabilitiesFor(IReadOnlyDictionary<string, string> settings)
    {
        if (settings == null) throw new ArgumentNullException(nameof(settings));
        bool Is(string name, string value) => settings.TryGetValue(name, out var actual) && actual == value;
        var primary = settings.TryGetValue("primaries", out var count) && count != "0";
        var durable = Is("appendonly", "yes") && Is("appendfsync", "always") &&
            (Is("maxmemory", "0") || Is("maxmemory-policy", "noeviction"));
        return new RecordStoreCapabilities
        {
            SurvivesRestart = durable,
            IsPrivate = true,
            // A server reached over the network: every service sees the same data.
            IsShared = true,
            HasAtomicWrites = primary,
            HasLinearizableReads = primary,
            ListsAreImmediate = primary,
            MaxRecordBytes = MaxRecordStoreBytes
        };
    }

    public override async Task<OASISResult<bool>> ActivateProviderAsync()
    {
        var result = await base.ActivateProviderAsync().ConfigureAwait(false);
        if (result.IsError) return result;
        try
        {
            _recordStoreCapabilities = CapabilitiesFor(
                await NativeSettingsAsync("appendonly", "appendfsync", "maxmemory", "maxmemory-policy").ConfigureAwait(false));
        }
        catch (Exception cause)
        {
            IsProviderActivated = false;
            result = new OASISResult<bool>(false);
            OASISErrorHandling.HandleError(ref result, "ValKeyOASIS: could not read the server's settings.", cause);
        }
        return result;
    }

    public async Task<StoredRecord> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        var key = RecordKey(id);
        var database = await Database(cancellationToken).ConfigureAwait(false);
        var values = await database.HashGetAsync(key, new RedisValue[] { "d", "r" }, CommandFlags.DemandMaster)
            .WaitAsync(cancellationToken).ConfigureAwait(false);
        return values[1].IsNull ? null : new StoredRecord(id, (byte[])values[0] ?? Array.Empty<byte>(), values[1]);
    }

    public async Task<StoredRecordPage> ListIdsAsync(string prefix, string cursor, int pageSize, CancellationToken cancellationToken = default)
    {
        if (pageSize <= 0 || pageSize == int.MaxValue) throw new ArgumentOutOfRangeException(nameof(pageSize));
        RedisValue minimum = default, maximum = default;
        var exclude = Exclude.None;
        if (!string.IsNullOrEmpty(prefix))
        {
            var lower = Encoding.UTF8.GetBytes(prefix);
            var upper = (byte[])lower.Clone();
            upper[^1]++; // UTF-8 never contains 0xFF.
            minimum = lower;
            maximum = upper;
            exclude = Exclude.Stop;
        }
        if (cursor != null)
        {
            minimum = Encoding.UTF8.GetBytes(cursor);
            exclude |= Exclude.Start;
        }
        var database = await Database(cancellationToken).ConfigureAwait(false);
        var members = await database.SortedSetRangeByValueAsync(Index, minimum, maximum, exclude, Order.Ascending, 0, pageSize + 1,
            CommandFlags.DemandMaster).WaitAsync(cancellationToken).ConfigureAwait(false);
        var ids = members.Select(member => Encoding.UTF8.GetString((byte[])member)).Take(pageSize).ToList();
        return new StoredRecordPage(ids, members.Length > pageSize ? ids[pageSize - 1] : null);
    }

    public async Task<RecordWriteResult> CreateIfAbsentAsync(string id, byte[] data, CancellationToken cancellationToken = default)
    {
        var key = RecordKey(id);
        if (data == null) throw new ArgumentNullException(nameof(data));
        var revision = NewRevision();
        var database = await Database(cancellationToken).ConfigureAwait(false);
        try
        {
            var done = (int)await database.ScriptEvaluateAsync(CreateScript, new RedisKey[] { key, Index },
                new RedisValue[] { revision, data, id }).WaitAsync(cancellationToken).ConfigureAwait(false);
            return done == 1
                ? new RecordWriteResult(RecordWriteOutcome.Done, revision)
                : new RecordWriteResult(RecordWriteOutcome.Conflict);
        }
        catch (Exception cause) when (LeavesOutcomeUnknown(cause))
        {
            return new RecordWriteResult(RecordWriteOutcome.Unknown, error: cause.Message);
        }
    }

    public async Task<RecordWriteResult> ReplaceIfRevisionAsync(string id, string expectedRevision, byte[] data, CancellationToken cancellationToken = default)
    {
        var key = RecordKey(id);
        if (string.IsNullOrEmpty(expectedRevision)) throw new ArgumentException("A revision is required.", nameof(expectedRevision));
        if (data == null) throw new ArgumentNullException(nameof(data));
        var revision = NewRevision();
        return await ChangeAsync(ReplaceScript, new RedisKey[] { key, Index },
            new RedisValue[] { expectedRevision, revision, data }, revision, cancellationToken).ConfigureAwait(false);
    }

    public async Task<RecordWriteResult> DeleteIfRevisionAsync(string id, string expectedRevision, CancellationToken cancellationToken = default)
    {
        var key = RecordKey(id);
        if (string.IsNullOrEmpty(expectedRevision)) throw new ArgumentException("A revision is required.", nameof(expectedRevision));
        // A completed delete has no new revision; the one removed is returned, as Done requires one.
        return await ChangeAsync(DeleteScript, new RedisKey[] { key, Index },
            new RedisValue[] { expectedRevision, id }, expectedRevision, cancellationToken).ConfigureAwait(false);
    }

    private async Task<RecordWriteResult> ChangeAsync(string script, RedisKey[] keys, RedisValue[] values, string doneRevision,
        CancellationToken cancellationToken)
    {
        var database = await Database(cancellationToken).ConfigureAwait(false);
        try
        {
            var done = (int)await database.ScriptEvaluateAsync(script, keys, values).WaitAsync(cancellationToken).ConfigureAwait(false);
            return done switch
            {
                1 => new RecordWriteResult(RecordWriteOutcome.Done, doneRevision),
                0 => new RecordWriteResult(RecordWriteOutcome.Conflict),
                _ => new RecordWriteResult(RecordWriteOutcome.NotFound)
            };
        }
        catch (Exception cause) when (LeavesOutcomeUnknown(cause))
        {
            return new RecordWriteResult(RecordWriteOutcome.Unknown, error: cause.Message);
        }
    }

    /// <summary>
    /// Whether a write that failed may still have happened. An error reply from the server means the script did not
    /// write; a lost connection, a timeout or a cancelled wait says nothing, and must be resolved by reading.
    /// </summary>
    public static bool LeavesOutcomeUnknown(Exception cause) =>
        cause is RedisConnectionException or RedisTimeoutException or OperationCanceledException or TimeoutException or System.IO.IOException;

    private async Task<IDatabase> Database(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await NativeDatabaseAsync().ConfigureAwait(false);
    }

    private static RedisKey RecordKey(string id)
    {
        if (string.IsNullOrEmpty(id)) throw new ArgumentException("A record id is required.", nameof(id));
        return RecordPrefix + id;
    }

    // Random, so a record deleted and created again can never match a revision read before the delete.
    private static string NewRevision() => Guid.NewGuid().ToString("N");
}

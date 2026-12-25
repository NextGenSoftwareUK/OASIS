using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS : IOASISBatchHolonReader
{
    // The same nodes LoadHolon (by id) and LoadHolonsForParent (by parent edge) return, without children, in one query.
    public Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByIdsAsync(IReadOnlyCollection<Guid> ids)
        => ReadHolonBatchAsync("MATCH (h:Holon) WHERE h.Id IN $keys RETURN h, h.Id AS key", ids,
            (holon, key) => holon.Id.ToString() == key, HolonType.All);

    public Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentsAsync(IReadOnlyCollection<Guid> parentIds, HolonType type)
        => ReadHolonBatchAsync("MATCH (p:Holon)-[:HAS_CHILD]->(h:Holon) WHERE p.Id IN $keys RETURN h, p.Id AS key", parentIds,
            (holon, key) => holon.ParentHolonId.ToString() == key && holon.Id != holon.ParentHolonId, type);

    private async Task<OASISResult<IEnumerable<IHolon>>> ReadHolonBatchAsync(string query, IReadOnlyCollection<Guid> ids,
        Func<Holon, string, bool> matches, HolonType type)
    {
        var result = new OASISResult<IEnumerable<IHolon>>();
        try
        {
            IDriver driver;
            Uri endpoint;
            await _lifecycleGate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!IsProviderActivated || _driver == null) throw new InvalidOperationException("Neo4j provider is not activated.");
                driver = _driver;
                endpoint = _storageDriverEndpoint;
            }
            finally { _lifecycleGate.Release(); }

            using var session = driver.AsyncSession(config => config.WithDefaultAccessMode(AccessMode.Read));
            using var transaction = await session.BeginTransactionAsync(config => config.WithTimeout(TimeSpan.FromSeconds(30))).ConfigureAwait(false);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var concrete = new NeoLegacyConcreteReadScope(transaction, endpoint, deadline.Token);
            var rows = await (await transaction.RunAsync(query, new { keys = ids.Select(id => id.ToString()).ToList() }).ConfigureAwait(false))
                .ToListAsync().ConfigureAwait(false);
            var seen = new HashSet<Guid>();
            var holons = new List<IHolon>();
            foreach (var row in rows)
            {
                var holon = await concrete.ReadAsync(row["h"].As<Neo4j.Driver.INode>()).ConfigureAwait(false);
                if (!seen.Add(holon.Id) || !matches(holon, row["key"].As<string>()))
                    throw new StorageLifecycleConflictException("Neo4j holon identity or parent edge is inconsistent.");
                if (type == HolonType.All || holon.HolonType == type) holons.Add(holon);
            }
            await transaction.RollbackAsync().ConfigureAwait(false);
            result.Result = holons; result.IsLoaded = true; result.LoadedCount = holons.Count;
            if (concrete.StorageBinding != null)
            {
                result.MetaData ??= new Dictionary<string, string>();
                result.MetaData[Core.Queries.CosmicConcreteTypeRoute.StorageBindingResultKey] = concrete.StorageBinding;
            }
        }
        catch (Exception cause)
        {
            result.IsError = true; result.ErrorCount++; result.Exception = cause; result.Message = "Neo4j holon batch read failed: " + cause.Message;
            if (cause is InvalidDataException || cause is StorageLifecycleConflictException) result.ErrorCode = StorageLifecycleConflictException.ErrorCode;
        }
        return result;
    }
}

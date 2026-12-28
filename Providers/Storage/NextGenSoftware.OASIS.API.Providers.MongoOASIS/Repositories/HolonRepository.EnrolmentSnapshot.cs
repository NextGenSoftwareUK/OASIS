using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

/// <summary>
/// A unit of work wrote against a concrete-type catalogue that differs from the one its reads were answered with: a type
/// was enrolled (or the catalogue otherwise changed) between them. The write is refused before any mutation and the
/// caller retries the whole unit, which then reads the new catalogue (reported as COSMIC_CONCURRENT_WRITE).
/// </summary>
internal sealed class MongoConcreteEnrolmentChangedException(string seen, string actual)
    : InvalidOperationException("The concrete-type enrolment changed during this unit of work; the unit must be retried.")
{
    internal string Seen { get; } = seen;
    internal string Actual { get; } = actual;
}

/// <summary>
/// What one read of the store's concrete-type catalogue established: which hierarchies are enrolled and a VERSION of the
/// catalogue (a digest of every enrolled root identity and manifest fingerprint; the empty string when nothing is
/// enrolled). One unit of work reads it once (<see cref="CosmicUnitOfWorkSnapshot"/>) and every later command of that unit
/// is answered from it; the unit's write re-reads the catalogue inside its own transaction and refuses on a different
/// version, so a concurrent enrolment can never be missed.
/// </summary>
internal sealed class ConcreteEnrolmentView
{
    internal const string Slot = "mongo-concrete-enrolment-v1";
    internal const int MaximumEntries = 64;

    internal string Version { get; }
    internal int Count { get; }
    internal bool HasEnrolled => Count != 0;

    internal ConcreteEnrolmentView(IEnumerable<(string RootContractIdentity, string ManifestFingerprint)> entries)
    {
        if (entries == null) throw new ArgumentNullException(nameof(entries));
        var ordered = entries.OrderBy(entry => entry.RootContractIdentity, StringComparer.Ordinal).ToArray();
        Count = ordered.Length;
        Version = Count == 0 ? string.Empty : Digest(ordered);
    }

    private static string Digest((string RootContractIdentity, string ManifestFingerprint)[] ordered)
    {
        var canonical = new StringBuilder();
        foreach (var entry in ordered)
            canonical.Append(entry.RootContractIdentity.Length).Append(':').Append(entry.RootContractIdentity)
                .Append(entry.ManifestFingerprint.Length).Append(':').Append(entry.ManifestFingerprint).Append('\n');
        using var hash = SHA256.Create();
        return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(canonical.ToString()))).Replace("-", "");
    }

    /// <summary>
    /// The commit-time proof. A unit that already read (or wrote) against a version may only write against the same
    /// version; a unit with no earlier fact records this one as its first. Runs on the version read INSIDE the write's own
    /// native transaction, so it is the snapshot the write itself commits against.
    /// </summary>
    internal static void Require(CosmicUnitOfWorkSnapshot unit, object owner, ConcreteEnrolmentView actual)
    {
        if (actual == null) throw new ArgumentNullException(nameof(actual));
        if (unit == null) return;
        if (unit.TryGet<ConcreteEnrolmentView>(owner, Slot, out var seen))
        {
            if (!string.Equals(seen.Version, actual.Version, StringComparison.Ordinal))
                throw new MongoConcreteEnrolmentChangedException(seen.Version, actual.Version);
            return;
        }
        unit.Set(owner, Slot, actual);
    }
}

public partial class HolonRepository
{
    // A CQL read opens its session after the catalogue was read once; the capture that follows on the same session uses it.
    private static readonly ConditionalWeakTable<IClientSessionHandle, ConcreteEnrolmentView> SessionEnrolment = new();

    /// <summary>One bounded projection read of the whole catalogue (at most 64 entries), inside <paramref name="session"/> when given.</summary>
    internal async Task<ConcreteEnrolmentView> ReadEnrolmentViewAsync(IClientSessionHandle session, CancellationToken token)
    {
        var collection = NativeTransactionDatabase.GetCollection<BsonDocument>(MongoConcreteTypeStorage.CatalogCollection);
        var options = new FindOptions<BsonDocument>
        {
            Limit = ConcreteEnrolmentView.MaximumEntries + 1, BatchSize = ConcreteEnrolmentView.MaximumEntries + 1,
            MaxTime = TimeSpan.FromSeconds(30), Projection = new BsonDocument("ManifestFingerprint", 1)
        };
        using var cursor = session == null
            ? await collection.FindAsync(FilterDefinition<BsonDocument>.Empty, options, token).ConfigureAwait(false)
            : await collection.FindAsync(session, FilterDefinition<BsonDocument>.Empty, options, token).ConfigureAwait(false);
        var entries = new List<(string, string)>();
        while (await cursor.MoveNextAsync(token).ConfigureAwait(false))
            foreach (var entry in cursor.Current)
            {
                if (entries.Count >= ConcreteEnrolmentView.MaximumEntries || !entry.GetValue("_id", BsonNull.Value).IsString
                    || !entry.GetValue("ManifestFingerprint", BsonNull.Value).IsString)
                    throw new InvalidDataException("The concrete catalog entry is malformed or exceeds its bound.");
                entries.Add((entry["_id"].AsString, entry["ManifestFingerprint"].AsString));
            }
        return new ConcreteEnrolmentView(entries);
    }

    /// <summary>
    /// The enrolment view of the current unit of work: read once, then remembered for the rest of the unit. Outside a
    /// unit of work every call reads the catalogue.
    /// </summary>
    internal async Task<ConcreteEnrolmentView> ObserveEnrolmentAsync(CancellationToken token)
    {
        var unit = CosmicUnitOfWorkSnapshot.Current;
        if (unit != null && unit.TryGet<ConcreteEnrolmentView>(this, ConcreteEnrolmentView.Slot, out var known)) return known;
        var view = await ReadEnrolmentViewAsync(null, token).ConfigureAwait(false);
        unit?.Set(this, ConcreteEnrolmentView.Slot, view);
        return view;
    }

    /// <summary>The write transaction's own read of the catalogue, proved against what the unit of work saw.</summary>
    private void RequireUnitEnrolment(ConcreteEnrolmentView actual)
        => ConcreteEnrolmentView.Require(CosmicUnitOfWorkSnapshot.Current, this, actual);
}

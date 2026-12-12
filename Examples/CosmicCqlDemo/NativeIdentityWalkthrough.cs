using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace CosmicCqlDemo;

/// <summary>
/// Shared native CQL path for sources whose only enrolled lookup is by record identity
/// (<c>Id</c> equals or is a member of a captured set), such as Flow, Stargate, SignProtocol
/// and Gitcoin Passport. The caller supplies the deterministic holon identities of the
/// configured native records; the query is planned and executed by the provider with
/// owner-authoritative read access. Returns the three-record page and the two-record subset.
/// </summary>
public static class NativeIdentityWalkthrough
{
    public static async Task<(IReadOnlyList<IHolon> Full, IReadOnlyList<IHolon> Subset)> RunAsync(
        ICosmicQueryStorageProvider source, ProviderType provider, Guid owner, IReadOnlyList<Guid> ids,
        TextWriter output, CancellationToken cancellationToken = default)
    {
        if (ids.Count != 3) throw new ArgumentException("Exactly three configured native record identities are required.", nameof(ids));
        var pages = new List<IReadOnlyList<IHolon>>();
        foreach (int count in new[] { 3, 2 })
        {
            var selected = ids.Take(count).ToArray();
            var access = CosmicQueryReadAccess.AuthoritativeRecords(owner, provider, selected);
            if (access.IsError) throw new InvalidOperationException(access.Message);
            var query = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(provider).Result)
                .WithReadAccess(access.Result).Result.Where(row => selected.Contains(row.Id));
            if (query.IsError) throw new InvalidOperationException(query.Message);
            var plan = CosmicQueryPlanner.Plan(query.Result, provider, new[] { new CosmicQueryTarget(provider, source.QueryCapabilities) });
            if (plan.IsError) throw new InvalidOperationException(plan.Message);
            var result = await source.ExecuteCosmicQueryAsync(plan.Result, cancellationToken: cancellationToken);
            if (result.IsError) throw new InvalidOperationException(result.Message, result.Exception);
            var returned = result.Result.Select(row => row.Id).OrderBy(id => id).ToArray();
            if (!returned.SequenceEqual(selected.OrderBy(id => id)))
                throw new InvalidOperationException($"{provider} returned an unexpected identity set.");
            await output.WriteLineAsync($"{provider} identity lookup: {selected.Length} requested, {returned.Length} returned");
            pages.Add(result.Result);
        }
        return (pages[0], pages[1]);
    }
}

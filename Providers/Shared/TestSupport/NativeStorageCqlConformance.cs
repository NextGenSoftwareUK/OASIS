using CosmicCqlDemo;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.Providers.TestSupport;

/// <summary>
/// Native CQL for a writable storage provider that queries its own records by identity: saves three public holons
/// through the provider, runs the shared three-then-two identity walkthrough against the same real backend,
/// checks the returned names and removes the records. Any failure throws.
/// </summary>
public static class NativeStorageCqlConformance
{
    public static Task RunAsync<TProvider>(TProvider provider, TextWriter output, CancellationToken cancellationToken = default,
        Func<Guid, Task<NextGenSoftware.OASIS.Common.OASISResult<IHolon>>> remove = null)
        where TProvider : IOASISStorageProvider, ICosmicQueryStorageProvider
        => RunAsync(provider, _ => provider, output, cancellationToken, remove);

    /// <summary>For providers that ship a separate read-only query source: <paramref name="provider"/> writes the three
    /// holons and the source built for their identities, against the same backend, answers the queries.</summary>
    public static async Task RunAsync(IOASISStorageProvider provider, Func<IReadOnlyList<Guid>, ICosmicQueryStorageProvider> sourceFor,
        TextWriter output, CancellationToken cancellationToken = default,
        Func<Guid, Task<NextGenSoftware.OASIS.Common.OASISResult<IHolon>>> remove = null)
    {
        var activation = await provider.ActivateProviderAsync();
        if (activation.IsError) throw new InvalidOperationException(activation.Message, activation.Exception);
        var owner = Guid.NewGuid();
        var ids = new List<Guid>();
        try
        {
            var names = new Dictionary<Guid, string>();
            for (var index = 0; index < 3; index++)
            {
                var id = Guid.NewGuid();
                var holon = new Holon
                {
                    Id = id, Name = "cql-" + id.ToString("N"), Description = "Native CQL fixture", IsPublic = true,
                    IsActive = true, CreatedByAvatarId = owner, CreatedDate = DateTime.UtcNow
                };
                var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
                if (saved.IsError) throw new InvalidOperationException(saved.Message, saved.Exception);
                ids.Add(id);
                names[id] = holon.Name;
            }

            var source = sourceFor(ids);
            try
            {
                if (!ReferenceEquals(source, provider))
                {
                    var opened = source is ICosmicReadOnlyQueryActivation readOnly
                        ? await readOnly.ActivateQuerySourceAsync(cancellationToken)
                        : await ((IOASISStorageProvider)source).ActivateProviderAsync();
                    if (opened.IsError) throw new InvalidOperationException(opened.Message, opened.Exception);
                }

                var (full, subset) = await NativeIdentityWalkthrough.RunAsync(source, source.QueryProviderType, owner, ids, output, cancellationToken);
                if (full.Count != 3 || subset.Count != 2 || full.Concat(subset).Any(row => row.Name != names[row.Id]))
                    throw new InvalidOperationException($"{source.QueryProviderType} returned records that differ from the saved holons.");
            }
            finally
            {
                if (!ReferenceEquals(source, provider)) (source as IDisposable)?.Dispose();
            }
        }
        finally
        {
            foreach (var id in ids)
            {
                var deleted = await (remove?.Invoke(id) ?? provider.DeleteHolonAsync(id));
                if (deleted.IsError) await output.WriteLineAsync("Fixture cleanup failed: " + deleted.Message);
            }
            await provider.DeActivateProviderAsync();
        }
    }
}

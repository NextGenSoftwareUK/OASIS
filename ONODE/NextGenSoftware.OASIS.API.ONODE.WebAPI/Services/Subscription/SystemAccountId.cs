using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using NextGenSoftware.Logging;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

/// <summary>
/// The OASIS system account's id for server-made records. A host booted for prepared storage admission skips the start-up
/// lookup, so it is looked up on first need and kept here. It is never written to the shared settings.
/// </summary>
public static class SystemAccountId
{
    private static readonly ConditionalWeakTable<OASISDNA, StrongBox<Task<Guid>>> Attempts = new();

    /// <summary>The id, or <see cref="Guid.Empty"/> when the account could not be found. Callers arriving together share one
    /// lookup; a failed one is tried again next time.</summary>
    public static Task<Guid> ResolveAsync(OASISDNA dna)
    {
        if (dna?.OASIS == null)
            return Task.FromResult(Guid.Empty);
        if (Guid.TryParse(dna.OASIS.OASISSystemAccountId, out Guid stored) && stored != Guid.Empty)
            return Task.FromResult(stored);

        StrongBox<Task<Guid>> attempt = Attempts.GetValue(dna, _ => new StrongBox<Task<Guid>>());
        lock (attempt)
        {
            if (attempt.Value == null || (attempt.Value.IsCompleted && (!attempt.Value.IsCompletedSuccessfully || attempt.Value.Result == Guid.Empty)))
                attempt.Value = FindAsync();
            return attempt.Value;
        }
    }

    private static async Task<Guid> FindAsync()
    {
        string problem;
        try
        {
            var (loaded, isSystemAccount) = await OASISBootLoader.OASISBootLoader.FindSystemAccountAsync();
            if (isSystemAccount)
                return loaded.Result.Id;
            problem = loaded?.Message;
        }
        catch (Exception e)
        {
            problem = e.Message;
        }

        LoggingManager.Log($"ALERT: the OASIS system account (OASIS.OASISSystemAccountId) could not be found, so nothing that needs it can be saved. {problem}", LogType.Error);
        return Guid.Empty;
    }
}

using System;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

/// <summary>
/// Bounded re-run of a whole Mongo transaction after a transient write conflict (error 112) that aborted
/// before any commit attempt. Expected-revision conflicts, commit-attempted failures and attempts with
/// effects outside the transaction are never retried.
/// </summary>
internal static class MongoTransactionRetry
{
    internal const int MaxAttempts = 5;
    internal const string ExhaustedMessage = "Mongo holon save conflicted with a concurrent write to the same holon and was not applied; retry the request.";
    /// <summary>Test seam: replace the backoff delay.</summary>
    internal static Func<int,CancellationToken,Task> Delay = (attempt,token) =>
        Task.Delay(TimeSpan.FromMilliseconds(Math.Min(400,15*(1<<attempt))+Random.Shared.Next(0,25)),token);

    internal sealed class State
    {
        /// <summary>Set by the attempt: it failed before commit with a native write conflict and aborted cleanly.</summary>
        public bool TransientConflict;
        /// <summary>Set by the attempt: it changed something outside the Mongo transaction.</summary>
        public bool ExternalEffects;
    }

    internal static async Task<OASISResult<bool>> RunAsync(bool owned,Func<State,Task<OASISResult<bool>>> attempt,CancellationToken token,int maxAttempts=MaxAttempts)
    {
        for(var number=1;;number++)
        {
            var state=new State();
            var result=await attempt(state).ConfigureAwait(false);
            if(!owned || !result.IsError || !state.TransientConflict || state.ExternalEffects) return result;
            if(number>=maxAttempts){result.Message=ExhaustedMessage;return result;}
            try{await Delay(number,token).ConfigureAwait(false);}catch(OperationCanceledException){return result;}
        }
    }
}

internal static class MongoTransactionRetryByResult
{
    // For single-owner-session operations whose failure is only the pre-commit conflict evidence on the result.
    private static bool Transient(OASISResult<bool> result)
        => result.IsError && result.Exception != null && MongoTransactionFailure.IsWriteConflict(result.Exception);

    internal static Task<OASISResult<bool>> RunAsync(Func<Task<OASISResult<bool>>> attempt)
        => MongoTransactionRetry.RunAsync(true, async state =>
        {
            var result = await attempt().ConfigureAwait(false);
            state.TransientConflict = Transient(result);
            return result;
        }, CancellationToken.None);

    internal static OASISResult<bool> Run(Func<OASISResult<bool>> attempt)
    {
        for (var number = 1; ; number++)
        {
            var result = attempt();
            if (!Transient(result)) return result;
            if (number >= MongoTransactionRetry.MaxAttempts) { result.Message = MongoTransactionRetry.ExhaustedMessage; return result; }
            MongoTransactionRetry.Delay(number, CancellationToken.None).GetAwaiter().GetResult();
        }
    }
}

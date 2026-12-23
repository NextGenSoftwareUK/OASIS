using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Services.Hosting;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OChain
{
    /// <summary>
    /// Anchors each finished hour while OASIS.OChain.Anchoring is on. It never wakes a sleeping node: the next run looks back
    /// over the hours that were missed.
    /// </summary>
    public sealed class OChainAnchorHostedService : BackgroundService
    {
        private readonly Func<OASISDNA> _dna;
        private readonly Func<OASISDNA, HolonManager> _manager;
        private readonly ILogger<OChainAnchorHostedService> _log;

        public OChainAnchorHostedService(Func<OASISDNA> dna, Func<OASISDNA, HolonManager> manager, ILogger<OChainAnchorHostedService> log)
        { _dna = dna; _manager = manager; _log = log; }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await IdleSleep.WaitUntilAwakeAsync(stoppingToken).ConfigureAwait(false);
                    await Task.Delay(await RunOnceAsync(stoppingToken).ConfigureAwait(false), stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            }
        }

        /// <summary>Runs the job when it is on, and returns how long to wait before the next look.</summary>
        internal async Task<TimeSpan> RunOnceAsync(CancellationToken cancellationToken)
        {
            var dna = _dna();
            var settings = dna?.OASIS?.OChain;
            if (settings?.Enabled != true || settings.Anchoring?.Enabled != true) return TimeSpan.FromMinutes(5); // The DNA may still be loading, or be changed later.
            try
            {
                Guid.TryParse(dna.OASIS.OASISSystemAccountId, out var system);
                var run = await _manager(dna).AnchorFinishedWindowsAsync(system, null, cancellationToken).ConfigureAwait(false);
                if (run.IsError) _log.LogError("OCHAIN anchoring did not run: {Code} {Message}", run.ErrorCode, run.Message);
                else if (run.Result.Failed > 0) _log.LogError("OCHAIN anchored {Anchored} batches and {Failed} failed: {Message}", run.Result.Anchored, run.Result.Failed, run.Message);
                else if (run.Result.Anchored > 0) _log.LogInformation("OCHAIN anchored {Anchored} batches.", run.Result.Anchored);
            }
            catch (Exception error) when (error is not OperationCanceledException) { _log.LogError(error, "OCHAIN anchoring failed. It is tried again at the next run."); }
            return TimeSpan.FromMinutes(Math.Max(1, settings.Anchoring.IntervalMinutes));
        }
    }
}

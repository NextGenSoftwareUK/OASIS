using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.HyperDrive
{
    /// <summary>Executes the ordered durable command inbox through authoritative OASIS domain managers.</summary>
    public sealed class HyperDriveCommandHostedService : BackgroundService
    {
        private readonly ILogger<HyperDriveCommandHostedService> _logger;
        private readonly HyperDriveHostedProviderAccessor _providerAccessor;
        private readonly string _workerId = $"{Environment.MachineName}:{Guid.NewGuid():N}";

        public HyperDriveCommandHostedService(ILogger<HyperDriveCommandHostedService> logger,
            HyperDriveHostedProviderAccessor providerAccessor)
        {
            _logger = logger;
            _providerAccessor = providerAccessor;
        }

        /// <summary>About 24 hours of retries at the longest delay, so an outage is ridden out.</summary>
        public const int MaxCommandAttempts = 345;

        /// <summary>The failed outcome for a command that has used all its attempts; null while it may still be retried.</summary>
        public static HyperDriveCommandOutcome GiveUp(HostedSyncCommandItem command, Exception failure) =>
            command.AttemptCount < MaxCommandAttempts ? null : new HyperDriveCommandOutcome
            {
                OperationId = command.OperationId, Succeeded = false, Code = CodeOf(failure),
                // The player's device sees this; the detail of an unexpected fault stays in the log.
                Message = failure is HyperDriveCommandRetryException ? failure.Message : "The command could not be completed.",
                CompletedUtc = DateTime.UtcNow
            };

        private static string CodeOf(Exception failure) =>
            (failure as HyperDriveCommandRetryException)?.Code ?? "COMMAND_EXECUTION_TRANSIENT";

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (NextGenSoftware.OASIS.API.DNA.OASISDNAManager.OASISDNA?.OASIS?.OASISHyperDriveConfig?.EnableHostedSync != true)
            {
                _logger.LogInformation("Durable hosted HyperDrive command execution is disabled in OASIS DNA.");
                return;
            }
            // Hosted command execution must refuse client-supplied NFT links, value and rarity; the host does not start it otherwise.
            if (NextGenSoftware.OASIS.API.Core.Objects.InventoryClientGrantPolicy.Check(Guid.NewGuid(), Guid.Empty, null, 0m, 1) == null ||
                NextGenSoftware.OASIS.API.Core.Objects.InventoryClientGrantPolicy.Check(Guid.Empty, Guid.Empty, "Legendary", 0m, 1) == null ||
                NextGenSoftware.OASIS.API.Core.Objects.InventoryClientGrantPolicy.Check(Guid.Empty, Guid.Empty, null, 5m, 1) == null)
                throw new InvalidOperationException("Hosted HyperDrive sync is enabled but the inventory grant policy does not refuse client NFT links, value or rarity.");
            var providerResult = await _providerAccessor.GetAsync().ConfigureAwait(false);
            if (providerResult == null || providerResult.IsError || providerResult.Result == null)
            {
                _logger.LogError("HyperDrive command worker is unavailable: {Message}",
                    providerResult?.Message ?? "The hosted command provider could not be activated.");
                return;
            }
            if (!(providerResult.Result is IHostedHyperDriveCommandStore store))
            {
                _logger.LogWarning(
                    "HyperDrive command worker is disabled because active failover provider {ProviderName} does not expose a durable command inbox.",
                    providerResult.Result.ProviderName);
                return;
            }

            var executor = new HyperDriveCommandExecutor(providerResult.Result,
                NextGenSoftware.OASIS.API.DNA.OASISDNAManager.OASISDNA);
            _logger.LogInformation("HyperDrive ordered command worker {WorkerId} started.", _workerId);
            var backoff = new HyperDriveWorkerBackoff();
            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    await NextGenSoftware.OASIS.API.Core.Services.Hosting.IdleSleep.WaitUntilAwakeAsync(stoppingToken);
                    var claim = await store.ClaimCommandsAsync(_workerId, 1, DateTime.UtcNow.AddMinutes(5),
                        stoppingToken).ConfigureAwait(false);
                    if (claim.IsError)
                    {
                        _logger.LogError("HyperDrive command claim failed ({Code}): {Message}", claim.ErrorCode, claim.Message);
                        await Task.Delay(backoff.NextDelay(false), stoppingToken).ConfigureAwait(false);
                        continue;
                    }
                    if (!claim.Result.LeaseAcquired || claim.Result.Items.Count == 0)
                    {
                        await Task.Delay(backoff.NextDelay(false), stoppingToken).ConfigureAwait(false);
                        continue;
                    }
                    var command = claim.Result.Items[0];
                    backoff.NextDelay(true);
                    HyperDriveCommandOutcome outcome = null;
                    try
                    {
                        var execution = executor.ExecuteAsync(command, stoppingToken);
                        Exception renewalFailure = null;
                        while (!execution.IsCompleted)
                        {
                            var interval = Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
                            if (await Task.WhenAny(execution, interval).ConfigureAwait(false) == execution) break;
                            var renewed = await store.RenewCommandLeaseAsync(command.OperationId, _workerId,
                                DateTime.UtcNow.AddMinutes(5), stoppingToken).ConfigureAwait(false);
                            if (renewed.IsError)
                            {
                                renewalFailure = new InvalidOperationException(
                                    $"Command lease renewal failed ({renewed.ErrorCode}): {renewed.Message}",
                                    renewed.Exception);
                                break;
                            }
                        }
                        outcome = await execution.ConfigureAwait(false);
                        if (renewalFailure != null) throw renewalFailure;
                        var completed = await store.CompleteCommandAsync(command.OperationId, _workerId, outcome,
                            stoppingToken).ConfigureAwait(false);
                        if (completed.IsError)
                            throw new InvalidOperationException(
                                $"Command completion could not commit ({completed.ErrorCode}): {completed.Message}",
                                completed.Exception);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
                    catch (Exception ex)
                    {
                        // Specified durable-I/O retry: 2^attempt seconds, capped at five minutes.
                        int seconds = Math.Min(300, 1 << Math.Min(command.AttemptCount, 8));
                        // Only a command that could not be carried out is given up; one that ran is still waiting to be recorded.
                        var abandoned = outcome == null ? GiveUp(command, ex) : null;
                        if (abandoned != null)
                        {
                            var closed = await store.CompleteCommandAsync(command.OperationId, _workerId, abandoned,
                                stoppingToken).ConfigureAwait(false);
                            if (closed.IsError)
                                throw new InvalidOperationException(
                                    $"Command completion could not commit ({closed.ErrorCode}): {closed.Message}",
                                    closed.Exception ?? ex);
                            _logger.LogError(ex, "HyperDrive command {OperationId} failed after {Attempts} attempts ({Code}).",
                                command.OperationId, command.AttemptCount, abandoned.Code);
                            continue;
                        }
                        var failed = await store.FailCommandAttemptAsync(command.OperationId, _workerId,
                            CodeOf(ex), ex.Message, DateTime.UtcNow.AddSeconds(seconds),
                            stoppingToken).ConfigureAwait(false);
                        if (failed.IsError)
                            throw new InvalidOperationException(
                                $"Command retry state could not commit ({failed.ErrorCode}): {failed.Message}",
                                failed.Exception ?? ex);
                        _logger.LogWarning(ex,
                            "HyperDrive command {OperationId} attempt {Attempt} deferred for {DelaySeconds} seconds.",
                            command.OperationId, command.AttemptCount, seconds);
                    }
                }
            }
            finally
            {
                var released = await store.ReleaseCommandWorkerAsync(_workerId, CancellationToken.None)
                    .ConfigureAwait(false);
                if (released.IsError)
                    _logger.LogError("HyperDrive command worker lease release failed ({Code}): {Message}",
                        released.ErrorCode, released.Message);
            }
        }
    }
}

using System;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using ArbitrumProvider = NextGenSoftware.OASIS.API.Providers.ArbitrumOASIS.ArbitrumOASIS_Web3Core;
using CosmosProvider = NextGenSoftware.OASIS.API.Providers.CosmosBlockChainOASIS.CosmosBlockChainOASIS;
using EosioProvider = NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.EOSIOOASIS;
using EthereumProvider = NextGenSoftware.OASIS.API.Providers.EthereumOASIS.EthereumOASIS_Web3Core;
using HoloOasisProvider = NextGenSoftware.OASIS.API.Providers.HoloOASIS.HoloOASIS;
using NearProvider = NextGenSoftware.OASIS.API.Providers.NEAROASIS.NEAROASIS;
using PolkadotProvider = NextGenSoftware.OASIS.API.Providers.PolkadotOASIS.PolkadotOASIS;
using PolygonProvider = NextGenSoftware.OASIS.API.Providers.PolygonOASIS.PolygonOASIS;
using SolanaProvider = NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.SolanaOASIS;
using TonProvider = NextGenSoftware.OASIS.API.Providers.TONOASIS.TONOASIS;
using HederaProvider = NextGenSoftware.OASIS.API.Providers.HashgraphOASIS.HashgraphOASIS;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

/// <summary>Read the existing host registry. Missing/inactive providers do not trigger activation or failover.</summary>
public sealed partial class CqlV1Providers : ICqlV1Providers, ICqlVirtualMappingReader
{
    private readonly ICqlHostedSourceRegistry sources;
    private readonly Microsoft.AspNetCore.Http.IHttpContextAccessor http;
    public CqlV1Providers(ICqlHostedSourceRegistry sources = null, Microsoft.AspNetCore.Http.IHttpContextAccessor http = null)
    {
        this.sources = sources;
        this.http = http;
    }

    public IOASISProvider Resolve(ProviderType? requested)
    {
        var registry = ProviderManager.Instance;
        var provider = requested.HasValue
            ? sources == null ? registry.GetStorageProvider(requested.Value) : sources.Find(requested.Value)
            : registry.CurrentStorageProvider;
        if (provider == null)
            throw new InvalidOperationException("Provider unavailable.");
        // Start the source's sidecar if it is stopped, and keep it until this request's response has been sent.
        var release = requested.HasValue ? CqlSandboxSidecar.Acquire(requested.Value) : null;
        if (release != null)
        {
            var response = http?.HttpContext?.Response;
            if (response == null) release();
            else response.OnCompleted(() => { release(); return System.Threading.Tasks.Task.CompletedTask; });
        }
        // A deferred source was not activated at start-up: activate it now that its sidecar is running.
        // ASP.NET Core has no synchronization context, so waiting here cannot deadlock.
        if (release != null && sources != null && provider is ICosmicReadOnlyQueryActivation { IsQuerySourceActivated: false }
            && CqlSandboxSidecar.IsDeferred(requested.Value))
            sources.ActivateReadSourceAsync(requested.Value, System.Threading.CancellationToken.None).GetAwaiter().GetResult();
        if (!provider.IsProviderActivated
            && (provider is not ICosmicReadOnlyQueryActivation readSource || !readSource.IsQuerySourceActivated))
            throw new InvalidOperationException("Provider unavailable.");
        return provider;
    }

    public HolonManager CreateManager(IOASISProvider provider)
        => CreateQueryManager(OASISBootLoader.OASISBootLoader.OASISDNA, ProviderManager.Instance);

    internal static HolonManager CreateQueryManager(NextGenSoftware.OASIS.API.DNA.OASISDNA dna, ProviderManager registry)
    {
        if (dna?.OASIS?.HyperDriveMode != NextGenSoftware.OASIS.API.DNA.HyperDriveModes.V2)
            throw new InvalidOperationException("CQL requires Hyperdrive V2.");
        // CQL dispatch owns an explicit, already-admitted adapter snapshot.
        // Supplying it to the storage-manager constructor would register it,
        // activate it or subscribe persistent events as a constructor side effect.
        // In particular a read-only representation must never replace or conflict
        // with a wallet-backed canonical provider of the same enum type.
        return new HolonManager(null, dna, registry);
    }
}

// Concrete host composition stays with the production provider resolver.
// Loopback demo hosts supply their own registry and do not reference BootLoader.
/// <summary>Registers explicitly enrolled CQL-only sources without switching the default
/// provider or editing replication/failover lists. Registry owns provider lifetime.</summary>
public sealed class CqlHostedSourceRegistry : ICqlHostedSourceRegistry
{
    private readonly IReadOnlyDictionary<ProviderType, CqlReadSourceProfile> profiles;
    private readonly CqlPublicReadCatalogue holoOasisCatalogue;
    private readonly HoloOasisProvisioning provisionManagedHoloOasis;
    private readonly string solanaPublicAccountConfiguration;
    private readonly string ethereumPublicAccountConfiguration;
    private readonly string polygonPublicAccountConfiguration;
    private readonly string arbitrumPublicAccountConfiguration;
    private readonly string nearPublicAccountConfiguration;
    private readonly string eosioPublicAccountConfiguration;
    private readonly string cosmosPublicValidatorConfiguration;
    private readonly string polkadotPublicHeaderConfiguration;
    private readonly string tonPublicHeaderConfiguration;
    private readonly string hederaPublicAccountConfiguration;

    private readonly ILogger<CqlHostedSourceRegistry> logger;

    public CqlHostedSourceRegistry(IEnumerable<CqlReadSourceProfile> profiles = null)
        : this(profiles, NullLogger<CqlHostedSourceRegistry>.Instance) { }

    public CqlHostedSourceRegistry(IEnumerable<CqlReadSourceProfile> profiles, ILogger<CqlHostedSourceRegistry> logger,
        IEnumerable<CqlPublicReadCatalogue> publicCatalogues = null, IConfiguration configuration = null,
        HoloOasisProvisioning provisionManagedHoloOasis = null)
    {
        this.profiles = (profiles ?? Array.Empty<CqlReadSourceProfile>())
            .ToDictionary(profile => profile.Storage.ProviderType.Value);
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        this.provisionManagedHoloOasis = provisionManagedHoloOasis;
        holoOasisCatalogue = publicCatalogues?.SingleOrDefault(catalogue => catalogue.Provider == ProviderType.HoloOASIS);
        solanaPublicAccountConfiguration = configuration?["CQL_SOLANA_PUBLIC_SOURCE_JSON"];
        ethereumPublicAccountConfiguration = configuration?["CQL_ETHEREUM_PUBLIC_SOURCE_JSON"];
        polygonPublicAccountConfiguration = configuration?["CQL_POLYGON_PUBLIC_SOURCE_JSON"];
        arbitrumPublicAccountConfiguration = configuration?["CQL_ARBITRUM_PUBLIC_SOURCE_JSON"];
        nearPublicAccountConfiguration = configuration?["CQL_NEAR_PUBLIC_SOURCE_JSON"];
        eosioPublicAccountConfiguration = configuration?["CQL_EOSIO_PUBLIC_SOURCE_JSON"];
        cosmosPublicValidatorConfiguration = configuration?["CQL_COSMOS_PUBLIC_SOURCE_JSON"];
        polkadotPublicHeaderConfiguration = configuration?["CQL_POLKADOT_PUBLIC_SOURCE_JSON"];
        tonPublicHeaderConfiguration = configuration?["CQL_TON_PUBLIC_SOURCE_JSON"];
        hederaPublicAccountConfiguration = configuration?["CQL_HEDERA_PUBLIC_SOURCE_JSON"];
    }

    // BootLoader registration mutates shared ProviderManager state, so only that
    // step is serialized. Source-owned provisioning (the HoloOASIS conductor takes
    // minutes on a cold start) and per-instance health checks run outside the lane,
    // so one slow source cannot keep unrelated enrolled sources NOT_READY.
    private readonly SemaphoreSlim bootLoaderRegistration = new(1, 1);

    public bool HasIndependentActivation(ProviderType provider) => true;

    public IOASISProvider Find(ProviderType provider)
        => profiles.TryGetValue(provider, out var profile) ? profile.Storage
            : ProviderManager.Instance.GetStorageProvider(provider);

    public async Task PrepareReadSourceAsync(ProviderType provider, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (profiles.ContainsKey(provider)) return;
        var registration = await OASISBootLoader.OASISBootLoader.RegisterProviderAsync(provider,
            activateProviderIfOASISProviderBootTypeIsHot: false);
        if (registration == null || registration.IsError || registration.Result == null)
            throw new InvalidOperationException("CQL_SOURCE_REGISTRATION_FAILED");
        // HoloOASIS describes its public query from the reviewed record IDs, without a running conductor.
        if (registration.Result is HoloOasisProvider holoOasis && holoOasis.QueryCapabilities == null
            && holoOasisCatalogue?.CopyRecordIds() is { Length: > 0 } recordIds)
            holoOasis.ConfigurePublicQuery(recordIds[0], recordIds.ToHashSet());
    }

    public async Task ActivateReadSourceAsync(ProviderType provider, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var sidecar = await CqlSandboxSidecar.AcquireAsync(provider, cancellationToken);
        IOASISProvider storage;
        if (profiles.TryGetValue(provider, out var profile)) storage = profile.Storage;
        else
        {
            // Provision through the serialized HoloOASIS activation path.
            if (provider == ProviderType.HoloOASIS && provisionManagedHoloOasis != null)
                await provisionManagedHoloOasis(cancellationToken);

            await bootLoaderRegistration.WaitAsync(cancellationToken);
            try
            {
                var registration = provider == ProviderType.PolkadotOASIS && polkadotPublicHeaderConfiguration != null
                    ? await OASISBootLoader.OASISBootLoader.RegisterPolkadotPublicReaderAsync(polkadotPublicHeaderConfiguration)
                    : await OASISBootLoader.OASISBootLoader.RegisterProviderAsync(provider,
                        activateProviderIfOASISProviderBootTypeIsHot: false);
                if (registration == null || registration.IsError || registration.Result == null)
                    throw new InvalidOperationException("CQL_SOURCE_REGISTRATION_FAILED");
                storage = registration.Result;
                if (storage is HoloOasisProvider holoOasis && holoOasis.QueryCapabilities == null
                    && holoOasisCatalogue?.CopyRecordIds() is { Length: > 0 } recordIds)
                {
                    holoOasis.ConfigurePublicQuery(recordIds[0], recordIds.ToHashSet());
                }
                if (storage is SolanaProvider solana && solana.QueryCapabilities == null &&
                    solanaPublicAccountConfiguration != null)
                {
                    solana.ConfigurePublicAccountQuery(solanaPublicAccountConfiguration);
                }
                if (storage is EthereumProvider ethereum && ethereumPublicAccountConfiguration != null)
                    ethereum.ConfigurePublicAccountQuery(ethereumPublicAccountConfiguration);
                if (storage is PolygonProvider polygon && polygonPublicAccountConfiguration != null)
                    polygon.ConfigurePublicAccountQuery(polygonPublicAccountConfiguration);
                if (storage is ArbitrumProvider arbitrum && arbitrumPublicAccountConfiguration != null)
                    arbitrum.ConfigurePublicAccountQuery(arbitrumPublicAccountConfiguration);
                if (storage is NearProvider near && nearPublicAccountConfiguration != null)
                    near.ConfigurePublicAccountQuery(nearPublicAccountConfiguration);
                if (storage is EosioProvider eosio && eosioPublicAccountConfiguration != null)
                    eosio.ConfigurePublicAccountQuery(eosioPublicAccountConfiguration);
                if (storage is CosmosProvider cosmos && cosmosPublicValidatorConfiguration != null)
                    cosmos.ConfigurePublicValidatorQuery(cosmosPublicValidatorConfiguration);
                if (storage is PolkadotProvider polkadot && polkadotPublicHeaderConfiguration != null)
                    polkadot.ConfigurePublicHeaderQuery(polkadotPublicHeaderConfiguration);
                if (storage is TonProvider ton && tonPublicHeaderConfiguration != null)
                    ton.ConfigurePublicHeaderQuery(tonPublicHeaderConfiguration);
                if (storage is HederaProvider hedera && hederaPublicAccountConfiguration != null)
                    hedera.ConfigurePublicAccountQuery(hederaPublicAccountConfiguration);
            }
            finally { bootLoaderRegistration.Release(); }
        }
        if (storage.ProviderType?.Value != provider || storage is not ICosmicQueryStorageProvider adapter
            || adapter.QueryProviderType != provider || adapter.QueryCapabilities == null
            || storage is not ICosmicReadOnlyQueryActivation activationProvider)
            throw new InvalidOperationException("CQL_SOURCE_ADAPTER_INVALID");
        cancellationToken.ThrowIfCancellationRequested();
        // Activation is an instance/schema health check, not a user query or business save.
        // Await the owning provider operation; do not detach it on an observation timeout.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        var policy = profile?.ActivationPolicy ?? CqlReadSourceActivationPolicy.None;
        for (int attempt = 1; ; attempt++)
        {
            // One shared30s budget includes every health-check attempt and delay.
            // Each native operation is awaited before any subsequent attempt.
            deadline.Token.ThrowIfCancellationRequested();
            var activation = await activationProvider.ActivateQuerySourceAsync(deadline.Token);
            cancellationToken.ThrowIfCancellationRequested();
            if (activation != null && !activation.IsError && activation.Result && activationProvider.IsQuerySourceActivated)
                return;
            var failure = new InvalidOperationException("CQL_SOURCE_ACTIVATION_FAILED", activation?.Exception);
            int? status = policy.RetryStatus(activation?.Exception, attempt);
            if (!status.HasValue || deadline.IsCancellationRequested) throw failure;
            CqlNativeFailureDiagnostics.Record(logger, provider, true, failure);
            logger.LogWarning(new EventId(4832, "CqlSourceActivationRetry"),
                "CQL source activation retry provider={Provider} completedAttempt={Attempt} maximumAttempts={MaximumAttempts} delayMilliseconds={DelayMilliseconds} httpStatus={HttpStatus}",
                provider, attempt, policy.MaximumAttempts, (int)policy.RetryDelay.TotalMilliseconds, status.Value);
            await Task.Delay(policy.RetryDelay, deadline.Token);
        }
    }
}

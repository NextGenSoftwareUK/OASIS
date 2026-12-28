using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.Holochain.HoloNET.Client;
using NextGenSoftware.Holochain.HoloNET.Client.Data.Admin.Requests.Objects;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.Utilities;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using CanonicalHoloOasis = NextGenSoftware.OASIS.API.Providers.HoloOASIS.HoloOASIS;
using IoFile = System.IO.File;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

public delegate Task HoloOasisProvisioning(CancellationToken cancellationToken);

internal sealed class HoloOasisDevelopmentConductor
{
    // Production mirrors Development: the WEB4 service runs the same live conductor in both.
    private static readonly Guid[] ConductorEnvironmentIds =
    [
        new("a31011a2-d047-4057-b5e8-57d52ebcfefe"), // dev
        new("86de55b2-51e3-4c83-ae6b-806d554349cc"), // production
    ];
    private static readonly Guid Web4ServiceId = new("5123199a-43c4-4439-9921-e10e2aec7841");

    // The retained Development DHT took 73 seconds to initialize before its cell ran.
    // Keep this readiness budget separate from the HoloNET admin bind timeout.
    private static readonly TimeSpan PersistedCellReadinessBudget = TimeSpan.FromSeconds(480);

    private const string StateDirectory = "/data/COSMIC/HoloOasisCql";
    /// <summary>
    /// The conductor's data root. It is thrown away and created empty at a start only while StateKindFile says it holds nothing
    /// but the three teaching records, which ProvisionAsync re-creates: an empty root is ready in about 20 seconds. Anything else
    /// saved through HoloOASIS is kept, although re-opening kept state makes Holochain's SQLite workers re-read the saved,
    /// encrypted databases for minutes (dev, 13 December 2026: up to 254 s).
    /// </summary>
    internal const string ConductorDataDirectory = StateDirectory + "/state";
    // Beside the data root. Only the exact text TeachingOnly lets a start wipe the root; anything else, or no file, keeps it.
    internal const string StateKindFile = StateDirectory + "/state-kind";
    internal const string TeachingOnly = "teaching-only";
    internal const string HoldsData = "holds-data";
    private const string AdminEndpoint = "ws://127.0.0.1:65464";
    private const string PublicBootstrap = "https://dev-test-bootstrap2.holochain.org";
    private const string PublicRelay = "https://use1-1.relay.n0.iroh-canary.iroh.link/";

    // Offline, the default: bootstrap and relay are Holochain's own server on this computer, so the conductor is given no other.
    // HyperNET's signals need a relay even between agents of one conductor, so the addresses are never simply left empty.
    internal static string ConductorConfiguration(string bootstrapUrl, string relayUrl, bool offline) => $"""
        tracing_override: "warn,holochain::conductor::conductor=info"
        data_root_path: /data/COSMIC/HoloOasisCql/state
        keystore:
          type: lair_server_in_proc
        admin_interfaces:
          - driver:
              type: websocket
              port: 65464
              danger_bind_addr: 127.0.0.1
              allowed_origins: "*"
        network:
          bootstrap_url: {bootstrapUrl}
          relay_url: {relayUrl}
        """ + (offline ? "\n  advanced:\n    irohTransport:\n      relayAllowPlainText: true\n" : "\n");

    /// <summary>OASIS.StorageProviders.HoloOASIS.HostedConductorNetwork from the DNA: "Offline" (default) or "Public".</summary>
    internal static bool IsOffline(string dnaJson)
    {
        var value = new HoloOASISProviderSettings().HostedConductorNetwork;
        if (!string.IsNullOrWhiteSpace(dnaJson))
        {
            using var document = JsonDocument.Parse(dnaJson);
            if (document.RootElement.TryGetProperty("OASIS", out var oasis) && oasis.TryGetProperty("StorageProviders", out var providers)
                && providers.TryGetProperty("HoloOASIS", out var holo) && holo.TryGetProperty("HostedConductorNetwork", out var setting))
                value = setting.GetString();
        }
        return value switch
        {
            "Offline" => true,
            "Public" => false,
            _ => throw new InvalidOperationException("OASIS.StorageProviders.HoloOASIS.HostedConductorNetwork must be Offline or Public.")
        };
    }

    private readonly bool _offline;
    private HoloOasisLocalRelay _relay;

    internal int? RelayProcessId => _relay?.ProcessId;

    private TeachingAdmin _admin;
    private FileStream _stateLease;
    private readonly bool _useBootLoader;

    private readonly int _memoryLimitMb;

    /// <summary>CQL_HOLOOASIS_LOCAL_DEMO__MemoryLimitMb. WEB4 and everything beside it share one container's memory, so the conductor may not use all of it.</summary>
    internal const int DefaultMemoryLimitMb = 1500;     // CI image test 47965512469: 1,200 was too low once a visitor had used every feature (the conductor was stopped mid-run)

    private HoloOasisDevelopmentConductor(bool useBootLoader, int memoryLimitMb, bool offline)
    {
        _offline = offline;
        _useBootLoader = useBootLoader;
        _memoryLimitMb = memoryLimitMb;
    }

    public static HoloOasisDevelopmentConductor CreateIfEnabled(IConfiguration configuration)
    {
        if (!configuration.GetValue<bool>("CQL_HOLOOASIS_LOCAL_DEMO:Enabled"))
            return null;

        if (!OperatingSystem.IsLinux() ||
            !Guid.TryParse(configuration["RAILWAY_ENVIRONMENT_ID"], out var environmentId) ||
            !ConductorEnvironmentIds.Contains(environmentId) ||
            !Guid.TryParse(configuration["RAILWAY_SERVICE_ID"], out var serviceId) ||
            serviceId != Web4ServiceId)
            throw new InvalidOperationException("The local HoloOASIS conductor is only enabled on Linux WEB4 (dev or production).");

        var useBootLoader = configuration.GetValue<bool>("CQL_HOLOOASIS_LOCAL_DEMO:UseBootLoader");
        if (useBootLoader)
            ValidateBootLoaderConfiguration(configuration);
        var conductor = new HoloOasisDevelopmentConductor(useBootLoader, configuration.GetValue("CQL_HOLOOASIS_LOCAL_DEMO:MemoryLimitMb", DefaultMemoryLimitMb),
            IsOffline(configuration["OASIS_DNA_JSON"]));
        CanonicalHoloOasis.BeforeWrite = conductor.MarkStateHoldsData;
        return conductor;
    }

    private Guid[] _teachingIds = [];
    private volatile bool _provisioning;
    private static readonly object StateKindLock = new();

    /// <summary>
    /// Temporary, until HyperDrive has its own conductor.
    /// The HyperDrive lists in force (whatever the mode) that would send real data to HoloOASIS. This conductor is shared
    /// with the public sandbox, so while there is one, nothing may be written to it: HyperDrive needs its own conductor first.
    /// </summary>
    internal static IReadOnlyList<string> HyperDriveListsNamingHoloOasis(ProviderManager providers)
    {
        var lists = new (bool Enabled, string Name, Func<List<EnumValue<ProviderType>>> Read)[]
        {
            (providers.IsAutoFailOverEnabled, "failover", providers.GetProviderAutoFailOverList),
            (providers.IsAutoFailOverEnabled, "avatar login failover", providers.GetProviderAutoFailOverListForAvatarLogin),
            (providers.IsAutoFailOverEnabled, "email check failover", providers.GetProviderAutoFailOverListForCheckIfEmailAlreadyInUse),
            (providers.IsAutoFailOverEnabled, "username check failover", providers.GetProviderAutoFailOverListForCheckIfUsernameAlreadyInUse),
            (providers.IsAutoFailOverEnabled, "system account check failover", providers.GetProviderAutoFailOverListForCheckIfOASISSystemAccountExists),
            (providers.IsAutoReplicationEnabled, "replication", providers.GetProvidersThatAreAutoReplicating),
            (providers.IsAutoLoadBalanceEnabled, "load balancing", providers.GetProviderAutoLoadBalanceList)
        };
        return lists.Where(list => list.Enabled && list.Read().Any(provider => provider.Value == ProviderType.HoloOASIS))
            .Select(list => list.Name).ToArray();
    }

    /// <summary>Whether the kept state may hold more than the teaching records, so it is not wiped and opens slowly.</summary>
    public static bool StateHoldsData => Directory.Exists(ConductorDataDirectory) && !IsTeachingOnly();

    private static bool IsTeachingOnly() => IoFile.Exists(StateKindFile) && IoFile.ReadAllText(StateKindFile) == TeachingOnly;

    /// <summary>Wipes the data root only when it is known to hold nothing of value; a new, empty one is marked as such.</summary>
    internal static void PrepareState()
    {
        var fresh = !Directory.Exists(ConductorDataDirectory) || !Directory.EnumerateFileSystemEntries(ConductorDataDirectory).Any();
        if (!fresh && !IsTeachingOnly())
            return;
        RemoveTeachingDirectory(ConductorDataDirectory);
        Directory.CreateDirectory(ConductorDataDirectory);
        WriteStateKind(TeachingOnly);
    }

    private static void WriteStateKind(string kind)
    {
        Directory.CreateDirectory(StateDirectory);
        using var file = new FileStream(StateKindFile, FileMode.Create, FileAccess.Write, FileShare.Read);
        file.Write(System.Text.Encoding.ASCII.GetBytes(kind));
        file.Flush(flushToDisk: true);
    }

    // Runs before every HoloOASIS change. Saving a teaching record (provisioning) leaves the state disposable.
    private void MarkStateHoldsData(Guid id, bool delete)
    {
        var shared = HyperDriveListsNamingHoloOasis(ProviderManager.Instance);
        if (shared.Count > 0)
            throw new InvalidOperationException($"Nothing was saved to HoloOASIS: HyperDrive has it turned on for {string.Join(", ", shared)}, " +
                "and this conductor is shared with the public sandbox. Give HyperDrive its own conductor first, or take HoloOASIS out of those lists.");
        if (_teachingIds.Contains(id))
        {
            // Provisioning alone writes them: a changed teaching record would stop every later start, now that state is kept.
            if (delete || !_provisioning)
                throw new InvalidOperationException("The HoloOASIS teaching records cannot be changed or deleted.");
            return;
        }
        try
        {
            lock (StateKindLock)
                if (!IoFile.Exists(StateKindFile) || IoFile.ReadAllText(StateKindFile) != HoldsData)
                    WriteStateKind(HoldsData);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException("Nothing was saved to HoloOASIS: it could not record that its state now holds data, so a restart could delete it.", error);
        }
    }

    public bool UsesBootLoader => _useBootLoader;

    /// <summary>The conductor of this process, once it has been started.</summary>
    public static HoloOasisDevelopmentConductor Current { get; private set; }

    private readonly SemaphoreSlim _sandboxReading = new(1, 1);
    private (string Instance, CanonicalHoloOasis Provider, HoloNETClientAppAgent App) _sandboxReader;

    /// <summary>Reads a holon the HoloNET sandbox saved, with the same HoloOASIS provider WEB4 uses for its own data, on the sandbox's app.
    /// One connection is kept for each time the sandbox installs its app, because each new one leaves the conductor listening on one more port.</summary>
    public async Task<OASISResult<IHolon>> ReadSandboxHolonAsync(string appId, string instance, Guid id)
    {
        if (!appId.StartsWith("sbx-", StringComparison.Ordinal))
            throw new ArgumentException("Only the HoloNET sandbox's own apps can be read here.", nameof(appId));
        await _sandboxReading.WaitAsync();
        try
        {
            if (_sandboxReader.Instance != instance || _sandboxReader.App?.State != System.Net.WebSockets.WebSocketState.Open)
            {
                await CloseSandboxReaderAsync();
                var connected = await _admin.InstallEnableSignAttachAndConnectToHappAsync(appId,
                    Path.Combine(AppContext.BaseDirectory, "OASIS_hAPP", "oasis.happ"), "oasis", CapGrantAccessType.Assigned,
                    uninstallhAppIfAlreadyInstalled: false, log: false);
                if (connected is not { IsError: false, IsAppConnected: true } || connected.HoloNETClientAppAgent is not HoloNETClientAppAgent app)
                    throw new InvalidOperationException("WEB4 could not connect to the sandbox's app: " + connected?.Message);
                var provider = new CanonicalHoloOasis(null, app, useHoloNetwork: false);
                _sandboxReader = (instance, provider, app);
                var activated = await provider.ActivateProviderAsync();
                if (activated.IsError || !activated.Result)
                    throw new InvalidOperationException("WEB4's HoloOASIS provider did not start on the sandbox's app: " + activated.Message);
            }
            return await _sandboxReader.Provider.LoadHolonAsync(id, loadChildren: false, recursive: false);
        }
        finally { _sandboxReading.Release(); }
    }

    private async Task CloseSandboxReaderAsync()
    {
        var app = _sandboxReader.App;
        _sandboxReader = default;
        if (app != null)
            await app.DisconnectAsync();
    }

    /// <summary>The admin connection closes when the conductor's process ends.</summary>
    public bool IsAlive => _admin?.State == System.Net.WebSockets.WebSocketState.Open && _relay is not { IsRunning: false };

    public async Task StartAndProvisionAsync(IConfiguration configuration, CancellationToken cancellationToken)
    {
        if (_admin != null)
            return;

        await StartAsync(cancellationToken);
        try
        {
            await ProvisionAsync(configuration, cancellationToken);
        }
        catch
        {
            await StopAsync();
            throw;
        }
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Directory.Exists("/data"))
            throw new InvalidOperationException("The HoloOASIS teaching conductor requires the WEB4 data volume.");

        Directory.CreateDirectory(StateDirectory);
        _stateLease = IoFile.Open(Path.Combine(StateDirectory, "web4.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        try
        {
            // Under the lease, before the conductor runs: nothing else can have the folder open.
            PrepareState();
            var configPath = Path.Combine(StateDirectory, "conductor-config.yaml");
            if (_offline)
                _relay = await HoloOasisLocalRelay.StartAsync(Path.Combine(StateDirectory, "relay"), cancellationToken);
            await IoFile.WriteAllTextAsync(configPath,
                ConductorConfiguration(_relay?.Url ?? PublicBootstrap, _relay?.Url ?? PublicRelay, _offline), cancellationToken);
            _admin = new TeachingAdmin(new HoloNETDNA
            {
                HolochainConductorMode = HolochainConductorModeEnum.UseSystemGlobal,
                HolochainConductorAdminURI = AdminEndpoint,
                HolochainConductorConfigPath = configPath,
                HolochainConductorVersion = "0.7.1",
                AutoStartHolochainConductor = true,
                AutoShutdownHolochainConductor = true,
                AutoDownloadConductor = true,
                SecondsToWaitForHolochainConductorToStart = 60,
                LogToConsole = false,
                LogToFile = false
            });
            var connecting = System.Diagnostics.Stopwatch.StartNew();
            var connection = await _admin.ConnectAsync(AdminEndpoint);
            Console.WriteLine($"[HoloOASIS startup] conductor started and admin connected after {connecting.Elapsed.TotalSeconds:F1}s");
            cancellationToken.ThrowIfCancellationRequested();
            if (connection == null || connection.IsError || !connection.IsConnected)
                throw new InvalidOperationException("The local HoloOASIS teaching conductor did not accept its admin connection.");
            StopConductorBeforeWeb4WhenMemoryRunsOut();
            _ = LimitMemoryAsync(_admin);
            await RemoveSandboxAppsAsync();
            Current = this;
        }
        catch
        {
            await StopAsync();
            throw;
        }
    }

    // If the container runs out of memory, Linux kills the process with the highest score. A process may always raise its child's.
    private static void StopConductorBeforeWeb4WhenMemoryRunsOut()
    {
        foreach (var process in System.Diagnostics.Process.GetProcessesByName("holochain"))
            using (process)
                try { IoFile.WriteAllText($"/proc/{process.Id}/oom_score_adj", "1000"); }
                catch (IOException error) { Console.WriteLine($"[HoloOASIS startup] could not set the conductor's memory priority: {error.Message}"); }
    }

    // A container gives its processes no limit of their own. A conductor over the limit is stopped here, and the next use starts a fresh one.
    private async Task LimitMemoryAsync(TeachingAdmin admin)
    {
        while (ReferenceEquals(_admin, admin) && admin.State == System.Net.WebSockets.WebSocketState.Open)
        {
            foreach (var process in System.Diagnostics.Process.GetProcessesByName("holochain"))
                using (process)
                    try
                    {
                        var used = AnonymousMemoryMb(await IoFile.ReadAllTextAsync($"/proc/{process.Id}/status"));
                        if (used <= _memoryLimitMb) continue;
                        Console.WriteLine($"[HoloOASIS] the conductor uses {used} MB, over its limit of {_memoryLimitMb} MB, so it is stopped.");
                        process.Kill();
                    }
                    catch (Exception error) when (error is IOException or InvalidOperationException or System.ComponentModel.Win32Exception) { /* It has already exited. */ }
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
    }

    /// <summary>The memory Linux cannot take back, from /proc/[pid]/status. Not the file cache.</summary>
    internal static long AnonymousMemoryMb(string status)
    {
        var line = status.Split('\n').FirstOrDefault(value => value.StartsWith("RssAnon:", StringComparison.Ordinal));
        return line == null ? 0 : long.Parse(new string(line.Where(char.IsAsciiDigit).ToArray())) / 1024;
    }

    // The HoloNET sandbox removes its own apps when it stops. This removes what a crash left, also when the sandbox has since been turned off.
    private async Task RemoveSandboxAppsAsync()
    {
        var apps = await _admin.ListAppsAsync(AppStatusFilter.All);
        if (apps.IsError)
            throw new InvalidOperationException($"The conductor could not list installed apps. {apps.Message}");
        foreach (var id in apps.Apps.Select(app => app.installed_app_id).Where(id => id.StartsWith("sbx-", StringComparison.Ordinal)).ToArray())
        {
            var removed = await _admin.UninstallAppAsync(id);
            if (removed.IsError)
                Console.WriteLine($"[HoloOASIS startup] could not remove the sandbox app {id}: {removed.Message}");
        }
    }

    public async Task<IReadOnlyDictionary<string, string>> ProvisionAsync(
        IConfiguration configuration, CancellationToken cancellationToken)
    {
        if (configuration.GetSection("CQL_HOLOOASIS_QUERY").Exists())
            throw new InvalidOperationException("Select one HoloOASIS reader configuration.");

        var catalogueServices = new ServiceCollection();
        CqlPublicReadCatalogue.Enroll(catalogueServices, configuration);
        using var catalogueProvider = catalogueServices.BuildServiceProvider();
        var ids = catalogueProvider.GetServices<CqlPublicReadCatalogue>()
            .SingleOrDefault(catalogue => catalogue.Provider == ProviderType.HoloOASIS)?.CopyRecordIds();
        if (ids is not { Length: 3 })
            throw new InvalidOperationException("The HoloOASIS teaching catalogue requires three reviewed public IDs.");
        _teachingIds = ids;

        cancellationToken.ThrowIfCancellationRequested();
        const string appId = CanonicalHoloOasis.OASIS_HAPP_ID;
        var bundle = Path.Combine(AppContext.BaseDirectory, "OASIS_hAPP", "oasis.happ");
        HoloNETClientAppAgent app = null;
        var phases = new StartupPhaseTimer();
        try
        {
            await _admin.WaitForPersistedCellAsync(appId, cancellationToken);
            phases.Mark("persisted cell running");
            var installed = await _admin.InstallEnableSignAttachAndConnectToHappAsync(appId, bundle, "oasis",
                CapGrantAccessType.Assigned, uninstallhAppIfAlreadyInstalled: false, log: false);
            app = installed?.HoloNETClientAppAgent as HoloNETClientAppAgent;
            if (installed == null || installed.IsError || !installed.IsSuccess || app == null)
                throw new InvalidOperationException("The verified HoloOASIS teaching app could not be installed or resumed.");
            phases.Mark("app installed or resumed");
            var writer = new CanonicalHoloOasis(null, app, useHoloNetwork: false);
            var activation = await writer.ActivateProviderAsync();
            if (activation.IsError || !activation.Result)
                throw new InvalidOperationException("The verified HoloOASIS teaching app could not be activated.");
            phases.Mark("provider activated");

            _provisioning = true;
            for (var index = 0; index < ids.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var id = ids[index];
                var name = $"HoloOASIS teaching holon {index + 1}";
                var existing = await writer.LoadHolonAsync(id, loadChildren: false, recursive: false);
                if (existing.ErrorCode == OASISResultErrorCodes.RecordNotFound && existing.Exception == null &&
                    existing.Result == null)
                {
                    var saved = await writer.SaveHolonAsync(new Holon { Id = id, Name = name, IsPublic = true },
                        saveChildren: false);
                    if (saved.IsError || saved.Result?.Id != id)
                        throw new InvalidOperationException($"A synthetic HoloOASIS teaching holon could not be saved. {saved.Message}");
                }
                else if (existing.IsError || existing.Result is not { IsPublic: true, IsDeleted: false } row ||
                    row.Id != id || row.Name != name)
                    throw new InvalidOperationException("An existing holon does not match the dedicated teaching fixture.");
            }

            phases.Mark("teaching fixture verified");
            Console.WriteLine($"[HoloOASIS startup] {phases} last conductor milestone: {DescribeNativeStartup(_admin.ConductorOutput)}");
            var endpoint = app.EndPoint;
            if (!endpoint.IsLoopback || endpoint.Scheme != "ws")
                throw new InvalidOperationException("The local HoloOASIS teaching app interface must use loopback.");
            if (_useBootLoader)
                return new Dictionary<string, string>();

            var dna = app.ConvertHoloHashToBytes(app.HoloNETDNA.DnaHash);
            var agent = app.ConvertHoloHashToBytes(app.HoloNETDNA.AgentPubKey);
            var credentials = await _admin.GrantReaderAsync(dna, agent);
            var token = await _admin.IssueAppAuthenticationTokenAsync(appId);
            if (token.IsError || token.TokenIssued?.token is not { Length: > 0 } appToken)
                throw new InvalidOperationException("The conductor did not issue a teaching app token.");

            const string prefix = "CQL_HOLOOASIS_QUERY:";
            return new Dictionary<string, string>
            {
                [prefix + "Endpoint"] = endpoint.AbsoluteUri,
                [prefix + "InstalledAppId"] = appId,
                [prefix + "Zome"] = "oasis",
                [prefix + "ProbeId"] = ids[0].ToString("D"),
                [prefix + "DnaHash"] = Convert.ToBase64String(dna),
                [prefix + "AgentKey"] = Convert.ToBase64String(agent),
                [prefix + "AppToken"] = Convert.ToBase64String(appToken),
                [prefix + "CapabilitySecret"] = Convert.ToBase64String(credentials.CapSecret),
                [prefix + "SigningKey"] = Convert.ToBase64String(credentials.SigningKey),
                [prefix + "SigningPrivateKey"] = Convert.ToBase64String(credentials.KeyPair.PrivateKey)
            };
        }
        finally
        {
            _provisioning = false;
            if (app != null)
                await app.DisconnectAsync();
        }
    }

    private static void ValidateBootLoaderConfiguration(IConfiguration configuration)
    {
        var json = configuration["OASIS_DNA_JSON"];
        if (string.IsNullOrWhiteSpace(json))
            throw new InvalidOperationException("Managed HoloOASIS BootLoader mode requires WEB4 DNA configuration.");

        HoloOASISProviderSettings settings;
        try
        {
            settings = Newtonsoft.Json.JsonConvert.DeserializeObject<OASISDNA>(json)?.OASIS?.StorageProviders?.HoloOASIS;
        }
        catch (Newtonsoft.Json.JsonException)
        {
            throw new InvalidOperationException("The WEB4 DNA configuration could not be parsed.");
        }
        if (settings?.LocalNodeURI != AdminEndpoint || !settings.UseLocalNode || settings.UseHoloNetwork ||
            !settings.HoloNETORMUseReflection)
        {
            throw new InvalidOperationException("Managed HoloOASIS BootLoader mode requires the managed admin URI, local conductor mode and the reviewed ORM mapping.");
        }
    }

    /// <summary>
    /// Deletes the teaching conductor's data root. Only that exact folder is accepted, and never through a link, so no other
    /// /data path (the downloaded conductor, the HoloNET sandbox's state) can be removed by a wrong value.
    /// </summary>
    internal static void RemoveTeachingDirectory(string path)
    {
        var full = Path.GetFullPath(path);
        if (full != ConductorDataDirectory)
            throw new InvalidOperationException($"Refusing to delete {full}: it is not a HoloOASIS teaching conductor folder.");
        var folder = new DirectoryInfo(full);
        if (!folder.Exists)
            return;
        if (folder.LinkTarget != null || new DirectoryInfo(StateDirectory).LinkTarget != null)
            throw new InvalidOperationException($"Refusing to delete {full}: it is reached through a link.");
        folder.Delete(recursive: true);
    }

    public async Task StopAsync()
    {
        var admin = Interlocked.Exchange(ref _admin, null);
        try
        {
            await CloseSandboxReaderAsync();
            if (admin != null)
                await admin.DisconnectAsync();
        }
        finally
        {
            Interlocked.Exchange(ref _relay, null)?.Dispose();
            Interlocked.Exchange(ref _stateLease, null)?.Dispose();
        }
    }

    internal static string DescribeNativeStartup(string output)
    {
        var milestones = new (string Message, string Stage)[]
        {
            ("Conductor startup: apps enabled.", "apps enabled"),
            ("network join task", "network join started"),
            ("Creating a cell", "cell creation started"),
            ("Conductor startup: app interfaces started.", "app interfaces restored"),
            ("Conductor startup: admin interface(s) added.", "admin bound"),
            ("Conductor startup: Ribosomes loaded.", "ribosomes loaded")
        };
        foreach (var (message, stage) in milestones)
            if (output.Contains(message, StringComparison.Ordinal))
                return stage;

        return "no startup marker retained";
    }

    private sealed class TeachingAdmin(HoloNETDNA dna) : HoloNETClientAdmin(dna)
    {
        protected override bool CaptureTimedConductorSpans => true;

        public string ConductorOutput => GetConductorOutput();

        public async Task WaitForPersistedCellAsync(string appId, CancellationToken cancellationToken)
        {
            using var readiness = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            readiness.CancelAfter(PersistedCellReadinessBudget);
            var apps = await ListAppsAsync(AppStatusFilter.All).WaitAsync(readiness.Token);
            if (apps.IsError)
                throw new InvalidOperationException($"The conductor could not list installed apps. {apps.Message}");
            var app = apps.Apps.SingleOrDefault(candidate => candidate.installed_app_id == appId);
            // Holochain opens the admin listener before starting previously enabled cells.
            // EnableApp is a no-op for an already enabled app, so wait for its exact live cell.
            if (app?.AppStatus != AppInfoStatusEnum.Running)
                return;
            var expectedCell = app.CellId;
            if (expectedCell is not { Length: 2 })
                throw new InvalidOperationException("The enabled HoloOASIS teaching app has no provisioned cell.");

            var completedPolls = 0;
            var lastRunningCellCount = 0;
            try
            {
                using var poll = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
                do
                {
                    var running = await ListCellIdsAsync().WaitAsync(readiness.Token);
                    if (running.IsError)
                        throw new InvalidOperationException($"The conductor could not list running cells. {running.Message}");
                    completedPolls++;
                    lastRunningCellCount = running.CellIds.Count();
                    if (running.CellIds.Any(cell => cell.Length == 2 &&
                        cell[0].SequenceEqual(expectedCell[0]) && cell[1].SequenceEqual(expectedCell[1])))
                        return;
                } while (await poll.WaitForNextTickAsync(readiness.Token));
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                int? interfaceCount = null;
                try
                {
                    var interfaces = await ListInterfacesAsync().WaitAsync(TimeSpan.FromSeconds(2), cancellationToken);
                    if (!interfaces.IsError)
                        interfaceCount = interfaces.AppInterfaces.Count();
                }
                catch (Exception) when (!cancellationToken.IsCancellationRequested)
                {
                    // The supplemental interface count has its own observation budget.
                }

                var timeout = new TimeoutException(
                    "The existing HoloOASIS teaching cell did not start within the conductor readiness budget.");
                var stage = DescribeNativeStartup(GetConductorOutput());
                if (stage == "network join started")
                {
                    try
                    {
                        var metrics = await DumpNetworkMetricsAsync(expectedCell[0])
                            .WaitAsync(TimeSpan.FromSeconds(2), cancellationToken);
                        if (!metrics.IsError && !string.IsNullOrEmpty(metrics.NetworkMetricsDumpJSON))
                        {
                            using var snapshot = JsonDocument.Parse(metrics.NetworkMetricsDumpJSON);
                            if (snapshot.RootElement.ValueKind == JsonValueKind.Object
                                && snapshot.RootElement.EnumerateObject().Any())
                                stage = "network space observed";
                        }
                    }
                    catch (Exception) when (!cancellationToken.IsCancellationRequested)
                    {
                        // Keep the last confirmed startup milestone if the bounded metrics read fails.
                    }
                }
                timeout.Data["COSMIC.NativeStage"] = stage;
                timeout.Data[typeof(HoloOasisStartupCounts)] = new HoloOasisStartupCounts(
                    interfaceCount, completedPolls, completedPolls == 0 ? null : lastRunningCellCount);
                throw timeout;
            }
        }

        public async Task<SigningCredentials> GrantReaderAsync(byte[] dnaHash, byte[] agentKey)
        {
            var key = $"{ConvertHoloHashToString(agentKey)}:{ConvertHoloHashToString(dnaHash)}";
            var writer = _signingCredentialsForCell[key];
            try
            {
                var grant = await AuthorizeSigningCredentialsAndGrantZomeCallCapabilityAsync(
                    [dnaHash, agentKey], CapGrantAccessType.Assigned, GrantedFunctionsType.Listed,
                    [("oasis", "get_holon_by_id")]);
                if (grant == null || grant.IsError)
                    throw new InvalidOperationException("The conductor did not acknowledge the assigned teaching read grant.");
                return _signingCredentialsForCell[key];
            }
            finally
            {
                _signingCredentialsForCell[key] = writer;
            }
        }
    }
}

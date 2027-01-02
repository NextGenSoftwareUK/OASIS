using System.Linq;
using System;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using System.Threading;
using NextGenSoftware.OASIS.API.Core.Events;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI
{
    public class Program
    {
        private static AvatarManager _avatarManager;
        private static SettingsManager _settingsManager;
        private static StatsManager _statsManager;

        //public static bool IsDevEnviroment = false;
        //public static string LIVE_OASISAPI = "https://oasisweb4.one"; //"https://api.oasisweb4.one/api";
        //public static string DEV_OASISAPI = "https://localhost:3000"; //"http://localhost:5000/api";

        //public static string CURRENT_OASISAPI
        //{
        //    get
        //    {
        //        if (IsDevEnviroment)
        //            return DEV_OASISAPI;
        //        else
        //            return LIVE_OASISAPI;
        //    }
        //}

        //TODO: MOVE THE CODE OUT OF HERE ASAP!
        public static AvatarManager AvatarManager
        {
            get
            {
                // TODO: This code is only needed because we have a singelton pattern for AvatarManager (only 1 instance instanitated through a static property).
                // Normally code is simpler if you just pass the provider into the manager constructor like SearchManager does, it is just one instance that is disposed of again once the request has been serviced...
                if (_avatarManager == null)
                {
                    Console.WriteLine($"[OASIS BOOT] IsOASISBooted={OASISBootLoader.OASISBootLoader.IsOASISBooted} IsOASISBooting={OASISBootLoader.OASISBootLoader.IsOASISBooting}");
                    Console.WriteLine($"[OASIS BOOT] OASISDNAPath={OASISBootLoader.OASISBootLoader.OASISDNAPath}");
                    Console.WriteLine($"[OASIS BOOT] DNA file exists at path: {System.IO.File.Exists(OASISBootLoader.OASISBootLoader.OASISDNAPath)}");
                    Console.WriteLine($"[OASIS BOOT] CWD={System.IO.Directory.GetCurrentDirectory()} BaseDir={AppDomain.CurrentDomain.BaseDirectory}");

                    OASISResult<IOASISStorageProvider> result = Task.Run(OASISBootLoader.OASISBootLoader.GetAndActivateDefaultStorageProviderAsync).Result;

                    Console.WriteLine($"[OASIS BOOT] GetAndActivateDefaultStorageProvider: IsError={result.IsError} Provider={result.Result?.ProviderType.Name ?? "null"} Message={result.Message}");
                    Console.WriteLine($"[OASIS BOOT] OASISDNA loaded: {OASISBootLoader.OASISBootLoader.OASISDNA != null}");

                    if (OASISBootLoader.OASISBootLoader.OASISDNA != null)
                    {
                        var providers = OASISBootLoader.OASISBootLoader.OASISDNA.OASIS?.StorageProviders;
                        Console.WriteLine($"[OASIS BOOT] AutoFailOverProviders={providers?.AutoFailOverProviders}");
                        Console.WriteLine($"[OASIS BOOT] AutoFailOverEnabled={providers?.AutoFailOverEnabled}");
                        var mongoConn = OASISBootLoader.OASISBootLoader.OASISDNA.OASIS?.StorageProviders?.MongoDBOASIS?.ConnectionString;
                        Console.WriteLine($"[OASIS BOOT] MongoDB ConnectionString set: {!string.IsNullOrEmpty(mongoConn)}");
                    }

                    var failOverList = NextGenSoftware.OASIS.API.Core.Managers.ProviderManager.Instance.GetProviderAutoFailOverList();
                    Console.WriteLine($"[OASIS BOOT] Active AutoFailOverList count: {failOverList?.Count ?? 0}");
                    if (failOverList != null)
                        foreach (var p in failOverList)
                            Console.WriteLine($"[OASIS BOOT]   Provider in list: {p.Name}");

                    if (result.IsError)
                        OASISErrorHandling.HandleError(ref result, string.Concat("Error calling OASISDNAManager.GetAndActivateDefaultStorageProvider(). Error details: ", result.Message));

                    _avatarManager = new AvatarManager(result.Result, OASISBootLoader.OASISBootLoader.OASISDNA);
                    _avatarManager.OnOASISManagerError += _avatarManager_OnOASISManagerError;
                }

                return _avatarManager;
            }
        }

        public static SettingsManager SettingsManager
        {
            get
            {
                if (_settingsManager == null)
                {
                    _settingsManager = SettingsManager.Instance;
                }
                return _settingsManager;
            }
        }

        public static StatsManager StatsManager
        {
            get
            {
                if (_statsManager == null)
                {
                    _statsManager = StatsManager.Instance;
                }
                return _statsManager;
            }
        }

        private static void _avatarManager_OnOASISManagerError(object sender, OASISErrorEventArgs e)
        {
            throw new Exception(string.Concat("ERROR: AvatarManager_OnOASISManagerError. Reason: ", e.Reason, ". Error Details: ", e.Reason));
        }

        private static void AvatarManager_OnAvatarManagerError(object sender, AvatarManagerErrorEventArgs e)
        {

        }

        public static async Task Main(string[] args)
        {
            // A shared API host: only the avatar of the current request may sign or read its keys, never the
            // process-wide signed-in avatar. Set first, before anything can run on behalf of an avatar.
            NextGenSoftware.OASIS.API.Core.OASISCallerIdentity.UseApiHostMode();

            // Explicit shell-only repair command. It never starts the HTTP host or
            // grants repair through a public API route.
            if (args.Length > 0 && args[0] == "--cosmic-repair-baseline")
            {
                Environment.ExitCode = await Services.HyperDrive.ReplicaBaselineRepairCommand.RunAsync(args);
                return;
            }
            if (args.Length > 0 && args[0] == "--cosmic-inspect-held")
            {
                Environment.ExitCode = await Services.HyperDrive.ReplicaHeldObligationInspectCommand.RunAsync(args);
                return;
            }
            if (args.Length > 0 && args[0] == "--cosmic-retire-held")
            {
                Environment.ExitCode = await Services.HyperDrive.ReplicaRetireHeldCommand.RunAsync(args);
                return;
            }
            if (args.Length > 0 && args[0] == "--cosmic-rearm-held-head")
            {
                Environment.ExitCode = await Services.HyperDrive.HeldHeadRearmCommand.RunAsync(args);
                return;
            }

            // WEB4 is shared, so the managers keep every file inside this host's own folders and never at a path a
            // caller names (ServerFiles is server mode unless a process opts out). Fail at startup if anything opted out.
            NextGenSoftware.OASIS.API.ONODE.Core.Managers.ServerFiles.RequireServerMode();

            var configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();
            var conductor = Services.Cql.HoloOasisDevelopmentConductor.CreateIfEnabled(configuration);
            try
            {
                var builder = CreateHostBuilder(args);
                if (conductor?.UsesBootLoader == true)
                {
                    var idle = Services.Cql.HoloOasisOnDemand.IdlePeriod(configuration["OASIS_DNA_JSON"]);
                    if (idle != null)
                    {
                        var holo = new Services.Cql.HoloOasisOnDemand(
                            token => conductor.StartAndProvisionAsync(configuration, token),
                            async () =>
                            {
                                // Drop the provider bound to the stopped conductor and register a fresh, inactive one.
                                var providers = NextGenSoftware.OASIS.API.Core.Managers.ProviderManager.Instance;
                                var type = NextGenSoftware.OASIS.API.Core.Enums.ProviderType.HoloOASIS;
                                if (providers.IsProviderRegistered(type))
                                {
                                    var current = providers.GetStorageProvider(type);
                                    if (current?.IsProviderActivated == true) await current.DeActivateProviderAsync();
                                    providers.UnRegisterProvider(type);
                                }
                                await conductor.StopAsync();
                                var services = new ServiceCollection();
                                Services.Cql.CqlPublicReadCatalogue.Enroll(services, configuration);
                                using var catalogues = services.BuildServiceProvider();
                                await new Services.Cql.CqlHostedSourceRegistry(null,
                                    Microsoft.Extensions.Logging.Abstractions.NullLogger<Services.Cql.CqlHostedSourceRegistry>.Instance,
                                    catalogues.GetServices<Services.Cql.CqlPublicReadCatalogue>())
                                    .PrepareReadSourceAsync(type, default);
                            },
                            idle.Value, isAlive: () => conductor.IsAlive,
                            isNeeded: () => Services.Cql.CqlSandboxSidecar.IsRunningAsync(Controllers.HoloNETSandboxController.Sidecar)) { StartingMessage = () => Services.Cql.HoloOasisDevelopmentConductor.StateHoldsData ? "Opening HoloOASIS's saved data. This can take about four minutes." : null };
                        holo.BeginSweeping();
                        Services.Cql.HoloOasisOnDemand.Current = holo;
                    }
                    builder.ConfigureServices((_, services) =>
                        services.AddSingleton<Services.Cql.HoloOasisProvisioning>(
                            _ => token => conductor.StartAndProvisionAsync(configuration, token)));
                }
                else if (conductor != null)
                {
                    await conductor.StartAsync(default);
                    var sourceSettings = await conductor.ProvisionAsync(configuration, default);
                    builder.ConfigureAppConfiguration((_, app) => app.AddInMemoryCollection(sourceSettings));
                }
                var host = builder.Build();
                // Admitted storage boots passively and the development conductor starts its own provider.
                if (conductor == null && configuration["PREPARED_STORAGE_ADMISSION_JSON"] == null)
                {
                    var activation = await OASISBootLoader.OASISBootLoader.GetAndActivateDefaultStorageProviderAsync();
                    Services.PrimaryStorageStartupCheck.Require(activation.Result?.ProviderType.Value,
                        NextGenSoftware.OASIS.API.Core.Managers.ProviderManager.Instance.GetProviderAutoFailOverList()
                            .Select(provider => provider.Value).ToList(), activation.Message);
                }
                await host.RunAsync();
            }
            catch (System.IO.IOException ex) when (ex.Message?.Contains("address already in use", StringComparison.OrdinalIgnoreCase) == true
                || ex.InnerException?.Message?.Contains("address already in use", StringComparison.OrdinalIgnoreCase) == true)
            {
                Console.Error.WriteLine();
                Console.Error.WriteLine("Port already in use. Either:");
                Console.Error.WriteLine("  1. Stop the existing process:  lsof -ti:7777 | xargs kill -9");
                Console.Error.WriteLine("  2. Or use another port:        ASPNETCORE_URLS=http://localhost:7778 dotnet run");
                Console.Error.WriteLine();
                throw;
            }
            finally
            {
                if (conductor != null)
                    await conductor.StopAsync();
            }
        }

        public static IHostBuilder CreateHostBuilder(string[] args) =>
            Host.CreateDefaultBuilder(args)
                .ConfigureWebHostDefaults(webBuilder =>
                {
                    webBuilder.UseStartup<Startup>();
                    webBuilder.ConfigureKestrel(options =>
                    {
                        // Keep the release executable aligned with the local launch profiles when PORT is not supplied.
                        var port = int.Parse(Environment.GetEnvironmentVariable("PORT") ?? "7777");
                        // Railway terminates TLS externally and forwards HTTP/2, so Http1AndHttp2 works in production.
                        // Locally this produces a warning (no TLS for ALPN) but gRPC still works via h2c on loopback.
                        options.ListenAnyIP(port, o => o.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http1AndHttp2);
                    });
                });
    }
}

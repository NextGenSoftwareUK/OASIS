#nullable enable
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.Providers.TestSupport;

/// <summary>
/// Proves the three HyperDrive features end to end for one real storage provider, paired with a real peer (SQLite by default): auto
/// replication in both directions, auto load balancing across the pair, and auto failover when either side goes down.
/// Framework neutral: a failed check is reported, never thrown at the caller's test framework.
/// </summary>
public static class HyperDriveFeatureConformance
{
    public const string Suite = "hyperdrive-features-v1";
    public static readonly string[] Features = { "replication", "load-balancing", "failover" };

    public sealed class Report
    {
        public string SuiteVersion { get; set; } = Suite;
        public string Provider { get; set; } = "";
        public List<string> Passed { get; set; } = new();
        public string CurrentCase { get; set; } = "initial";
        public string FailureType { get; set; } = "";
        public string FailureContract { get; set; } = "";
        public bool Succeeded { get; set; }
    }

    /// <summary>The provider must already be reachable; it is activated here, and left activated.</summary>
    /// <param name="reportAs">Matrix row name when it differs from the provider type, e.g. an alternate entry point (Neo4jOASIS2)
    /// that HyperDrive routes under its base provider's type.</param>
    public static Task<Report> RunAsync(IOASISStorageProvider provider, ProviderType type, string mode = "native", Func<Guid, Task> purgeSoftDeleted = null,
        string? reportAs = null)
        => RunAsync(provider, type, mode, purgeSoftDeleted,
            directory => new SQLLiteDBOASIS($"Data Source={Path.Combine(directory, "peer.db")};Pooling=False"), ProviderType.SQLLiteDBOASIS, reportAs);

    /// <summary>
    /// Same checks against another real peer. Used where the provider under test is SQLite itself, which cannot be its own peer.
    /// The factory receives a fresh temporary directory owned by this run and deleted afterwards.
    /// </summary>
    public static async Task<Report> RunAsync(IOASISStorageProvider provider, ProviderType type, string mode, Func<Guid, Task> purgeSoftDeleted,
        Func<string, IOASISStorageProvider> createPeer, ProviderType peerType, string? reportAs = null)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(createPeer);
        if (peerType == type) throw new ArgumentException("The peer must be a different provider type.", nameof(peerType));
        var report = new Report { Provider = string.IsNullOrWhiteSpace(reportAs) ? type.ToString() : reportAs };
        var directory = Directory.CreateTempSubdirectory("oasis-hyperdrive-features-");
        var created = new List<Guid>();
        var faultAvatar = Guid.Empty;
        IOASISStorageProvider? peer = null;
        async Task Step(string name, Func<Task> operation) { report.CurrentCase = name; await operation(); report.Passed.Add(name); }
        try
        {
            peer = createPeer(directory.FullName);
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(), SubscriptionConfig = new SubscriptionConfig { PlanType = "Gold" } } };
            var pair = new[] { new EnumValue<ProviderType>(type), new EnumValue<ProviderType>(peerType) };
            ProviderManager Manager(bool replicate = false, bool balance = false, bool failover = false)
            {
                var manager = new ProviderManager(null, dna) { IsAutoReplicationEnabled = replicate, IsAutoLoadBalanceEnabled = balance, IsAutoFailOverEnabled = failover };
                manager.RegisterProvider(provider);
                manager.RegisterProvider(peer);
                if (replicate) Require(!manager.SetAndReplaceAutoReplicationListForProviders(pair).IsError, "replication list");
                if (balance) Require(!manager.SetAndReplaceAutoLoadBalanceListForProviders(pair).IsError, "load balance list");
                if (failover) Require(!manager.SetAndReplaceAutoFailOverListForProviders(pair).IsError, "failover list");
                return manager;
            }
            static Task<OASISResult<T>> Route<T>(OASISHyperDrive router, StorageOperationRequest request, LoadBalancingStrategy strategy = LoadBalancingStrategy.Auto)
                => router.RouteRequestAsync<T>(request, strategy);
            static StorageOperationRequest Save(Holon holon, ProviderType primary) => new()
                { Operation = "SaveHolon", Payload = holon, SaveChildren = false, PreferredProvider = primary };
            static StorageOperationRequest Load(Guid id, ProviderType preferred) => new()
                { Operation = "LoadHolon", HolonId = id, LoadChildren = false, PreferredProvider = preferred };
            async Task<IHolon> Read(IOASISStorageProvider store, Guid id)
            {
                var loaded = await store.LoadHolonAsync(id, loadChildren: false);
                Require(loaded != null && !loaded.IsError && loaded.Result != null && loaded.Result.Id == id, "native read of the routed record");
                return loaded!.Result;
            }

            await Step("activate", async () =>
            {
                // Outages use the product's own fault injection (the sandbox gate), which the router honours for the requesting avatar.
                ProviderFaultGate.Enable();
                faultAvatar = Guid.NewGuid();
                var activated = await provider.ActivateProviderAsync(); Require(!activated.IsError, $"provider activation: {activated.Message}");
                Require(!(await peer.ActivateProviderAsync()).IsError, "peer activation");
            });

            var marker = "hyperdrive-" + Guid.NewGuid().ToString("N");
            var replicated = new[] { Guid.NewGuid(), Guid.NewGuid() };
            await Step("replication-provider-to-peer", async () =>
            {
                var router = new OASISHyperDrive(Manager(replicate: true));
                var saved = await Route<IHolon>(router, Save(new Holon { Id = replicated[0], Name = marker + "-out" }, type));
                Require(!saved.IsError && !saved.IsWarning, $"routed save through the provider: {saved.Message} {string.Join(" | ", saved.InnerMessages ?? new List<string>())} {(saved.MetaData != null && saved.MetaData.TryGetValue("hyperDriveReplication", out var detail) ? detail : "")}");
                created.Add(replicated[0]);
                Require((await Read(provider, replicated[0])).Name == marker + "-out", "record on the provider");
                Require((await Read(peer, replicated[0])).Name == marker + "-out", "record replicated to the peer");
            });
            await Step("replication-peer-to-provider", async () =>
            {
                var router = new OASISHyperDrive(Manager(replicate: true));
                var saved = await Route<IHolon>(router, Save(new Holon { Id = replicated[1], Name = marker + "-in" }, peerType));
                Require(!saved.IsError && !saved.IsWarning, $"routed save through the peer: {saved.Message} {string.Join(" | ", saved.InnerMessages ?? new List<string>())} {(saved.MetaData != null && saved.MetaData.TryGetValue("hyperDriveReplication", out var detail) ? detail : "")}");
                created.Add(replicated[1]);
                Require((await Read(peer, replicated[1])).Name == marker + "-in", "record on the peer");
                Require((await Read(provider, replicated[1])).Name == marker + "-in", "record replicated to the provider");
            });
            await Step("load-balancing", async () =>
            {
                var router = new OASISHyperDrive(Manager(balance: true));
                var servedBy = new List<string>();
                for (var index = 0; index < 6; index++)
                {
                    var loaded = await Route<IHolon>(router, Load(replicated[0], ProviderType.Default), LoadBalancingStrategy.RoundRobin);
                    Require(!loaded.IsError && loaded.Result != null && loaded.Result.Id == replicated[0], "balanced read");
                    using var route = System.Text.Json.JsonDocument.Parse(loaded.MetaData["hyperDriveRoute"]);
                    servedBy.Add(route.RootElement.GetProperty("ServingProvider").GetString() ?? "");
                }
                Require(servedBy.Count(name => name == type.ToString()) == 3 && servedBy.Count(name => name == peerType.ToString()) == 3,
                    "round-robin serves each side three times");
            });
            await Step("failover-from-provider", async () =>
            {
                var router = new OASISHyperDrive(Manager(failover: true));
                OASISRequestContext.CurrentAvatarId = faultAvatar; ProviderFaultGate.Fault(faultAvatar, type, TimeSpan.FromMinutes(5));
                try
                {
                    var loaded = await Route<IHolon>(router, Load(replicated[0], type));
                    Require(!loaded.IsError && loaded.Result != null && loaded.Result.Id == replicated[0], "read survives the provider outage");
                    Require(router.LastFailoverDiagnostic?.SelectedProvider == peerType, $"the peer served the failed-over read (selected={router.LastFailoverDiagnostic?.SelectedProvider}, served={loaded.MetaData?.GetValueOrDefault("hyperDriveRoute")}, diagnostic={Newtonsoft.Json.JsonConvert.SerializeObject(router.LastFailoverDiagnostic)})");
                }
                finally { ProviderFaultGate.Restore(faultAvatar, type); }
                var recovered = await Route<IHolon>(new OASISHyperDrive(Manager(failover: true)), Load(replicated[0], type));
                Require(!recovered.IsError && recovered.Result != null, "the provider serves again after recovery");
            });
            await Step("failover-to-provider", async () =>
            {
                var router = new OASISHyperDrive(Manager(failover: true));
                OASISRequestContext.CurrentAvatarId = faultAvatar; ProviderFaultGate.Fault(faultAvatar, peerType, TimeSpan.FromMinutes(5));
                try
                {
                    var loaded = await Route<IHolon>(router, Load(replicated[1], peerType));
                    Require(!loaded.IsError && loaded.Result != null && loaded.Result.Id == replicated[1], "read survives the peer outage");
                    Require(router.LastFailoverDiagnostic?.SelectedProvider == type, "the provider served the failed-over read");
                }
                finally { ProviderFaultGate.Restore(faultAvatar, peerType); }
            });
            report.CurrentCase = "complete";
            report.Succeeded = true;
        }
        catch (Exception error)
        {
            report.FailureType = error.GetType().FullName ?? error.GetType().Name;
            report.FailureContract = error is InvalidOperationException ? error.Message : "";
        }
        finally
        {
            foreach (var id in created)
            {
                try { var deleted = await provider.DeleteHolonAsync(id); if (deleted.IsError) Console.WriteLine($"HYPERDRIVE_CLEANUP|{type}|{id}|delete failed: {deleted.Message}"); if (purgeSoftDeleted != null) await purgeSoftDeleted(id); } catch (Exception cleanupError) { Console.WriteLine($"HYPERDRIVE_CLEANUP|{type}|{id}|{cleanupError.GetType().Name}: {cleanupError.Message}"); }
            }
            try { if (peer != null) { await peer.DeActivateProviderAsync(); (peer as IDisposable)?.Dispose(); } } catch { }
            try { directory.Delete(recursive: true); } catch { }
        }
        // One machine-readable line per provider, which Scripts/Providers/update_hyperdrive_matrix.py reads from the CI log.
        string Cell(params string[] steps) => steps.All(report.Passed.Contains) ? "pass" : "fail";
        Console.WriteLine($"HYPERDRIVE_MATRIX|{report.Provider}|mode={mode}|replication={Cell("replication-provider-to-peer", "replication-peer-to-provider")}" +
            $"|load-balancing={Cell("load-balancing")}|failover={Cell("failover-from-provider", "failover-to-provider")}");
        if (!report.Succeeded)
            Console.WriteLine($"HYPERDRIVE_FAILURE|{report.Provider}|{report.CurrentCase}|{report.FailureType}|{report.FailureContract}");
        return report;
    }

    private static void Require(bool value, string contract)
    {
        if (!value) throw new InvalidOperationException("HyperDrive feature check failed: " + contract);
    }
}

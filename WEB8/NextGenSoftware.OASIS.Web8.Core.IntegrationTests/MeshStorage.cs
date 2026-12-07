using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.OASISBootLoader;
using NextGenSoftware.OASIS.Web8.Core.Managers;
using NextGenSoftware.OASIS.Web8.Core.Models;

namespace NextGenSoftware.OASIS.Web8.Core.IntegrationTests;

/// <summary>The WEB8 managers store through a real local file provider; a second manager instance reads the data back.</summary>
public static class MeshStorage
{
    public sealed record Outcome(int Nodes, Guid[] Route, Guid[] Expected);

    public static async Task<Outcome> RunAsync()
    {
        var data = Directory.CreateTempSubdirectory("oasis-layer-core-it-");
        try
        {
            var dna = new OASISDNA();
            dna.OASIS.Logging = new LoggingSettings { LoggingFramework = "Default", LogPath = data.FullName, LogFileName = "oasis.log" };
            dna.OASIS.ErrorHandling = new ErrorHandlingSettings();
            dna.OASIS.Security = new SecuritySettings { SecretKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48)) };
            dna.OASIS.Email = new EmailSettings();
            dna.OASIS.OASISHyperDriveConfig = new NextGenSoftware.OASIS.API.Core.Configuration.OASISHyperDriveConfig();
            dna.OASIS.StorageProviders = new StorageProviderSettings
            {
                AutoFailOverProviders = "LocalFileOASIS", AutoLoadBalanceProviders = "LocalFileOASIS",
                AutoReplicationProviders = "LocalFileOASIS", OASISProviderBootType = "Hot",
                LocalFileOASIS = new LocalFileOASISSettings { StorageDirectory = data.FullName, FilePath = Path.Combine(data.FullName, "wallets.json") }
            };
            var booted = await OASISBootLoader.OASISBootLoader.BootOASISAsync(dna);
            if (booted.IsError) throw new InvalidOperationException(booted.Message);
            var provider = NextGenSoftware.OASIS.API.Core.Managers.ProviderManager.Instance.CurrentStorageProvider;
            var avatar = Guid.NewGuid();
            var mesh = new GalacticMeshManager(provider, avatar);
            var a = Ok(await mesh.RegisterNodeAsync(new GalacticNode { Id = Guid.NewGuid(), Name = "a" }));
            var b = Ok(await mesh.RegisterNodeAsync(new GalacticNode { Id = Guid.NewGuid(), Name = "b" }));
            var c = Ok(await mesh.RegisterNodeAsync(new GalacticNode { Id = Guid.NewGuid(), Name = "c" }));
            Ok(await mesh.AddLinkAsync(a.Id, b.Id, 1));
            Ok(await mesh.AddLinkAsync(b.Id, c.Id, 1));
            Ok(await mesh.AddLinkAsync(a.Id, c.Id, 100));
            var reader = new GalacticMeshManager(provider, avatar);
            var nodes = Ok(await reader.GetNodesAsync());
            var route = Ok(await reader.ComputeRouteAsync(a.Id, c.Id));
            return new Outcome(nodes.Count, route.ToArray(), new[] { a.Id, b.Id, c.Id });
        }
        finally
        {
            await OASISBootLoader.OASISBootLoader.ShutdownOASISAsync();
            data.Delete(true);
        }

        static T Ok<T>(NextGenSoftware.OASIS.Common.OASISResult<T> result) =>
            result.IsError ? throw new InvalidOperationException(result.Message) : result.Result;
    }
}

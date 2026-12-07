using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.OASISBootLoader;
using NextGenSoftware.OASIS.Web7.Core.Managers;

namespace NextGenSoftware.OASIS.Web7.Core.IntegrationTests;

/// <summary>The WEB7 managers store through a real local file provider; a second manager instance reads the data back.</summary>
public static class SymbiosisStorage
{
    public sealed record Outcome(bool ConsentRefused, bool SessionReadBack, bool Joined);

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
            var sessions = new SymbiosisSessionManager(provider, avatar);
            var refused = await sessions.StartSessionAsync(avatar, consentGranted: false);
            var session = Ok(await sessions.StartSessionAsync(avatar, consentGranted: true));
            var read = Ok(await new SymbiosisSessionManager(provider, avatar).GetSessionAsync(session.Id));
            var spaces = new CollectiveConsciousnessManager(provider, avatar);
            var space = Ok(await spaces.CreateSpaceAsync("integration"));
            var joined = Ok(await new CollectiveConsciousnessManager(provider, avatar).JoinSpaceAsync(space.Id, session.Id));
            return new Outcome(refused.IsError, read.Id == session.Id, joined);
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

using Microsoft.Data.Sqlite;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Native.EndPoint;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.IntegrationTests
{
    /// <summary>
    /// Boots the real native endpoint once for the whole test run against a throwaway SQLite store in a temp folder.
    /// The OASIS boot loader, provider manager and avatar manager are process-wide statics, so every test class
    /// shares this one boot through <see cref="EndpointCollection"/>.
    /// A missing template or a failed boot fails the run with the boot message: nothing here skips.
    /// </summary>
    public sealed class LocalStoreEndpointFixture : IAsyncLifetime
    {
        public const string TestPassword = "Integr4tion-Test-Pass!";

        public string WorkDirectory { get; private set; } = "";
        public string DnaPath { get; private set; } = "";
        public string DatabasePath { get; private set; } = "";
        public OASISAPI Api { get; private set; } = new OASISAPI();
        public OASISResult<bool> BootResult { get; private set; } = new OASISResult<bool>();

        public async Task InitializeAsync()
        {
            string template = Path.Combine(AppContext.BaseDirectory, "DnaTemplate", "OASIS_DNA.template.json");
            if (!File.Exists(template))
                throw new FileNotFoundException($"The DNA template was not copied to the test output. Expected: {template}");

            WorkDirectory = Path.Combine(Path.GetTempPath(), "oasis-native-endpoint-it-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(WorkDirectory);
            DatabasePath = Path.Combine(WorkDirectory, "oasis.db");
            DnaPath = Path.Combine(WorkDirectory, "OASIS_DNA.json");

            JObject dna = JObject.Parse(File.ReadAllText(template));
            JObject oasis = (JObject)dna["OASIS"]!;
            JObject storage = (JObject)oasis["StorageProviders"]!;

            // One local provider for every list: SQLite is the only store the endpoint touches.
            foreach (string list in new[]
            {
                "AutoReplicationProviders", "AutoLoadBalanceProviders", "AutoFailOverProviders",
                "AutoFailOverProvidersForAvatarLogin", "AutoFailOverProvidersForCheckIfEmailAlreadyInUse",
                "AutoFailOverProvidersForCheckIfUsernameAlreadyInUse", "AutoFailOverProvidersForCheckIfOASISSystemAccountExists",
                "AutoFailOverLocalProviders"
            })
                storage[list] = "SQLLiteDBOASIS";

            storage["AutoReplicationEnabled"] = "false";
            storage["AutoFailOverEnabled"] = "false";
            storage["AutoLoadBalanceEnabled"] = "false";
            storage["AutoFailOverLocalProvidersEnabled"] = false;
            storage["OASISProviderBootType"] = "Warm";
            storage["SQLLiteDBOASIS"]!["ConnectionString"] = "Data Source=" + DatabasePath;

            oasis["Logging"]!["LogToConsole"] = false;
            oasis["Logging"]!["LogToFile"] = false;

            File.WriteAllText(DnaPath, dna.ToString());

            BootResult = await Api.BootOASISAsync("", "", DnaPath, startApolloServer: false);
        }

        public async Task DisposeAsync()
        {
            await OASISAPI.ShutdownOASISAsync();

            // The provider deliberately keeps its context so it can be reactivated, and the connection pool keeps the
            // database file open. Release the pooled handles so the throwaway folder can be removed.
            SqliteConnection.ClearAllPools();

            // The folder is ours alone, so retry the delete briefly in case a handle is still closing.
            for (int attempt = 0; attempt < 5 && Directory.Exists(WorkDirectory); attempt++)
            {
                try { Directory.Delete(WorkDirectory, true); }
                catch (IOException) { await Task.Delay(200); }
                catch (UnauthorizedAccessException) { await Task.Delay(200); }
            }

            if (Directory.Exists(WorkDirectory))
                throw new IOException($"Could not remove the temporary OASIS folder {WorkDirectory}.");
        }
    }

    [CollectionDefinition(Name)]
    public sealed class EndpointCollection : ICollectionFixture<LocalStoreEndpointFixture>
    {
        public const string Name = "Native endpoint boot";
    }
}

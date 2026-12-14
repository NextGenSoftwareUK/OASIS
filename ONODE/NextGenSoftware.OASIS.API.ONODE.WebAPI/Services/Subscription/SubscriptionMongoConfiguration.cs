using System;
using Microsoft.Extensions.Configuration;
using NextGenSoftware.OASIS.API.Core.Services.Hosting;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    /// <summary>
    /// Subscription accounting, gardens, places and OLAND commerce use the environment's single main database
    /// (OASIS.StorageProviders.MongoDBOASIS.ConnectionString and DBName in the DNA), each in its own collections.
    /// There is no separate accounting database or connection string.
    /// </summary>
    public static class SubscriptionMongoConfiguration
    {
        public const string DnaPathSetting = OasisMainMongo.DnaPathSetting;
        public const string InitialStateSetting = "SUBSCRIPTION_LEDGER_INITIAL_STATE";
        public const string EmptyInstallation = "empty-new-installation";

        public static string ConnectionString(IConfiguration configuration) => OasisMainMongo.ConnectionString(configuration);

        /// <summary>The main database name; it also scopes the ledger so a Stripe object from another environment is refused.</summary>
        public static string DatabaseName(IConfiguration configuration) => OasisMainMongo.DatabaseName(configuration);

        public static bool InitializeEmptyLedger(IConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(configuration);
            string value = configuration[InitialStateSetting];
            if (string.IsNullOrWhiteSpace(value))
                return false;
            if (!string.Equals(value, EmptyInstallation, StringComparison.Ordinal))
                throw new InvalidOperationException(
                    $"{InitialStateSetting} must be exactly '{EmptyInstallation}' when initializing a new installation.");
            return true;
        }
    }
}

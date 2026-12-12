using System;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.FlyIOOASIS
{
    /// <summary>
    /// Fly.io has no key-value API of its own; its storage services are Tigris (see TigrisOASIS), LiteFS and
    /// Fly Managed Postgres. This provider stores OASIS data in Fly Managed Postgres, using the PostgreSQL
    /// provider's complete Npgsql implementation with the cluster connection string (fly mpg / dashboard).
    /// </summary>
    public class FlyIOOASIS : PostgreSQLOASIS.PostgreSQLOASIS
    {
        // Fly Managed Postgres is stock PostgreSQL; its CQL grant is proved by its own native breadth journey.
        protected override ProviderType NativeBoundedQueryAuthority => Core.Enums.ProviderType.FlyIOOASIS;

        public FlyIOOASIS(string connectionString) : base(Require(connectionString))
        {
            ProviderName = "FlyIOOASIS";
            ProviderDescription = "Fly.io Managed Postgres provider (Npgsql, Postgres wire protocol).";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.FlyIOOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Storage);
            ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Network));
        }

        public static FlyIOOASIS ForOwnedSandboxQueries(string password) => new OwnedSandboxReadSource(password);

        private sealed class OwnedSandboxReadSource(string password) : FlyIOOASIS(new NpgsqlConnectionStringBuilder
        {
            Host = "fly-postgres-owned", Port = 5432, Database = "oasis_fly",
            Username = "oasis_reader", Password = password,
            SslMode = SslMode.VerifyFull, RootCertificate = "/run/oasis-fly-postgres-ca.pem",
            Pooling = false, Timeout = 5, CommandTimeout = 5
        }.ConnectionString), ICosmicReadOnlyQueryActivation
        {
            public Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken) =>
                ActivateOwnedPostgresQueryAsync(cancellationToken);
        }

        private static string Require(string connectionString)
            => string.IsNullOrWhiteSpace(connectionString)
                ? throw new ArgumentException("A Fly Managed Postgres connection string is required.", nameof(connectionString))
                : connectionString;
    }
}

using System;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;
using NextGenSoftware.OASIS.Common;
using Npgsql;
using NpgsqlTypes;

namespace NextGenSoftware.OASIS.API.Providers.CockroachDBOASIS;

/// <summary>Thin PostgreSQL-wire adapter; native product conformance is tracked separately.</summary>
public class CockroachDBOASIS : PostgreSqlFamilyProviderBase
{
    public static CockroachDBOASIS ForOwnedSandboxQueries(string password, Guid probeId)
        => ForQuerySource(new NpgsqlConnectionStringBuilder
        {
            Host = "cockroach",
            Port = 26257,
            Database = "oasis_cockroach",
            Username = "oasis_reader",
            Password = password,
            SslMode = SslMode.VerifyFull,
            RootCertificate = "/run/oasis-cockroach-ca.crt",
            Pooling = false,
            Timeout = 5,
            CommandTimeout = 5
        }.ConnectionString, probeId);

    /// <summary>The same read-only probe over any connection string, so a real engine can be exercised outside the sandbox network.</summary>
    internal static CockroachDBOASIS ForQuerySource(string connectionString, Guid probeId)
        => new OwnedSandboxReadSource(connectionString, probeId);

    private sealed class OwnedSandboxReadSource(string connectionString, Guid probeId)
        : CockroachDBOASIS(connectionString), ICosmicReadOnlyQueryActivation
    {

        // CockroachDB does not allow a user-defined function in an index expression.
        protected override bool SupportsMetadataTokenIndex => false;
        public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
        {
            IsProviderActivated = false;
            try
            {
                await using var connection = CreateConnection();
                await connection.OpenAsync(cancellationToken);
                await using var command = new NpgsqlCommand(
                    "SELECT id FROM public.oasis_holons WHERE id = @id AND NOT is_deleted", connection);
                command.Parameters.AddWithValue("id", NpgsqlDbType.Uuid, probeId);
                if (await command.ExecuteScalarAsync(cancellationToken) is not Guid)
                    throw new InvalidOperationException("The owned CockroachDB probe record could not be read.");

                IsProviderActivated = true;
                return new(true);
            }
            catch (Exception error)
            {
                return new(false)
                {
                    IsError = true,
                    ErrorCount = 1,
                    Exception = error,
                    ErrorCode = cancellationToken.IsCancellationRequested ? "CQL_QUERY_CANCELLED" : "CQL_SOURCE_UNAVAILABLE",
                    Message = "The owned CockroachDB source could not be activated."
                };
            }
        }
    }

    protected override NextGenSoftware.OASIS.API.Core.Enums.ProviderType NativeBoundedQueryAuthority
        => NextGenSoftware.OASIS.API.Core.Enums.ProviderType.CockroachDBOASIS;

    public CockroachDBOASIS(string connectionString)
        : base(connectionString,NextGenSoftware.OASIS.API.Core.Enums.ProviderType.CockroachDBOASIS,nameof(CockroachDBOASIS)) { }
}

using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;
using NextGenSoftware.OASIS.Common;
using Npgsql;

namespace NextGenSoftware.OASIS.API.Providers.TimescaleDBOASIS;

/// <summary>Thin PostgreSQL-wire adapter; native product conformance is tracked separately.</summary>
public class TimescaleDBOASIS : PostgreSqlFamilyProviderBase
{
    public static TimescaleDBOASIS ForOwnedTimescaleSandboxQueries(string password)
        => new OwnedSandboxReadSource(password);

    private sealed class OwnedSandboxReadSource(string password) : TimescaleDBOASIS(new NpgsqlConnectionStringBuilder
    {
        Host = "timescale", Port = 5432, Database = "oasis_timescale", Username = "oasis_reader", Password = password,
        SslMode = SslMode.Disable, Pooling = false, Timeout = 5, CommandTimeout = 5
    }.ConnectionString), ICosmicReadOnlyQueryActivation
    {
        public Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
            => ActivateOwnedPostgresQueryAsync(cancellationToken, requireTimescaleHypertable: true);
    }

    protected override NextGenSoftware.OASIS.API.Core.Enums.ProviderType NativeBoundedQueryAuthority
        => NextGenSoftware.OASIS.API.Core.Enums.ProviderType.TimescaleDBOASIS;

    public TimescaleDBOASIS(string connectionString)
        : base(connectionString,NextGenSoftware.OASIS.API.Core.Enums.ProviderType.TimescaleDBOASIS,nameof(TimescaleDBOASIS)) { }
}

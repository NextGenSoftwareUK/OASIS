using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;

namespace NextGenSoftware.OASIS.API.Providers.NeonOASIS;

/// <summary>Thin Neon adapter over the canonical Npgsql PostgreSQL storage family.
/// Hosted Neon acceptance and schema compatibility require their own native run.</summary>
public class NeonOASIS : PostgreSqlFamilyProviderBase
{
    // Neon is managed PostgreSQL; its CQL content semantics are proven by the local Neon stack journey.
    protected override NextGenSoftware.OASIS.API.Core.Enums.ProviderType NativeBoundedQueryAuthority
        => NextGenSoftware.OASIS.API.Core.Enums.ProviderType.NeonOASIS;

    public NeonOASIS(string connectionString, bool usePooler = true)
        : base(PrepareConnectionString(connectionString, usePooler),
            NextGenSoftware.OASIS.API.Core.Enums.ProviderType.NeonOASIS, nameof(NeonOASIS)) { }

    public static NeonOASIS ForOwnedSandboxQueries(string password, string timeline)
    {
        if (password is not { Length: 64 } || timeline is not { Length: 32 })
            throw new ArgumentException("The owned Neon source requires a restricted reader and an exact native timeline.");
        return new OwnedSandboxReadSource(password, timeline);
    }

    private sealed class OwnedSandboxReadSource(string password, string timeline) : NeonOASIS(
        new NpgsqlConnectionStringBuilder
        {
            Host = "neon-owned", Port = 55433, Database = "postgres", Username = "oasis_reader",
            Password = password, SslMode = SslMode.VerifyFull, RootCertificate = "/run/oasis-neon-ca.pem",
            Pooling = false, Timeout = 8, CommandTimeout = 8
        }.ConnectionString, usePooler: false), ICosmicReadOnlyQueryActivation
    {
        public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
        {
            IsProviderActivated = false;
            try
            {
                await using var connection = CreateConnection();
                await connection.OpenAsync(cancellationToken);
                await using var command = new NpgsqlCommand(
                    "SELECT current_setting('neon.timeline_id', true) = @timeline " +
                    "AND has_table_privilege(current_user, 'public.oasis_holons', 'SELECT') " +
                    "AND NOT has_table_privilege(current_user, 'public.oasis_holons', 'INSERT,UPDATE,DELETE,TRUNCATE')",
                    connection);
                command.Parameters.AddWithValue("timeline", timeline);
                if (await command.ExecuteScalarAsync(cancellationToken) is not true)
                    throw new InvalidDataException("The Neon reader does not match its exact native timeline and read grant.");
                IsProviderActivated = true;
                return new(true);
            }
            catch (Exception error)
            {
                return new(false)
                {
                    IsError = true, ErrorCount = 1, Exception = error,
                    ErrorCode = cancellationToken.IsCancellationRequested ? "CQL_QUERY_CANCELLED" : "CQL_SOURCE_UNAVAILABLE",
                    Message = "The owned native Neon query source could not activate."
                };
            }
        }
    }

    private static string PrepareConnectionString(string connectionString, bool usePooler)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        var config = new NpgsqlConnectionStringBuilder(connectionString);
        if (string.IsNullOrWhiteSpace(config.Host))
            throw new ArgumentException("An explicit PostgreSQL host is required.", nameof(connectionString));

        var endpoints = config.Host.Split(',', StringSplitOptions.TrimEntries);
        foreach (var endpoint in endpoints)
        {
            var portSeparator = endpoint.IndexOf(':');
            var hostname = portSeparator < 0 ? endpoint : endpoint[..portSeparator];
            if (!hostname.TrimEnd('.').EndsWith(".neon.tech", StringComparison.OrdinalIgnoreCase))
                continue;

            // Npgsql applies this mode to every host in the connection string.
            config.SslMode = SslMode.VerifyFull;
            if (endpoints.Length == 1 && usePooler)
            {
                var dot = hostname.IndexOf('.');
                if (!hostname[..dot].EndsWith("-pooler", StringComparison.OrdinalIgnoreCase))
                    config.Host = endpoint.Insert(dot, "-pooler");
            }
        }

        return config.ConnectionString;
    }
}

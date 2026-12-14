#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.NileOASIS;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

internal sealed class NileHostedQuerySource : NileOASIS, ICosmicReadOnlyQueryActivation
{
    private readonly Guid probeId;

    internal NileHostedQuerySource(string connectionString, string host, string database, Guid probeId)
        : base(VerifiedReader(connectionString, host, database))
    {
        if (probeId == Guid.Empty)
            throw new ArgumentException("The reviewed Nile probe must be an exact public identity.");
        this.probeId = probeId;
    }

    private static string VerifiedReader(string connectionString, string host, string database)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(host,
                @"\A(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)?db\.thenile\.dev\z") ||
            !System.Text.RegularExpressions.Regex.IsMatch(database, @"\A[a-z0-9][a-z0-9_-]{0,62}\z"))
            throw new ArgumentException("The verified native Nile host and database are required.");

        NpgsqlConnectionStringBuilder supplied;
        try { supplied = new NpgsqlConnectionStringBuilder(connectionString); }
        catch (ArgumentException) { throw new ArgumentException("The Nile reader connection string is invalid."); }
        if (supplied.Host != host || supplied.Database != database || supplied.Port != 5432 ||
            supplied.SslMode != SslMode.VerifyFull || string.IsNullOrWhiteSpace(supplied.Username) ||
            string.IsNullOrEmpty(supplied.Password))
            throw new ArgumentException("The Nile reader must match the reviewed TLS endpoint and database.");

        return new NpgsqlConnectionStringBuilder
        {
            Host = host, Port = 5432, Database = database, Username = supplied.Username, Password = supplied.Password,
            SslMode = SslMode.VerifyFull, Pooling = false, Timeout = 8, CommandTimeout = 8
        }.ConnectionString;
    }

    public override OASISResult<bool> ActivateProvider() => ActivateQuerySourceAsync().GetAwaiter().GetResult();
    public override Task<OASISResult<bool>> ActivateProviderAsync() => ActivateQuerySourceAsync();

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken = default)
    {
        IsProviderActivated = false;
        try
        {
            await using var connection = CreateConnection();
            await connection.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand("""
                SELECT has_table_privilege(current_user, 'public.oasis_holons', 'SELECT')
                    AND NOT has_table_privilege(current_user, 'public.oasis_holons', 'INSERT,UPDATE,DELETE,TRUNCATE')
                    AND EXISTS (
                        SELECT 1 FROM public.oasis_holons WHERE id = @probe AND NOT is_deleted
                        AND data_json::jsonb->>'Id' = @probeText AND data_json::jsonb->>'IsPublic' = 'true'
                    )
                """, connection);
            command.Parameters.AddWithValue("probe", probeId);
            command.Parameters.AddWithValue("probeText", probeId.ToString("D"));
            if (await command.ExecuteScalarAsync(cancellationToken) is not true)
                return Unavailable("The managed Nile reader could not prove the reviewed public record and read-only grant.");

            IsProviderActivated = true;
            return new(true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new(false) { IsError = true, ErrorCount = 1, ErrorCode = "CQL_QUERY_CANCELLED",
                Message = "The managed Nile catalogue verification was cancelled." };
        }
        catch (Exception error) when (error is NpgsqlException or TimeoutException or InvalidOperationException)
        {
            return Unavailable("The managed Nile reader could not activate on its verified endpoint.");
        }
    }

    private static OASISResult<bool> Unavailable(string message) => new(false)
    {
        IsError = true, ErrorCount = 1, ErrorCode = "CQL_SOURCE_UNAVAILABLE", Message = message
    };
}

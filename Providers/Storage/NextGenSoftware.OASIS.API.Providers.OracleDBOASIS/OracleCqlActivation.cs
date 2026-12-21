using System;
using System.Threading;
using System.Threading.Tasks;
using Oracle.ManagedDataAccess.Client;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.OracleDBOASIS;

public partial class OracleDBOASIS : ICosmicReadOnlyQueryActivation
{
    private readonly Guid ownedQueryProbe;

    public static OracleDBOASIS ForOwnedSandboxQueries(string readerPassword, Guid probeId)
        => new(new OracleConnectionStringBuilder
        {
            DataSource = "oracle:1521/FREEPDB1",
            UserID = "OASIS_READER",
            Password = readerPassword,
            Pooling = false
        }.ConnectionString, probeId);

    private OracleDBOASIS(string connectionString, Guid ownedQueryProbe) : this(connectionString)
    {
        this.ownedQueryProbe = ownedQueryProbe;
    }

    /// <summary>
    /// Verify the existing canonical provider schema without creating or repairing
    /// any objects. Hosted query enrollment must use this read-only contract.
    /// </summary>
    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var connection = new OracleConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);

            // Reuse the canonical schema validator. In particular, never call
            // ActivateProviderAsync: that explicit storage setup may provision DDL.
            if (ownedQueryProbe == Guid.Empty)
            {
                await ValidateStorageSchemaAsync(connection, cancellationToken);
            }
            else
            {
                await using var command = CreateCommand(
                    "SELECT ID FROM OASIS_HOLONS WHERE ID = :probe AND IS_DELETED = 0", connection);
                command.CommandTimeout = 5;
                command.Parameters.Add("probe", OracleDbType.Raw).Value = ownedQueryProbe.ToByteArray();
                if (await command.ExecuteScalarAsync(cancellationToken) is not byte[] observed ||
                    !observed.AsSpan().SequenceEqual(ownedQueryProbe.ToByteArray()))
                    throw new InvalidOperationException("The owned Oracle Database probe could not be read.");
            }
            cancellationToken.ThrowIfCancellationRequested();
            IsProviderActivated = true;
            return new(true) { Message = "Existing Oracle query source verified without provisioning." };
        }
        catch (OperationCanceledException error)
        {
            IsProviderActivated = false;
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "CQL_QUERY_CANCELLED",
                Message = "Oracle query activation cancelled.", Exception = error };
        }
        catch (Exception error)
        {
            IsProviderActivated = false;
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "CQL_QUERY_SOURCE_UNAVAILABLE",
                Message = "Existing Oracle query source failed verification; no provisioning was attempted.", Exception = error };
        }
    }
}

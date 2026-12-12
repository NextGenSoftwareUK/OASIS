using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

internal sealed class XataPostgresSandboxQuerySource : PostgreSqlFamilyProviderBase, ICosmicReadOnlyQueryActivation
{
    private readonly Guid branchMarker;
    protected override ProviderType NativeBoundedQueryAuthority => global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType.XataOASIS;

    public XataPostgresSandboxQuerySource(string hostname, string database, string secret, Guid branchMarker)
        : base(CreateBranchConnectionString(hostname, database, secret), global::NextGenSoftware.OASIS.API.Core.Enums.ProviderType.XataOASIS, "Xata")
    {
        if (branchMarker == Guid.Empty)
            throw new ArgumentException("The exact provisioned Xata branch marker is required.", nameof(branchMarker));
        this.branchMarker = branchMarker;
    }

    private static string CreateBranchConnectionString(string hostname, string database, string secret)
    {
        const string suffix = ".127.0.0.1.nip.io";
        if (hostname is not { Length: > 0 and <= 80 } || !hostname.EndsWith(suffix, StringComparison.Ordinal) ||
            hostname.Length <= suffix.Length ||
            hostname[..^suffix.Length].Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
            throw new ArgumentException("The owned Xata gateway branch hostname is required.", nameof(hostname));
        if (secret is not { Length: 64 } || secret.Any(c => !char.IsAsciiHexDigitLower(c)))
            throw new ArgumentException("A restricted native Xata reader is required.", nameof(secret));
        if (database is not { Length: > 0 and <= 63 } ||
            database.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_' && c != '-'))
            throw new ArgumentException("The exact Xata database name is required.", nameof(database));
        return new NpgsqlConnectionStringBuilder
        {
            Host = hostname, Port = 7654, Database = database, Username = "oasis_reader", Password = secret,
            SslMode = SslMode.VerifyFull, RootCertificate = "/run/oasis-xata-ca.pem",
            Pooling = false, Timeout = 8, CommandTimeout = 8
        }.ConnectionString;
    }

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken = default)
    {
        IsProviderActivated = false;
        try
        {
            await using var connection = CreateConnection();
            await connection.OpenAsync(cancellationToken);
            await using var check = new NpgsqlCommand(
                "SELECT marker = @marker AND has_table_privilege(current_user, 'public.oasis_holons', 'SELECT') " +
                "AND NOT has_table_privilege(current_user, 'public.oasis_holons', 'INSERT,UPDATE,DELETE,TRUNCATE') " +
                "FROM public.oasis_sandbox_branch", connection);
            check.Parameters.AddWithValue("marker", branchMarker);
            if (await check.ExecuteScalarAsync(cancellationToken) is not true)
                throw new InvalidDataException("The native Xata branch or read grant differs from the owned catalogue.");
            IsProviderActivated = true;
            return new(true);
        }
        catch (Exception error)
        {
            return new(false)
            {
                IsError = true, ErrorCount = 1, Exception = error,
                ErrorCode = cancellationToken.IsCancellationRequested ? "CQL_QUERY_CANCELLED" : "CQL_SOURCE_UNAVAILABLE",
                Message = "The owned native Xata branch reader could not activate."
            };
        }
    }
}

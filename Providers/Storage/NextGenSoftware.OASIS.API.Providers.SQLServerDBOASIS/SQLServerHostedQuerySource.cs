using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SQLServerDBOASIS
{
    public partial class SQLServerDBOASIS
    {
        /// <summary>A hosted read-only CQL source: the connection must validate the server's TLS certificate
        /// (Encrypt Mandatory or Strict, TrustServerCertificate false). The source is not activated.</summary>
        public static SQLServerDBOASIS CreateHostedQuerySource(string connectionString)
        {
            SqlConnectionStringBuilder builder;
            try { builder = new SqlConnectionStringBuilder(connectionString); }
            catch (Exception cause) { throw new InvalidOperationException("A valid SQL Server connection string is required.", cause); }
            if (builder.Encrypt != SqlConnectionEncryptOption.Mandatory && builder.Encrypt != SqlConnectionEncryptOption.Strict || builder.TrustServerCertificate)
                throw new InvalidOperationException("Hosted SQL Server query sources require validated TLS (Encrypt Mandatory or Strict, TrustServerCertificate false).");
            return new SQLServerDBOASIS(connectionString);
        }

        /// <summary>Activates a read-only query source without schema creation: the existing OASISHolons
        /// table must be readable. No DDL or write is issued.</summary>
        public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                await using var connection = new SqlConnection(_connectionString);
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                await using var command = new SqlCommand("SELECT HAS_PERMS_BY_NAME(N'OASISHolons', N'OBJECT', N'SELECT')", connection);
                var readable = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                if (!(readable is int value) || value != 1)
                {
                    IsProviderActivated = false;
                    return new OASISResult<bool> { IsError = true, ErrorCount = 1, ErrorCode = "CQL_PROVIDER_INACTIVE",
                        Message = "The hosted SQL Server login cannot read OASISHolons." };
                }
                IsProviderActivated = true;
                return new OASISResult<bool>(true);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                IsProviderActivated = false;
                return new OASISResult<bool> { IsError = true, ErrorCount = 1, ErrorCode = "CQL_PROVIDER_INACTIVE",
                    Message = "The hosted SQL Server query source could not be activated.", Exception = cause };
            }
        }
    }
}

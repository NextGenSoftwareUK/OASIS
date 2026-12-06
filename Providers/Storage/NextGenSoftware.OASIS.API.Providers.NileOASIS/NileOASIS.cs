using System;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.NileOASIS
{
    /// <summary>Nile shared non-tenant storage through Npgsql's explicit builtin-type data-source profile.</summary>
    public class NileOASIS : PostgreSQLOASIS.PostgreSQLOASIS, IDisposable, IAsyncDisposable
    {
        // Nile's engine proves the PostgreSQL CQL grant in its own native breadth journey.
        protected override ProviderType NativeBoundedQueryAuthority => Core.Enums.ProviderType.NileOASIS;
        private readonly string _nileConnectionString;
        private readonly object _connectionGate = new();
        private NpgsqlDataSource? _dataSource;
        private bool _disposed;

        public NileOASIS(string connectionString) : base(RequireNile(connectionString))
        {
            _nileConnectionString = connectionString;
            ProviderName = "NileOASIS";
            ProviderDescription = "Nile serverless PostgreSQL provider (Npgsql builtin-type fresh-session profile).";
            ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.NileOASIS);
            ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Storage);
            ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Network));
        }

        protected override NpgsqlConnection CreateConnection()
        {
            lock (_connectionGate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (_dataSource == null)
                {
                    // The verified Nile endpoint does not implement Npgsql's pool-reset protocol.
                    // Fresh physical sessions preserve clean transaction/identity state on every lease.
                    var settings = new NpgsqlConnectionStringBuilder(_nileConnectionString) { Pooling = false };
                    var builder = new NpgsqlDataSourceBuilder(settings.ConnectionString);
                    // All OASIS physical columns use builtin PostgreSQL types. The official local Nile
                    // engine rejects the driver's default catalogue-discovery exchange.
                    builder.ConfigureTypeLoading(options => options.EnableTypeLoading(false));
                    _dataSource = builder.Build();
                }
                return _dataSource.CreateConnection();
            }
        }

        private NpgsqlDataSource? DetachDataSource(bool final)
        {
            lock (_connectionGate)
            {
                if (final) { _disposed = true; IsProviderActivated = false; }
                var source = _dataSource;
                _dataSource = null;
                return source;
            }
        }

        public override async Task<OASISResult<bool>> DeActivateProviderAsync()
        {
            var result = await base.DeActivateProviderAsync().ConfigureAwait(false);
            try
            {
                var source = DetachDataSource(false);
                if (source != null) await source.DisposeAsync().ConfigureAwait(false);
                return result;
            }
            catch (Exception error)
            {
                return new OASISResult<bool> { IsError=true, ErrorCount=1,
                    ErrorCode="NILE_DEACTIVATION_FAILED",
                    Message="The owned Nile data source did not close.", Exception=error };
            }
        }

        public void Dispose() => DetachDataSource(true)?.Dispose();

        public async ValueTask DisposeAsync()
        {
            var source = DetachDataSource(true);
            if (source != null) await source.DisposeAsync().ConfigureAwait(false);
        }


        public static NileOASIS ForOwnedSandboxQueries(string password) => new OwnedSandboxReadSource(password);

        private sealed class OwnedSandboxReadSource(string password) : NileOASIS(new NpgsqlConnectionStringBuilder
        {
            Host = "nile-owned", Port = 5432, Database = "test",
            Username = "oasis_reader", Password = password,
            SslMode = SslMode.Disable, Pooling = false, Timeout = 5, CommandTimeout = 5
        }.ConnectionString), ICosmicReadOnlyQueryActivation
        {
            public Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken) =>
                ActivateOwnedPostgresQueryAsync(cancellationToken);
        }

        private static string RequireNile(string connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new ArgumentException("A Nile database connection string is required.", nameof(connectionString));
            return connectionString;
        }
    }
}

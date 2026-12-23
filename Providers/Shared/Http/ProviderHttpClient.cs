// Compiled into every non-test provider project (see Directory.Build.targets), so each provider assembly shares one
// connection pool instead of opening a new TCP and TLS connection for every call.
#nullable disable
namespace NextGenSoftware.OASIS.Providers.Shared
{
    /// <summary>
    /// An <see cref="System.Net.Http.HttpClient"/> over the provider assembly's shared connection pool. Each instance keeps
    /// its own BaseAddress, default headers and timeout; disposing it leaves the pool open. Cookies are never kept, so
    /// nothing one caller receives is replayed for another.
    /// </summary>
    internal sealed class ProviderHttpClient : System.Net.Http.HttpClient
    {
#if NET
        private static readonly System.Net.Http.SocketsHttpHandler Pool = new System.Net.Http.SocketsHttpHandler
        {
            // Recycle connections so a DNS change is picked up.
            PooledConnectionLifetime = System.TimeSpan.FromMinutes(5),
            UseCookies = false
        };
#else
        private static readonly System.Net.Http.HttpClientHandler Pool = new System.Net.Http.HttpClientHandler { UseCookies = false };
#endif

        public ProviderHttpClient() : base(Pool, disposeHandler: false) { }
    }
}

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using StackExchange.Redis;
using NextGenSoftware.OASIS.API.Core.Services.Hosting;

namespace NextGenSoftware.OASIS.API.Providers.RedisOASIS;

/// <summary>One reusable SDK connection per provider instance; no command backlog/replay policy.</summary>
internal sealed class RedisConnectionOwner : IDisposable
{
    private readonly IdleAwareRedis _connection;
    private readonly string _configuration;

    public RedisConnectionOwner(string configuration)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configuration);
        var options = ConfigurationOptions.Parse(configuration);
        options.AbortOnConnectFail = true;
        options.ConnectRetry = 0;
        options.BacklogPolicy = BacklogPolicy.FailFast;
        _connection = new IdleAwareRedis(options);
        _configuration = configuration;
    }

    private Task<ConnectionMultiplexer> ClientAsync() => _connection.GetConnectionAsync();

    public async Task<IDatabase> DatabaseAsync()=>(await ClientAsync().ConfigureAwait(false)).GetDatabase();
    public async Task<IReadOnlyList<IServer>> PrimariesAsync()
    {
        var client=await ClientAsync().ConfigureAwait(false);
        return client.GetEndPoints().Select(endpoint=>client.GetServer(endpoint)).Where(server=>!server.IsReplica).ToArray();
    }

    /// <summary>
    /// The named server settings from every primary, and only those every primary agrees on. CONFIG needs an admin
    /// connection, opened here and closed again; a server that refuses it reports nothing.
    /// </summary>
    public async Task<IReadOnlyDictionary<string,string>> ReadSettingsAsync(params string[] names)
    {
        var options = ConfigurationOptions.Parse(_configuration);
        options.AbortOnConnectFail = true;
        options.AllowAdmin = true;
        using var admin = await ConnectionMultiplexer.ConnectAsync(options).ConfigureAwait(false);
        var primaries = admin.GetEndPoints().Select(endpoint => admin.GetServer(endpoint)).Where(server => !server.IsReplica).ToArray();
        var agreed = new Dictionary<string,string>(StringComparer.Ordinal);
        if (primaries.Length == 0) return agreed;
        foreach (var name in names)
        {
            var values = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                foreach (var server in primaries)
                {
                    var found = await server.ConfigGetAsync(name).ConfigureAwait(false);
                    values.Add(found.Length == 1 ? found[0].Value : "");
                }
            }
            catch (RedisServerException) { continue; } // CONFIG disabled or forbidden: the setting stays unreported.
            if (values.Count == 1) agreed[name] = values.First();
        }
        agreed["primaries"] = primaries.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return agreed;
    }

    public async Task RequireReviewedLayoutAsync()
    {
        var db=await DatabaseAsync().ConfigureAwait(false);var servers=await PrimariesAsync().ConfigureAwait(false);
        if(servers.Count==0 || servers.Any(server=>!server.IsConnected))throw new InvalidOperationException("Connected Redis primary discovery is required.");
        foreach(var server in servers)
            foreach(var pattern in new[]{"avatar:*","avatar-detail:*","holon:*","avatar-by-username:*","avatar-by-email:*","detail-by-username:*","detail-by-email:*","avatars:all","holons:all"})
                await foreach(var key in server.KeysAsync(db.Database,pattern,pageSize:1,flags:CommandFlags.DemandMaster).ConfigureAwait(false))
                    throw new InvalidOperationException("REDIS_LEGACY_LAYOUT_REVIEW_REQUIRED: legacy record/index keys exist. Preserve them and review migration; no alternate reader or automatic conversion is used.");
    }

    public Task CloseAsync() => _connection.DisconnectAsync();

    public void Dispose() => _connection.Dispose();
}

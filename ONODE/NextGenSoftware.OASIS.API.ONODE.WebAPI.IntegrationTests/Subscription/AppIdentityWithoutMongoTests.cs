using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.Subscription;

/// <summary>The app identity check with the subscription store down, then back, against a real MongoDB.</summary>
public class AppIdentityWithoutMongoTests
{
    /// <summary>Carries the connection to the real server, or drops it, so the server can be "down" without stopping it.</summary>
    private sealed class Link : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly ConcurrentBag<TcpClient> _open = new();
        private readonly MongoServerAddress _server;
        public volatile bool Up;
        public int Port { get; }

        public Link(MongoServerAddress server)
        {
            _server = server;
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = Task.Run(AcceptAsync);
        }

        private async Task AcceptAsync()
        {
            try
            {
                while (true)
                {
                    var client = await _listener.AcceptTcpClientAsync();
                    if (!Up) { client.Dispose(); continue; }
                    var server = new TcpClient();
                    await server.ConnectAsync(_server.Host, _server.Port);
                    _open.Add(client); _open.Add(server);
                    _ = client.GetStream().CopyToAsync(server.GetStream());
                    _ = server.GetStream().CopyToAsync(client.GetStream());
                }
            }
            catch (Exception exception) when (exception is SocketException or ObjectDisposedException or InvalidOperationException) { }
        }

        public void Dispose()
        {
            _listener.Stop();
            foreach (var client in _open) client.Dispose();
        }
    }

    [Fact]
    public async Task WithTheStoreDownOnlyAppCallsAreRefusedAndTheyRecoverWithoutARestart()
    {
        var uri = Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_MONGODB_URI")
            ?? throw new InvalidOperationException("SUBSCRIPTION_TEST_MONGODB_URI must point at a throwaway replica set.");
        var real = MongoClientSettings.FromConnectionString(uri).Server;
        var database = "oasis_appid_" + Guid.NewGuid().ToString("N")[..12];
        using var link = new Link(real);
        var client = new MongoClient($"mongodb://127.0.0.1:{link.Port}/?directConnection=true&serverSelectionTimeoutMS=1000&connectTimeoutMS=1000");

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton(_ => new MongoSubscriptionUsageRepository(client, database, TimeProvider.System));
        builder.Services.AddSingleton<IAppAccountRepository>(p => p.GetRequiredService<MongoSubscriptionUsageRepository>());
        builder.Services.AddHostedService<SubscriptionStoreInitializer>();
        await using var app = builder.Build();
        app.UseMiddleware<VerifiedAppIdentityMiddleware>();
        app.Run(context => context.Response.WriteAsync("served"));
        try
        {
            await app.StartAsync();
            using var http = app.GetTestClient();

            Assert.Equal("served", await http.GetStringAsync("/"));
            using (var refused = await http.SendAsync(AsApp()))
            {
                Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
                Assert.Contains("APP_IDENTITY_UNAVAILABLE", await refused.Content.ReadAsStringAsync());
            }

            link.Up = true;
            var status = HttpStatusCode.ServiceUnavailable;
            for (var attempt = 0; attempt < 60 && status != HttpStatusCode.OK; attempt++)
            {
                await Task.Delay(1000);
                using var response = await http.SendAsync(AsApp());
                status = response.StatusCode;
            }
            Assert.Equal(HttpStatusCode.OK, status);

            var indexes = await (await new MongoClient(uri).GetDatabase(database)
                .GetCollection<BsonDocument>("subscription_usage_events").Indexes.ListAsync()).ToListAsync();
            Assert.Contains("ux_operation_id", indexes.Select(index => index["name"].AsString));
        }
        finally { await new MongoClient(uri).DropDatabaseAsync(database); }
    }

    private static HttpRequestMessage AsApp()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add(AppAccountRules.AppIdHeader, "unknown-app");
        request.Headers.Add(AppAccountRules.AppKeyHeader, "unknown-key");
        return request;
    }
}

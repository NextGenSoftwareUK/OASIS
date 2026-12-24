using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using StackExchange.Redis;
using NextGenSoftware.OASIS.API.Core.Services.Hosting;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>The idle gate is process-wide, so these tests must not overlap anything else that uses it.</summary>
[CollectionDefinition("IdleSleep", DisableParallelization = true)]
public class IdleSleepCollection { }

[Collection("IdleSleep")]
public class IdleSleepTests : IDisposable
{
    private DateTimeOffset _now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public void Dispose() => IdleSleep.Configure(false, 1);

    private void Configure(bool enabled) => IdleSleep.Configure(enabled, TimeSpan.FromMinutes(5), () => _now, TimeSpan.Zero);

    [Fact]
    public void NeverSleepsWhenSwitchedOff()
    {
        Configure(false);
        _now = _now.AddDays(1);
        Assert.False(IdleSleep.SleepIfIdle());
        Assert.True(IdleSleep.WaitUntilAwakeAsync().IsCompletedSuccessfully);
    }

    [Fact]
    public void SleepsOnlyAfterTheWholeIdlePeriodWithNoRequestRunning()
    {
        Configure(true);
        var request = IdleSleep.BeginActivity();
        _now = _now.AddHours(1);
        Assert.False(IdleSleep.SleepIfIdle());
        request.Dispose();
        request.Dispose();
        _now = _now.AddMinutes(4);
        Assert.False(IdleSleep.SleepIfIdle());
        _now = _now.AddMinutes(1);
        Assert.True(IdleSleep.SleepIfIdle());
        Assert.True(IdleSleep.IsAsleep);
    }

    [Fact]
    public async Task ARequestWakesWaitingWorkers()
    {
        Configure(true);
        _now = _now.AddMinutes(6);
        Assert.True(IdleSleep.SleepIfIdle());
        var worker = IdleSleep.WaitUntilAwakeAsync();
        Assert.False(worker.IsCompleted);
        using (IdleSleep.BeginActivity())
            await worker.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(IdleSleep.IsAsleep);
    }

    [Fact]
    public async Task MongoDoesNotDialAgainWhileIdleAndReconnectsOnTheNextRequest()
    {
        Configure(true);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var client = IdleAwareMongo.Create(new MongoClientSettings
        {
            Server = new MongoServerAddress("127.0.0.1", port),
            DirectConnection = true,
            HeartbeatInterval = TimeSpan.FromMilliseconds(500),
            ConnectTimeout = TimeSpan.FromSeconds(2)
        });
        using var first = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5));
        var buffer = new byte[4096];
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        // Wait for the real driver's initial hello, which is written only after socket registration.
        Assert.True(await first.GetStream().ReadAsync(buffer, deadline.Token) > 0);

        _now = _now.AddMinutes(6);
        Assert.True(IdleSleep.SleepIfIdle());
        await ReadUntilClosedAsync(first.GetStream(), buffer, deadline.Token);

        using var quiet = new CancellationTokenSource(TimeSpan.FromMilliseconds(1500));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            using var unexpected = await listener.AcceptTcpClientAsync(quiet.Token);
        });

        using (IdleSleep.BeginActivity())
        using (var resumed = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5)))
        {
            using var wakeDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            Assert.True(await resumed.GetStream().ReadAsync(buffer, wakeDeadline.Token) > 0);
        }
        Assert.False(IdleSleep.IsAsleep);
    }

    // The driver may retire the socket with a clean close or a reset (Windows reports either); both mean it is closed.
    private static async Task ReadUntilClosedAsync(NetworkStream stream, byte[] buffer, CancellationToken token)
    {
        try { while (await stream.ReadAsync(buffer, token) > 0) { } }
        catch (IOException ex) when (ex.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionReset }) { }
    }

    [Fact]
    public async Task BackgroundHttpClosesItsIdleTransportAndDialsAfterWake()
    {
        Configure(true);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var endpoint = new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/metrics");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var client = new HttpClient(new IdleAwareHttpHandler());

        var firstSend = client.GetAsync(endpoint, deadline.Token);
        using var first = await listener.AcceptTcpClientAsync(deadline.Token);
        await RespondAsync(first, deadline.Token);
        using var firstResponse = await firstSend;
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);

        _now = _now.AddMinutes(6);
        Assert.True(IdleSleep.SleepIfIdle());
        Assert.Equal(0, await first.GetStream().ReadAsync(new byte[1], deadline.Token));

        var background = client.GetAsync(endpoint, deadline.Token);
        using var quiet = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            using var unexpected = await listener.AcceptTcpClientAsync(quiet.Token);
        });
        Assert.False(background.IsCompleted);

        using (IdleSleep.BeginActivity())
        using (var reopened = await listener.AcceptTcpClientAsync(deadline.Token))
        {
            await RespondAsync(reopened, deadline.Token);
            using var response = await background;
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        static async Task RespondAsync(TcpClient socket, CancellationToken token)
        {
            var stream = socket.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, leaveOpen: true);
            Assert.StartsWith("GET /metrics HTTP/", await reader.ReadLineAsync(token));
            while ((await reader.ReadLineAsync(token)) is { Length: > 0 }) { }
            await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 0\r\n\r\n"), token);
        }
    }

    [Fact]
    public async Task ConnectionSetupDefersSleepWithoutResettingTheRequestIdleClock()
    {
        Configure(true);
        using (await IdleSleep.BeginResourceActivityAsync(CancellationToken.None))
        {
            _now = _now.AddMinutes(6);
            Assert.False(IdleSleep.SleepIfIdle());
        }
        Assert.True(IdleSleep.SleepIfIdle());
        var reconnect = IdleSleep.BeginResourceActivityAsync(CancellationToken.None);
        Assert.False(reconnect.IsCompleted);
        using (IdleSleep.BeginActivity())
        using (await reconnect.WaitAsync(TimeSpan.FromSeconds(5)))
            Assert.False(IdleSleep.IsAsleep);
    }

    [Fact]
    public async Task AStoppingHostCancelsAWaitingWorker()
    {
        Configure(true);
        _now = _now.AddMinutes(6);
        IdleSleep.SleepIfIdle();
        using var stopping = new CancellationTokenSource();
        var worker = IdleSleep.WaitUntilAwakeAsync(stopping.Token);
        stopping.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => worker);
    }
}

/// <summary>
/// Against a real MongoDB (OASIS_IDLE_MONGO). Run by the "Idle sleep native" workflow and excluded from the release
/// validation, which treats any skipped test as a failure.
/// </summary>
[Collection("IdleSleep")]
public class IdleSleepNativeQualificationTests : IDisposable
{
    private DateTimeOffset _now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public void Dispose() => IdleSleep.Configure(false, 1);

    private void Configure(bool enabled) => IdleSleep.Configure(enabled, TimeSpan.FromMinutes(5), () => _now, TimeSpan.Zero);

    /// <summary>Needs a real server: set OASIS_IDLE_MONGO to the connection string of a disposable local one.</summary>
    [LocalMongoFact]
    public async Task MongoGoesQuietWhileAsleepAndTheSameClientWorksAfterWaking()
    {
        Configure(true);
        var settings = MongoClientSettings.FromConnectionString(Environment.GetEnvironmentVariable("OASIS_IDLE_MONGO"));
        Assert.All(settings.Servers, server => Assert.True(IPAddress.TryParse(server.Host, out var ip) && IPAddress.IsLoopback(ip)));
        settings.ApplicationName = "idle-sleep-test";
        settings.HeartbeatInterval = TimeSpan.FromMilliseconds(500);
        settings.MaxConnectionIdleTime = TimeSpan.FromMilliseconds(400);
        using var client = IdleAwareMongo.Create(settings);
        var database = client.GetDatabase("admin");
        var ping = new BsonDocumentCommand<BsonDocument>(new BsonDocument("ping", 1));
        await database.RunCommandAsync(ping);
        Assert.True(await ConnectionsFrom(client, "idle-sleep-test") > 0);

        _now = _now.AddMinutes(6);
        Assert.True(IdleSleep.SleepIfIdle());
        // A separate ungated client observes the driver retiring its previously pooled query socket.
        using var observer = new MongoClient(Environment.GetEnvironmentVariable("OASIS_IDLE_MONGO"));
        var whileAsleep = await ConnectionsFrom(observer, "idle-sleep-test");
        for (var attempt = 0; whileAsleep != 0 && attempt < 20; attempt++)
        {
            await Task.Delay(250);
            whileAsleep = await ConnectionsFrom(observer, "idle-sleep-test");
        }

        using (IdleSleep.BeginActivity())
        {
            await database.RunCommandAsync(ping);
            Assert.True(await ConnectionsFrom(observer, "idle-sleep-test") > 0);
        }
        Assert.Equal(0, whileAsleep);
    }

    [LocalMongoFact]
    public async Task RedisClosesThePoolAtIdleAndCreatesANewConnectionAfterWake()
    {
        Configure(true);
        var connectionString = Environment.GetEnvironmentVariable("OASIS_IDLE_REDIS");
        Assert.False(string.IsNullOrWhiteSpace(connectionString), "The owned loopback Redis fixture is required.");
        var settings = ConfigurationOptions.Parse(connectionString);
        Assert.Single(settings.EndPoints);
        Assert.All(settings.EndPoints, endpoint =>
        {
            var host = endpoint is IPEndPoint ip ? ip.Address.ToString() : ((DnsEndPoint)endpoint).Host;
            Assert.True(IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address));
        });
        var observerSettings = settings.Clone();
        observerSettings.AllowAdmin = true;
        using var observer = await ConnectionMultiplexer.ConnectAsync(observerSettings);
        var server = observer.GetServer(observer.GetEndPoints().Single());
        settings.ClientName = "sandy-idle-redis-" + Guid.NewGuid().ToString("N");
        using var connection = new IdleAwareRedis(settings);
        var initial = await connection.GetConnectionAsync();
        await initial.GetDatabase().PingAsync();
        Assert.Contains(await server.ClientListAsync(), client => client.Name == settings.ClientName);

        _now = _now.AddMinutes(6);
        Assert.True(IdleSleep.SleepIfIdle());
        Assert.DoesNotContain(await server.ClientListAsync(), client => client.Name == settings.ClientName);

        using (IdleSleep.BeginActivity())
        {
            var resumed = await connection.GetConnectionAsync();
            Assert.NotSame(initial, resumed);
            await resumed.GetDatabase().PingAsync();
            Assert.Contains(await server.ClientListAsync(), client => client.Name == settings.ClientName);
        }
    }

    private static async Task<int> ConnectionsFrom(IMongoClient client, string appName)
    {
        var admin = client.GetDatabase("admin");
        var operations = await admin.AggregateAsync<BsonDocument>(new EmptyPipelineDefinition<NoPipelineInput>()
            .AppendStage<NoPipelineInput, NoPipelineInput, BsonDocument>(
                new BsonDocument("$currentOp", new BsonDocument { { "allUsers", true }, { "idleConnections", true } })));
        var count = 0;
        foreach (var operation in await operations.ToListAsync())
            if (operation.TryGetValue("appName", out var name) && name.AsString == appName) count++;
        return count;
    }
}

public sealed class LocalMongoFactAttribute : FactAttribute
{
    public LocalMongoFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("OASIS_IDLE_MONGO")))
            Skip = "NOT RUN: set OASIS_IDLE_MONGO to a disposable local MongoDB.";
    }
}

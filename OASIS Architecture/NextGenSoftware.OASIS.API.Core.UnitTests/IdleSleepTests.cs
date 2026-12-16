using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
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
        while (await first.GetStream().ReadAsync(buffer, deadline.Token) > 0) { }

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
        settings.ApplicationName = "idle-sleep-test";
        settings.HeartbeatInterval = TimeSpan.FromMilliseconds(500);
        using var client = IdleAwareMongo.Create(settings);
        var database = client.GetDatabase("admin");
        var ping = new BsonDocumentCommand<BsonDocument>(new BsonDocument("ping", 1));
        await database.RunCommandAsync(ping);
        Assert.True(await ConnectionsFrom(client, "idle-sleep-test") > 0);

        _now = _now.AddMinutes(6);
        Assert.True(IdleSleep.SleepIfIdle());
        await Task.Delay(1500);
        // A separate ungated client counts what the server still has open: only its own connections.
        using var observer = new MongoClient(Environment.GetEnvironmentVariable("OASIS_IDLE_MONGO"));
        var whileAsleep = await ConnectionsFrom(observer, "idle-sleep-test");

        using (IdleSleep.BeginActivity())
        {
            await database.RunCommandAsync(ping);
            Assert.True(await ConnectionsFrom(observer, "idle-sleep-test") > 0);
        }
        Assert.Equal(0, whileAsleep);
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

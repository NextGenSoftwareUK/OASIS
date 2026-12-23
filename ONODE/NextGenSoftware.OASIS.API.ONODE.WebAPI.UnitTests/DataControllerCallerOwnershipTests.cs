using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Boot = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The legacy save-holon and save-holons routes run the real DataController over a real HolonManager and a real
/// local file store. Every holon in the saved graph must be new or the caller's, and the check fails closed.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class DataControllerCallerOwnershipTests
{
    /// <summary>A real local file store whose holon lookups can be made to fail, to prove the routes fail closed.</summary>
    private sealed class FlakyLookupStore : LocalFileOASIS
    {
        public FlakyLookupStore(string directory) : base(storageDirectory: directory) { }
        public bool LookupsFail { get; set; }

        public override Task<OASISResult<IHolon>> LoadHolonAsync(Guid id, bool loadChildren = true, bool recursive = true,
            int maxChildDepth = 0, bool continueOnError = true, bool loadChildrenFromProvider = false, int version = 0)
            => LookupsFail
                ? Task.FromResult(new OASISResult<IHolon> { IsError = true, Message = "The store is unavailable." })
                : base.LoadHolonAsync(id, loadChildren, recursive, maxChildDepth, continueOnError, loadChildrenFromProvider, version);
    }

    /// <summary>Access logging is disabled in this host; the service only needs a store to be constructed.</summary>
    private sealed class EmptyAccessLogStore : NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.AccessLog.IAccessLogStore
    {
        public Task<int> PurgeOlderThanAsync(DateTime cutoffUtc, int limit, CancellationToken cancellation) => Task.FromResult(0);
        public Task InsertAsync(IReadOnlyList<NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.AccessLog.AccessLogEvent> batch, CancellationToken cancellation) => Task.CompletedTask;
        public Task<IReadOnlyList<NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.AccessLog.AccessLogEvent>> QueryByHolonAsync(Guid holonId, int limit, int offset, CancellationToken cancellation)
            => Task.FromResult<IReadOnlyList<NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.AccessLog.AccessLogEvent>>(Array.Empty<NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.AccessLog.AccessLogEvent>());
        public Task<IReadOnlyList<NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.AccessLog.AccessLogEvent>> QueryByAvatarAsync(Guid avatarId, int limit, int offset, CancellationToken cancellation)
            => Task.FromResult<IReadOnlyList<NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.AccessLog.AccessLogEvent>>(Array.Empty<NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.AccessLog.AccessLogEvent>());
    }

    private sealed record Host(HttpClient Client, HolonManager Manager, FlakyLookupStore Store, Guid Caller);

    private static async Task WithHostAsync(bool wizard, Func<Host, Task> test)
    {
        var previousDna = Boot.OASISDNA;
        var folder = Directory.CreateTempSubdirectory("oasis-data-owner-");
        var caller = Guid.NewGuid();
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { StorageProviders = new StorageProviderSettings() } };
        var store = new FlakyLookupStore(folder.FullName);
        try
        {
            Assert.False((await store.ActivateProviderAsync()).IsError);
            var providers = new ProviderManager(null, dna)
                { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
            providers.RegisterProvider(store);
            Assert.False(providers.SetAndActivateCurrentStorageProvider(store).IsError);
            var manager = new HolonManager(store, dna, providers);
            Boot.OASISDNA = dna;

            var builder = WebApplication.CreateBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddControllers()
                .AddJsonOptions(options =>
                {
                    options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter(allowIntegerValues: true));
                    NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers.HolonJsonContracts.Configure(options.JsonSerializerOptions);
                })
                .AddApplicationPart(typeof(DataController).Assembly)
                .AddControllersAsServices();
            builder.Services.AddTransient<DataController>(_ => new DataController(manager));
            builder.Services.AddSingleton(_ => new NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.AccessLog.AccessLogService(
                () => dna.OASIS.AccessLog, new EmptyAccessLogStore()));
            builder.Services.AddScoped<NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.AccessLog.AccessLogFilter>();

            await using var app = builder.Build();
            app.Use(async (context, next) =>
            {
                // Authentication is established at the host boundary; the shipping AuthorizeAttribute,
                // model binder and DataController still run.
                context.Items["Avatar"] = new NextGenSoftware.OASIS.API.Core.Holons.Avatar
                {
                    Id = caller,
                    AvatarType = new EnumValue<AvatarType>(wizard ? AvatarType.Wizard : AvatarType.User)
                };
                await next(context);
            });
            app.MapControllers();
            await app.StartAsync();
            try
            {
                var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
                using var client = new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(30) };
                await test(new Host(client, manager, store, caller));
            }
            finally { await app.StopAsync(); }
        }
        finally
        {
            Boot.OASISDNA = previousDna;
            folder.Delete(true);
        }
    }

    private static async Task<Guid> StoreAsync(Host host, Guid owner, string name)
    {
        var holon = new Holon { Id = Guid.NewGuid(), Name = name };
        var saved = await host.Manager.SaveHolonAsync(holon, owner);
        Assert.False(saved.IsError, saved.Message);
        return holon.Id;
    }

    private static async Task<string?> NameAsync(Host host, Guid id)
    {
        var loaded = await host.Manager.LoadHolonAsync(id);
        Assert.False(loaded.IsError, loaded.Message);
        return loaded.Result.Name;
    }

    [Fact]
    public Task SaveHolon_RefusesAChildThatIsAnotherAvatarsHolon_AndLeavesItUnchanged() => WithHostAsync(false, async host =>
    {
        var victim = await StoreAsync(host, Guid.NewGuid(), "victim child");

        using var response = await host.Client.PostAsJsonAsync("/api/data/save-holon", new
        {
            holon = new { name = "mine", children = new[] { new { id = victim, name = "overwritten" } } },
            saveChildren = true
        });

        Assert.True(response.StatusCode == HttpStatusCode.Forbidden, await response.Content.ReadAsStringAsync());
        Assert.Equal("victim child", await NameAsync(host, victim));
    });

    [Fact]
    public Task SaveHolon_StillSavesTheCallersOwnGraph() => WithHostAsync(false, async host =>
    {
        var own = await StoreAsync(host, host.Caller, "own child");

        using var response = await host.Client.PostAsJsonAsync("/api/data/save-holon", new
        {
            holon = new { name = "mine", children = new[] { new { id = own, name = "renamed" } } },
            saveChildren = true
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("renamed", await NameAsync(host, own));
    });

    [Fact]
    public Task SaveHolon_StoresANewHolonAsCreatedByTheCaller_WhateverTheBodySays() => WithHostAsync(false, async host =>
    {
        var id = Guid.NewGuid();
        using var response = await host.Client.PostAsJsonAsync("/api/data/save-holon", new
        {
            holon = new { id, name = "new", createdByAvatarId = Guid.NewGuid() },
            saveChildren = false
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = await host.Manager.LoadHolonAsync(id);
        Assert.Equal(host.Caller, stored.Result.CreatedByAvatarId);
    });

    [Fact]
    public Task SaveHolons_RefusesAChildThatIsAnotherAvatarsHolon_AndLeavesItUnchanged() => WithHostAsync(false, async host =>
    {
        var victim = await StoreAsync(host, Guid.NewGuid(), "victim child");

        using var response = await host.Client.PostAsJsonAsync("/api/data/save-holons", new
        {
            holons = new[] { new { name = "mine", children = new[] { new { id = victim, name = "overwritten" } } } },
            saveChildren = true
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("victim child", await NameAsync(host, victim));
    });

    [Fact]
    public Task SaveHolons_RefusesATopHolonThatIsAnotherAvatarsHolon() => WithHostAsync(false, async host =>
    {
        var victim = await StoreAsync(host, Guid.NewGuid(), "victim");

        using var response = await host.Client.PostAsJsonAsync("/api/data/save-holons", new
        {
            holons = new[] { new { id = victim, name = "overwritten" } }
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("victim", await NameAsync(host, victim));
    });

    [Fact]
    public Task SaveHolons_FailsClosedWhenTheOwnershipLookupFails() => WithHostAsync(false, async host =>
    {
        var victim = await StoreAsync(host, Guid.NewGuid(), "victim");
        host.Store.LookupsFail = true;

        using var response = await host.Client.PostAsJsonAsync("/api/data/save-holons", new
        {
            holons = new[] { new { id = victim, name = "overwritten" } }
        });

        host.Store.LookupsFail = false;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("victim", await NameAsync(host, victim));
    });

    [Fact]
    public Task SaveHolons_LetsAWizardSaveAnotherAvatarsHolon() => WithHostAsync(true, async host =>
    {
        var victim = await StoreAsync(host, Guid.NewGuid(), "victim");

        using var response = await host.Client.PostAsJsonAsync("/api/data/save-holons", new
        {
            holons = new[] { new { id = victim, name = "by wizard" } }
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("by wizard", await NameAsync(host, victim));
    });
}

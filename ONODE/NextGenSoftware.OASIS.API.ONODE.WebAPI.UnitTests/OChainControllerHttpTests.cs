using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Holons.OChain;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>The real OChainController over a real HolonManager and a real SQLite file.</summary>
public sealed class OChainHost : IAsyncLifetime
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("oasis-ochain-http-");
    private SQLLiteDBOASIS _store = null!;
    private WebApplication _app = null!;
    private string ConnectionString => $"Data Source={Path.Combine(_folder.FullName, "ochain.db")};Pooling=False";
    public HttpClient Client { get; private set; } = null!;
    public HolonManager Manager { get; private set; } = null!;
    public OChainSettings Settings { get; } = new() { Enabled = true, CoverAllHolons = true };

    public async Task InitializeAsync()
    {
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
        {
            HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(),
            OChain = Settings
        } };
        _store = new SQLLiteDBOASIS(ConnectionString);
        Assert.False((await _store.ActivateProviderAsync()).IsError);
        var providers = new ProviderManager(null, dna) // A store given here is also registered in the process-wide manager.
            { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(_store);
        Manager = new HolonManager(_store, dna, providers);

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddControllers()
            .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()))
            .AddApplicationPart(typeof(OChainController).Assembly).AddControllersAsServices();
        builder.Services.AddTransient(_ => new OChainController(Manager));
        _app = builder.Build();
        _app.Use(async (context, next) =>
        {
            // Authentication is the host boundary; the shipping AuthorizeAttribute, routing and controller still run.
            if (Guid.TryParse(context.Request.Headers["X-Test-Avatar"], out var caller))
                context.Items["Avatar"] = new NextGenSoftware.OASIS.API.Core.Holons.Avatar
                {
                    Id = caller,
                    AvatarType = new EnumValue<AvatarType>(context.Request.Headers.ContainsKey("X-Test-Wizard") ? AvatarType.Wizard : AvatarType.User)
                };
            await next(context);
        });
        _app.MapControllers();
        await _app.StartAsync();
        var address = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        Client = new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(30) };
    }

    public async Task DisposeAsync()
    {
        Client.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
        await _store.DeActivateProviderAsync();
        _store.Dispose();
        _folder.Delete(true);
    }

    public async Task<(HttpStatusCode Status, JsonElement Result)> GetAsync(string path, Guid caller, bool wizard = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (caller != Guid.Empty) request.Headers.Add("X-Test-Avatar", caller.ToString());
        if (wizard) request.Headers.Add("X-Test-Wizard", "1");
        using var response = await Client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text);
        return (response.StatusCode, json.RootElement.TryGetProperty("result", out var result) ? result.Clone() : json.RootElement.Clone());
    }

    public async Task<IHolon> SaveAsync(Guid owner, string name, Guid parent = default)
    {
        var saved = await Manager.SaveHolonAsync(new Holon { Id = Guid.NewGuid(), Name = name, ParentHolonId = parent, IsActive = true }, owner, saveChildren: false);
        Assert.False(saved.IsError, saved.Message);
        return saved.Result;
    }

    public async Task TamperAsync(Guid id)
    {
        await using var connection = new SqliteConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Holon SET Name='tampered' WHERE upper(Id)=upper($id)";
        command.Parameters.AddWithValue("$id", id.ToString());
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
    }
}

public sealed class OChainControllerHttpTests : IClassFixture<OChainHost>
{
    private readonly OChainHost _host;
    private readonly Guid _owner = Guid.NewGuid();
    public OChainControllerHttpTests(OChainHost host) => _host = host;

    [Fact]
    public async Task TheOwnerVerifiesATreeAndAProofFromItChecksOffline()
    {
        var root = await _host.SaveAsync(_owner, "root");
        var child = await _host.SaveAsync(_owner, "child", root.Id);
        var (status, body) = await _host.GetAsync($"/api/ochain/verify/{root.Id}", _owner);
        Assert.Equal(HttpStatusCode.OK, status);
        var verified = body.GetProperty("result");
        Assert.Equal("Consistent", verified.GetProperty("status").GetString());
        Assert.Equal(2, verified.GetProperty("checkedHolons").GetInt32());

        var (proofStatus, proofBody) = await _host.GetAsync($"/api/ochain/proof/{child.Id}/0?rootHolonId={root.Id}&includeContent=true", _owner);
        Assert.Equal(HttpStatusCode.OK, proofStatus);
        var proof = proofBody.GetProperty("result").Deserialize<OChainProof>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(verified.GetProperty("root").GetString(), proof!.Root);
        Assert.False(string.IsNullOrEmpty(proof.Content));
        Assert.True(OChainProofs.Verify(proof));
        var content = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(proof.Content!));
        Assert.Contains("child", content);
        proof.Content = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(content.Replace("child", "chile")));
        Assert.False(OChainProofs.Verify(proof));
    }

    [Fact]
    public async Task OneTamperedChildIsNamed()
    {
        var root = await _host.SaveAsync(_owner, "root");
        var good = await _host.SaveAsync(_owner, "good", root.Id);
        var bad = await _host.SaveAsync(_owner, "bad", root.Id);
        await _host.TamperAsync(bad.Id);
        var (status, body) = await _host.GetAsync($"/api/ochain/verify/{root.Id}", _owner);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("Broken", body.GetProperty("result").GetProperty("status").GetString());
        Assert.Equal(bad.Id, body.GetProperty("result").GetProperty("firstMismatch").GetProperty("holonId").GetGuid());
        Assert.NotEqual(good.Id, bad.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await _host.GetAsync($"/api/ochain/proof/{bad.Id}/0", _owner)).Status);
    }

    [Fact]
    public async Task OnlyReadersMayAskAndAWizardAlwaysMay()
    {
        var holon = await _host.SaveAsync(_owner, "private");
        foreach (var path in new[] { $"/api/ochain/verify/{holon.Id}", $"/api/ochain/proof/{holon.Id}/0" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await _host.GetAsync(path, Guid.Empty)).Status);
            Assert.Equal(HttpStatusCode.Forbidden, (await _host.GetAsync(path, Guid.NewGuid())).Status);
            Assert.Equal(HttpStatusCode.OK, (await _host.GetAsync(path, Guid.NewGuid(), wizard: true)).Status);
        }
    }

    [Fact]
    public async Task AMissingHolonOrVersionIsNotFound()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _host.GetAsync($"/api/ochain/verify/{Guid.NewGuid()}", _owner)).Status);
        var holon = await _host.SaveAsync(_owner, "versions");
        Assert.Equal(HttpStatusCode.NotFound, (await _host.GetAsync($"/api/ochain/proof/{holon.Id}/99", _owner)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await _host.GetAsync($"/api/ochain/proof/{holon.Id}/-1", _owner)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await _host.GetAsync($"/api/ochain/verify/{Guid.Empty}", _owner)).Status);
    }

    [Fact]
    public async Task CqlRowsCarryProofsOnlyWhenAsked()
    {
        var saved = await _host.SaveAsync(_owner, "row");
        var stored = (await _host.Manager.LoadHolonAsync(saved.Id, loadChildren: false)).Result;
        var access = CosmicQueryReadAccess.OwnerOrPublic(_owner).Result;
        var row = Assert.Single(CqlV1Projection.Create(new[] { stored }, access, false, null, includeProofs: true));
        Assert.Equal("Intact", row.OChain.Status);
        Assert.True(OChainProofs.Verify(row.OChain.Proof));
        Assert.DoesNotContain("oChain", JsonSerializer.Serialize(
            CqlV1Projection.Create(new[] { stored }, access, false, null), new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        stored.Name = "changed";
        var broken = Assert.Single(CqlV1Projection.Create(new[] { stored }, access, false, null, includeProofs: true));
        Assert.Equal("Mismatch", broken.OChain.Status);
        Assert.Null(broken.OChain.Proof);
    }

    [Fact]
    public void SqlProofsAreOnlyAddedToWholeHolonQueries()
    {
        var compiler = new CqlTextCompiler();
        var query = compiler.Compile("SELECT * FROM MongoDBOASIS LIMIT 5");
        Assert.True(CqlTextMiddleware.TryIncludeProofs(ref query));
        Assert.True(query.Body.GetProperty("includeProofs").GetBoolean());
        Assert.Equal(5, query.Body.GetProperty("take").GetInt32());
        var count = compiler.Compile("SELECT COUNT(*) AS Total FROM MongoDBOASIS");
        Assert.False(CqlTextMiddleware.TryIncludeProofs(ref count));
    }

    [Fact]
    public async Task AnchorRoutesAnswerPlainlyWhenNothingIsAnchoredAndOnlyAWizardMaySpend()
    {
        var holon = await _host.SaveAsync(_owner, "not anchored");
        var (listed, anchors) = await _host.GetAsync("/api/ochain/anchors/2026122310", _owner);
        Assert.Equal(HttpStatusCode.OK, listed);
        Assert.Equal(0, anchors.GetProperty("result").GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, (await _host.GetAsync("/api/ochain/anchors/yesterday", _owner)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _host.GetAsync("/api/ochain/anchors/2026122310", Guid.Empty)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await _host.GetAsync("/api/ochain/anchor/" + Guid.NewGuid(), _owner)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await _host.GetAsync($"/api/ochain/anchor-proof/{holon.Id}/0", _owner)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await _host.GetAsync($"/api/ochain/anchor-proof/{holon.Id}/0", Guid.NewGuid())).Status);
        async Task<HttpStatusCode> Post(bool wizard, string after = "")
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/ochain/anchor/" + holon.Id + after);
            request.Headers.Add("X-Test-Avatar", _owner.ToString());
            if (wizard) request.Headers.Add("X-Test-Wizard", "1");
            using var response = await _host.Client.SendAsync(request);
            return response.StatusCode;
        }
        Assert.Equal(HttpStatusCode.Forbidden, await Post(false));
        Assert.Equal(HttpStatusCode.Conflict, await Post(true)); // Anchoring is off on this host.
        Assert.Equal(HttpStatusCode.Forbidden, await Post(false, "/retry"));
        Assert.Equal(HttpStatusCode.Conflict, await Post(true, "/retry"));
    }

    [Fact]
    public async Task AKnownCommitmentIsCheckedAndABadOneIsRefused()
    {
        var holon = await _host.SaveAsync(_owner, "known");
        var (_, first) = await _host.GetAsync($"/api/ochain/verify/{holon.Id}", _owner);
        var commitment = first.GetProperty("result").GetProperty("commitment").GetString();
        var root = first.GetProperty("result").GetProperty("root").GetString();
        var (ok, same) = await _host.GetAsync($"/api/ochain/verify/{holon.Id}?knownCommitment={commitment}&knownRoot={root}", _owner);
        Assert.Equal(HttpStatusCode.OK, ok);
        Assert.Equal("Verified", same.GetProperty("result").GetProperty("status").GetString());
        Assert.False(same.GetProperty("result").GetProperty("rootChanged").GetBoolean());
        var (_, other) = await _host.GetAsync($"/api/ochain/verify/{holon.Id}?knownCommitment={new string('a', 64)}", _owner);
        Assert.NotEqual("Verified", other.GetProperty("result").GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await _host.GetAsync($"/api/ochain/verify/{holon.Id}?knownCommitment=abc", _owner)).Status);
    }

    [Fact]
    public async Task ChecksAreRefusedPlainlyWhileOChainIsOff()
    {
        var holon = await _host.SaveAsync(_owner, "off");
        _host.Settings.Enabled = false; // Tests in one class run one after another.
        try
        {
            foreach (var path in new[] { $"/api/ochain/verify/{holon.Id}", $"/api/ochain/proof/{holon.Id}/0", $"/api/ochain/anchor-proof/{holon.Id}/0",
                         "/api/ochain/anchors/2026122310", $"/api/ochain/anchor/{holon.Id}" })
                Assert.Equal(HttpStatusCode.Conflict, (await _host.GetAsync(path, _owner)).Status);
        }
        finally { _host.Settings.Enabled = true; }
    }
}

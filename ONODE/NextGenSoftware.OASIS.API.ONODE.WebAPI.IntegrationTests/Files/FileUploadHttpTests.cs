using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.Oidc;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.Utilities;
using Xunit;
using Boot = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;
using CoreAvatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.Files
{
    /// <summary>Files saved over HTTP, whole and in chunks, come back byte for byte.</summary>
    [Collection(OidcFlowCollection.Name)]
    public sealed class FileUploadHttpTests : IAsyncLifetime
    {
        private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("oasis-files-e2e-");
        private readonly FieldInfo _managerField = typeof(Program).GetField("_avatarManager", BindingFlags.Static | BindingFlags.NonPublic)!;
        private OASISDNA? _previousBootDna;
        private OASISDNA? _previousManagerDna;
        private object? _previousManager;
        private readonly FieldInfo _providersField = typeof(ProviderManager).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
        private object? _previousProviders;
        private IHost _host = null!;
        private HttpClient _client = null!;

        public async Task InitializeAsync()
        {
            var dna = new OASISDNA();
            dna.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
            dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
            dna.OASIS.Email ??= new EmailSettings();
            dna.OASIS.Email.DisableAllEmails = true;
            dna.OASIS.Security = new SecuritySettings
            {
                SecretKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
                JwtTokenExpirationMinutes = 15,
                RefreshTokenExpirationDays = 7,
            };

            var store = new LocalFileOASIS(storageDirectory: _folder.FullName);
            (await store.ActivateProviderAsync()).IsError.Should().BeFalse();
            // A provider manager of its own, put back afterwards, so this test's store is not left selected for later tests.
            _previousProviders = _providersField.GetValue(null);
            var providers = new ProviderManager(null, dna);
            _providersField.SetValue(null, providers);
            providers.OASISDNA = dna;
            providers.IsAutoFailOverEnabled = providers.IsAutoLoadBalanceEnabled = providers.IsAutoReplicationEnabled = false;
            providers.UnRegisterProvider(ProviderType.LocalFileOASIS);
            providers.RegisterProvider(store).Should().BeTrue();
            providers.SetAndActivateCurrentStorageProvider(store).IsError.Should().BeFalse();
            // Earlier tests in this process leave their own stores in the fail-over lists; only this test's store is used.
            const string only = nameof(ProviderType.LocalFileOASIS);
            providers.SetAndReplaceAutoFailOverListForProviders(only).IsError.Should().BeFalse();
            providers.SetAndReplaceAutoFailOverListForProvidersForAvatarLogin(only).IsError.Should().BeFalse();
            providers.SetAndReplaceAutoFailOverListForProvidersForCheckIfEmailAlreadyInUse(only).IsError.Should().BeFalse();
            providers.SetAndReplaceAutoFailOverListForProvidersForCheckIfUsernameAlreadyInUse(only).IsError.Should().BeFalse();
            var manager = (AvatarManager)Activator.CreateInstance(typeof(AvatarManager),
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new object[] { store, dna, providers }, null)!;

            _previousBootDna = Boot.OASISDNA;
            _previousManagerDna = OASISDNAManager.OASISDNA;
            _previousManager = _managerField.GetValue(null);
            _managerField.SetValue(null, manager);
            Boot.OASISDNA = dna;
            OASISDNAManager.OASISDNA = dna;

            var avatar = new CoreAvatar
            {
                Id = Guid.NewGuid(),
                Username = "files-e2e-" + Guid.NewGuid().ToString("N")[..8],
                Email = $"files-e2e-{Guid.NewGuid():N}@example.invalid",
                IsActive = true,
                Verified = DateTime.UtcNow,
                Password = BCrypt.Net.BCrypt.HashPassword("a-long-test-password"),
                AvatarType = new EnumValue<AvatarType>(AvatarType.User),
            };
            (await store.SaveAvatarAsync(avatar)).IsError.Should().BeFalse();
            var session = await manager.IssueSessionAsync(avatar.Id, "127.0.0.1");
            session.IsError.Should().BeFalse(session.Message);

            _host = await new HostBuilder()
                .ConfigureWebHost(web => web
                    .UseTestServer()
                    .ConfigureServices(services => services
                        // DataController carries the access log filter; the log itself stays off, as this DNA leaves it.
                        .AddSingleton(new NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.AccessLog.AccessLogService(() => dna.OASIS.AccessLog,
                            new NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.AccessLog.MongoAccessLogStore(() => dna)))
                        .AddScoped<NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.AccessLog.AccessLogFilter>()
                        .AddHttpContextAccessor()
                        .AddControllers().ConfigureApplicationPartManager(parts =>
                        {
                            parts.ApplicationParts.Clear();
                            parts.ApplicationParts.Add(new AssemblyPart(typeof(DataController).Assembly));
                            foreach (var feature in parts.FeatureProviders.OfType<ControllerFeatureProvider>().ToList())
                                parts.FeatureProviders.Remove(feature);
                            parts.FeatureProviders.Add(new OnlyDataController());
                        }))
                    .Configure(app =>
                    {
                        app.UseRouting();
                        app.UseMiddleware<JwtMiddleware>();
                        app.UseEndpoints(endpoints => endpoints.MapControllers());
                    }))
                .StartAsync();
            _client = _host.GetTestClient();
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Result.JwtToken);
        }

        public async Task DisposeAsync()
        {
            _client?.Dispose();
            if (_host != null)
            {
                await _host.StopAsync();
                _host.Dispose();
            }
            _managerField.SetValue(null, _previousManager);
            _providersField.SetValue(null, _previousProviders);
            Boot.OASISDNA = _previousBootDna!;
            OASISDNAManager.OASISDNA = _previousManagerDna!;
            try { _folder.Delete(true); } catch (IOException) { /* a store handle may still be open */ }
        }

        /// <summary>Posts to a data endpoint and returns the value inside its OASIS result, failing on any reported error.</summary>
        private async Task<JsonElement> Post(string route, object body)
        {
            var response = await _client.PostAsJsonAsync("/api/data/" + route, body);
            var text = await response.Content.ReadAsStringAsync();
            response.StatusCode.Should().Be(HttpStatusCode.OK, text);
            var result = JsonDocument.Parse(text).RootElement.GetProperty("result");
            result.GetProperty("isError").GetBoolean().Should().BeFalse(text);
            return result.GetProperty("result").Clone();
        }

        [Theory]
        [InlineData(1)]
        [InlineData(100_000)]
        public async Task AFileSavedWholeLoadsUnchanged(int size)
        {
            var data = RandomNumberGenerator.GetBytes(size);

            var id = (await Post("save-file", new { data, fileName = "a", fileExtension = ".bin", mimeType = "application/octet-stream" })).GetGuid();

            (await Post("load-file", new { id })).GetBytesFromBase64().Should().Equal(data);
            var info = await Post("load-file-info", new { id });
            info.GetProperty("isChunked").GetBoolean().Should().BeFalse();
            info.GetProperty("totalSize").GetInt64().Should().Be(size);
        }

        [Fact]
        public async Task AFileSavedInChunksLoadsUnchangedChunkByChunk()
        {
            var chunks = new[] { RandomNumberGenerator.GetBytes(60_000), RandomNumberGenerator.GetBytes(60_000), RandomNumberGenerator.GetBytes(7) };
            var whole = chunks.SelectMany(c => c).ToArray();
            var sha256 = Convert.ToHexString(SHA256.HashData(whole));
            var chunkIds = new List<Guid>();
            foreach (var chunk in chunks)
                chunkIds.Add((await Post("save-file-chunk", new { data = chunk })).GetGuid());

            var id = (await Post("complete-chunked-file", new
            {
                fileName = "big", fileExtension = ".bin", mimeType = "application/octet-stream",
                totalSize = whole.LongLength, sha256, chunkIds,
            })).GetGuid();

            var info = await Post("load-file-info", new { id });
            info.GetProperty("isChunked").GetBoolean().Should().BeTrue();
            info.GetProperty("chunkCount").GetInt32().Should().Be(chunks.Length);
            info.GetProperty("totalSize").GetInt64().Should().Be(whole.LongLength);
            info.GetProperty("sha256").GetString().Should().Be(sha256);
            var loaded = new List<byte>();
            for (var index = 0; index < chunks.Length; index++)
                loaded.AddRange((await Post("load-file-chunk", new { id, index })).GetBytesFromBase64());
            loaded.Should().Equal(whole);
        }

        private sealed class OnlyDataController : ControllerFeatureProvider
        {
            protected override bool IsController(TypeInfo typeInfo) => typeInfo.AsType() == typeof(DataController);
        }
    }
}

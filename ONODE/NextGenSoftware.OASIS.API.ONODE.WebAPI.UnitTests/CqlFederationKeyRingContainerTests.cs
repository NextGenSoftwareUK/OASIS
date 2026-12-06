using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>X07: WEB4 host composition from the environment, plus the role-driven step the
/// two-container acceptance workflow runs in separate containers that share one key volume.</summary>
public sealed class CqlFederationKeyRingContainerTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "oasis-x07-env-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    private static readonly string Hex = new('b', 64);

    private string Pfx(string password)
    {
        Directory.CreateDirectory(directory);
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=x07-env", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        var path = Path.Combine(directory, "ring.pfx");
        System.IO.File.WriteAllBytes(path, created.Export(X509ContentType.Pkcs12, password));
        return path;
    }

    private static Func<string, string> Env(Dictionary<string, string> values) => name => values.TryGetValue(name, out var v) ? v : null;

    [Fact]
    public void UnconfiguredHostHasNoCursorHost()
    {
        var host = CqlFederationKeyRing.HostFromEnvironment(Env(new()));
        Assert.False(host.IsError);
        Assert.Null(host.Result);
    }

    [Fact]
    public void PartialOrInvalidConfigurationIsRefused()
    {
        var keys = Path.Combine(directory, "keys");
        Assert.Equal("CQL_KEY_RING_CONFIGURATION_PARTIAL", CqlFederationKeyRing.HostFromEnvironment(Env(new()
            { [CqlFederationKeyRing.KeyDirectoryVariable] = keys })).ErrorCode);
        var pfx = Pfx("pw");
        Assert.Equal("CQL_KEY_RING_CERTIFICATE_INVALID", CqlFederationKeyRing.HostFromEnvironment(Env(new()
        {
            [CqlFederationKeyRing.KeyDirectoryVariable] = keys, [CqlFederationKeyRing.CertificatePathVariable] = pfx,
            [CqlFederationKeyRing.CertificatePasswordVariable] = "wrong", [CqlFederationKeyRing.DeploymentContractVariable] = Hex
        })).ErrorCode);
        Assert.Equal("CQL_KEY_RING_DEPLOYMENT_INVALID", CqlFederationKeyRing.HostFromEnvironment(Env(new()
        {
            [CqlFederationKeyRing.KeyDirectoryVariable] = keys, [CqlFederationKeyRing.CertificatePathVariable] = pfx,
            [CqlFederationKeyRing.CertificatePasswordVariable] = "pw", [CqlFederationKeyRing.DeploymentContractVariable] = "ABC"
        })).ErrorCode);
    }

    [Fact]
    public void EnvironmentComposedHostsShareCursors()
    {
        var values = new Dictionary<string, string>
        {
            [CqlFederationKeyRing.KeyDirectoryVariable] = Path.Combine(directory, "keys"),
            [CqlFederationKeyRing.CertificatePathVariable] = Pfx("pw"),
            [CqlFederationKeyRing.CertificatePasswordVariable] = "pw",
            [CqlFederationKeyRing.DeploymentContractVariable] = Hex
        };
        var issuer = CqlFederationKeyRing.HostFromEnvironment(Env(values)).Result;
        var reader = CqlFederationKeyRing.HostFromEnvironment(Env(values)).Result;
        var state = State(issuer);
        var token = issuer.Codec.Protect(state);
        Assert.False(token.IsError, token.Message);
        var read = reader.Read(token.Result, state.Actor);
        Assert.False(read.IsError, read.Message);
        Assert.Equal(state.Lineage, read.Result.Lineage);
    }

    private static CqlFederationCursorState State(CqlFederationCursorHost host)
    {
        var now = host.UtcNow;
        return new(Guid.NewGuid(), Hex, host.Deployment, Guid.NewGuid(), Guid.NewGuid(),
            now, now.AddMinutes(4), 0, new[] { ProviderType.MongoDBOASIS }, 1, new[] { 1 }, 1, 1, 1, 1, 1);
    }

    /// <summary>Runs only inside the X07 container workflow (OASIS_X07_ROLE set); a no-op elsewhere.
    /// issue: writes a cursor to the shared exchange; read: must read it; foreign: must be refused.</summary>
    [Fact]
    [Trait("Category", "X07Container")]
    public void ContainerRole()
    {
        var role = Environment.GetEnvironmentVariable("OASIS_X07_ROLE");
        if (string.IsNullOrEmpty(role)) return;
        var exchange = Environment.GetEnvironmentVariable("OASIS_X07_EXCHANGE");
        Assert.False(string.IsNullOrEmpty(exchange));
        var composed = CqlFederationKeyRing.HostFromEnvironment();
        Assert.False(composed.IsError, composed.Message);
        var host = composed.Result;
        Assert.NotNull(host);
        var file = Path.Combine(exchange, "cursor.json");
        string verdict;
        if (role == "issue")
        {
            var state = State(host);
            var token = host.Codec.Protect(state);
            Assert.False(token.IsError, token.Message);
            System.IO.File.WriteAllText(file, JsonSerializer.Serialize(new { token = token.Result, actor = state.Actor, lineage = state.Lineage }));
            verdict = "issued";
        }
        else
        {
            using var doc = JsonDocument.Parse(System.IO.File.ReadAllText(file));
            var token = doc.RootElement.GetProperty("token").GetString();
            var actor = doc.RootElement.GetProperty("actor").GetGuid();
            var read = host.Read(token, actor);
            if (role == "read")
            {
                Assert.False(read.IsError, read.Message);
                Assert.Equal(doc.RootElement.GetProperty("lineage").GetGuid(), read.Result.Lineage);
                verdict = "read";
            }
            else
            {
                Assert.Equal("foreign", role);
                Assert.True(read.IsError);
                verdict = "refused";
            }
        }
        System.IO.File.WriteAllText(Path.Combine(exchange, $"verdict-{role}-{Environment.MachineName}.txt"), verdict);
    }
}

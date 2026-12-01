using System;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>X07 slice: a federation cursor issued by one host is read by another host sharing the key ring.</summary>
public sealed class CqlFederationKeyRingTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "oasis-x07-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

    private static X509Certificate2 Certificate(string name)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=" + name, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pkcs12), null, X509KeyStorageFlags.Exportable);
    }

    private static readonly string Hex = new('a', 64);
    private static CqlFederationCursorState State(DateTimeOffset now) => new(Guid.NewGuid(), Hex, Hex, Guid.NewGuid(), Guid.NewGuid(),
        now, now.AddMinutes(4), 0, new[] { ProviderType.MongoDBOASIS }, 1, new[] { 1 }, 1, 1, 1, 1, 1);

    private static CqlFederationCursorCodec Host(string directory, X509Certificate2 certificate)
    {
        var ring = CqlFederationKeyRing.Create(directory, certificate);
        Assert.False(ring.IsError, ring.Message);
        return new CqlFederationCursorCodec(ring.Result);
    }

    [Fact]
    public void CursorIssuedOnOneHostIsReadOnAnotherAndAfterRestart()
    {
        using var certificate = Certificate("x07-ring");
        var now = DateTimeOffset.UtcNow;
        var state = State(now);
        var token = Host(directory, certificate).Protect(state);
        Assert.False(token.IsError, token.Message);

        foreach (var reader in new[] { Host(directory, certificate), Host(directory, certificate) })
        {
            var read = reader.Unprotect(token.Result, state.Actor, Hex, now);
            Assert.False(read.IsError, read.Message);
            Assert.Equal(state.Lineage, read.Result.Lineage);
        }
        Assert.NotEmpty(Directory.GetFiles(directory, "key-*.xml"));
        Assert.All(Directory.GetFiles(directory, "key-*.xml"), file => Assert.Contains("EncryptedXml", System.IO.File.ReadAllText(file)));
    }

    [Fact]
    public void HostWithoutTheSharedRingCannotReadTheCursor()
    {
        using var certificate = Certificate("x07-ring");
        var now = DateTimeOffset.UtcNow;
        var state = State(now);
        var token = Host(directory, certificate).Protect(state).Result;
        var other = Path.Combine(directory, "other-host");
        var read = Host(other, certificate).Unprotect(token, state.Actor, Hex, now);
        Assert.True(read.IsError);
    }

    [Fact]
    public void RingRequiresAnAbsoluteDirectoryAndAPrivateKeyCertificate()
    {
        using var certificate = Certificate("x07-ring");
        using var publicOnly = X509CertificateLoader.LoadCertificate(certificate.Export(X509ContentType.Cert));
        Assert.Equal("CQL_KEY_RING_DIRECTORY_INVALID", CqlFederationKeyRing.Create("relative/keys", certificate).ErrorCode);
        Assert.Equal("CQL_KEY_RING_CERTIFICATE_INVALID", CqlFederationKeyRing.Create(directory, publicOnly).ErrorCode);
        Assert.Equal("CQL_KEY_RING_CERTIFICATE_INVALID", CqlFederationKeyRing.Create(directory, null).ErrorCode);
    }
}

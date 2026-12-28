using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects;
using CoreAvatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.Utilities;
using Boot = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The real OidcController over a real AvatarManager and a real local file store, with the OIDC settings of one instance.
/// Nothing in the controller or the manager is replaced.
/// </summary>
internal sealed class OidcTestHost : IDisposable
{
    public const string ConfidentialId = "web-app";
    public const string ConfidentialSecret = "confidential-client-secret-for-tests";
    public const string PublicId = "mobile-app";
    public const string OtherId = "other-app";
    public const string Registered = "https://app.example/callback";
    public const string RegisteredWithQuery = "https://app.example/cb?tenant=1";
    public const string OtherRegistered = "https://other.example/callback";
    public const string PublicRegistered = "https://mobile.example/cb";
    public const string Issuer = "https://oasis.test";
    public const string TestKid = "oidc-test-key";

    /// <summary>The RSA key every test host signs with, generated in memory once per test run (never stored).</summary>
    public static readonly string TestKeyPem = NewKeyPem(2048);

    public static string NewKeyPem(int bits)
    {
        using var rsa = RSA.Create(bits);
        return rsa.ExportPkcs8PrivateKeyPem();
    }

    /// <summary>A PKCE verifier and its S256 challenge (RFC 7636 appendix B). Every client sends one.</summary>
    public const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    public const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("oasis-oidc-");
    private readonly OASISDNA? _previousBootDna = Boot.OASISDNA;
    private readonly OASISDNA? _previousManagerDna = OASISDNAManager.OASISDNA;
    private readonly FieldInfo _managerField = typeof(Program).GetField("_avatarManager", BindingFlags.Static | BindingFlags.NonPublic)!;
    private readonly object? _previousManager;

    public OASISDNA Dna { get; }
    public LocalFileOASIS Store { get; }
    public AvatarManager Manager { get; }
    public CoreAvatar Signer { get; }

    public static string Sha256(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    /// <param name="configure">Changes to the OIDC settings.</param>
    /// <param name="mode">The HyperDrive mode. WEB4 serves bearer tokens only in V2, where a session token is bound to the
    /// provider that stored its refresh credential (here the local file store).</param>
    public OidcTestHost(Action<OidcSettings>? configure = null, string mode = HyperDriveModes.Legacy)
    {
        Dna = new OASISDNA { OASIS = { HyperDriveMode = NextGenSoftware.OASIS.API.DNA.HyperDriveModes.Legacy } };
        Dna.OASIS.HyperDriveMode = mode;
        Dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
        Dna.OASIS.Email ??= new EmailSettings();
        Dna.OASIS.Email.DisableAllEmails = true;
        Dna.OASIS.Security = new SecuritySettings
        {
            SecretKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
            JwtTokenExpirationMinutes = 15,
            RefreshTokenExpirationDays = 7,
            Oidc = new OidcSettings
            {
                Enabled = true,
                Issuer = Issuer,
                SigningKeys = new List<OidcSigningKeySettings> { new() { Kid = TestKid, PrivateKeyPem = TestKeyPem } },
                Clients = new List<OidcClientSettings>
                {
                    new() { ClientId = ConfidentialId, Name = "Web app", ClientSecretSha256 = Sha256(ConfidentialSecret), RedirectUris = new() { Registered, RegisteredWithQuery } },
                    new() { ClientId = PublicId, Name = "Mobile app", RedirectUris = new() { PublicRegistered } },
                    new() { ClientId = OtherId, Name = "Other app", ClientSecretSha256 = Sha256("other-secret"), RedirectUris = new() { OtherRegistered } },
                }
            }
        };
        configure?.Invoke(Dna.OASIS.Security.Oidc);

        Store = new LocalFileOASIS(storageDirectory: _folder.FullName);
        Assert.False(Store.ActivateProviderAsync().Result.IsError);
        var providers = new ProviderManager(null, Dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        Assert.True(providers.RegisterProvider(Store));
        Assert.False(providers.SetAndActivateCurrentStorageProvider(Store).IsError);
        if (mode == HyperDriveModes.V2)
            Assert.True(providers.SetAutoFailOverForProvidersForAvatarLogin(true, new[] { ProviderType.LocalFileOASIS }));
        Manager = (AvatarManager)Activator.CreateInstance(typeof(AvatarManager),
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new object[] { Store, Dna, providers }, null)!;

        _previousManager = _managerField.GetValue(null);
        _managerField.SetValue(null, Manager);
        Boot.OASISDNA = Dna;
        OASISDNAManager.OASISDNA = Dna;

        Signer = SaveAvatar();
    }

    public CoreAvatar SaveAvatar()
    {
        var avatar = new CoreAvatar
        {
            Id = Guid.NewGuid(),
            Username = "oidc-" + Guid.NewGuid().ToString("N")[..8],
            Email = $"oidc-{Guid.NewGuid():N}@example.invalid",
            IsActive = true,
            Verified = DateTime.UtcNow,
            Password = BCrypt.Net.BCrypt.HashPassword("a-long-test-password"),
            AvatarType = new EnumValue<AvatarType>(AvatarType.User),
            RefreshToken = "h1-stored-refresh-token-must-never-be-returned",
            RefreshTokens = new List<RefreshToken> { new() { Token = "h1-stored-refresh-token-must-never-be-returned", Expires = DateTime.UtcNow.AddDays(1), Created = DateTime.UtcNow } },
        };
        var saved = Store.SaveAvatarAsync(avatar).Result;
        Assert.False(saved.IsError, saved.Message);
        return avatar;
    }

    /// <summary>A controller whose request is signed in as <paramref name="signedIn"/> (null: not signed in).</summary>
    public OidcController Controller(IAvatar? signedIn = null, string? authorization = null)
    {
        var http = new DefaultHttpContext();
        http.Request.Scheme = "https";
        http.Request.Host = new HostString("oasis.test");
        http.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("203.0.113.9");
        if (signedIn != null) http.Items["Avatar"] = signedIn;
        if (authorization != null) http.Request.Headers.Authorization = authorization;
        return new OidcController { ControllerContext = new ControllerContext { HttpContext = http } };
    }

    public static JsonElement Json(IActionResult result)
    {
        var value = result switch { ObjectResult o => o.Value, JsonResult j => j.Value, _ => null };
        Assert.NotNull(value);
        return JsonSerializer.SerializeToElement(value);
    }

    /// <summary>A property of a successful response; a failure shows the response that came back instead.</summary>
    public static string Prop(IActionResult result, string name)
    {
        var body = Json(result);
        Assert.True(body.TryGetProperty(name, out var value), "Unexpected response: " + body.GetRawText());
        return value.GetString()!;
    }

    public static string Error(IActionResult result) => Json(result).GetProperty("error").GetString()!;

    /// <summary>The authorisation code from a redirect to the client.</summary>
    public static string CodeOf(IActionResult result)
    {
        var redirect = Assert.IsType<RedirectResult>(result);
        var query = QueryHelpers.ParseQuery(new Uri(redirect.Url, UriKind.Absolute).Query);
        return query["code"].ToString();
    }

    public void Dispose()
    {
        _managerField.SetValue(null, _previousManager);
        Boot.OASISDNA = _previousBootDna!;
        OASISDNAManager.OASISDNA = _previousManagerDna!;
        try { _folder.Delete(true); } catch (IOException) { /* a store handle may still be open */ }
    }
}

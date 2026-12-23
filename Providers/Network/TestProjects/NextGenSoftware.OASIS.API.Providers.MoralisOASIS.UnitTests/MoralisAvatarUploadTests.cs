using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.MoralisOASIS.UnitTests;

/// <summary>
/// Saving an avatar through Moralis uploads it to IPFS, which is public and permanent: the upload holds the avatar's storage
/// record and none of its credentials. The Moralis API is a local recorder on 127.0.0.1.
/// </summary>
[TestClass]
public sealed class MoralisAvatarUploadTests
{
    private static readonly string[] Secrets =
    {
        "stored-password-hash", "verification-token-value", "reset-token-value", "jwt-token-value", "refresh-token-value",
        "stored-refresh-token-value", "wallet-private-key-value"
    };

    [TestMethod]
    public async Task TheIpfsUploadHoldsTheProfileAndNoCredential()
    {
        using var api = new LocalHttpRecorder(request => request.Target.EndsWith("/ipfs/uploadFolder")
            ? (200, "{\"path\":\"ipfs://bafyprobe/avatar.json\"}")
            : (200, "{\"version\":\"probe\"}"));
        var provider = new MoralisOASIS("probe-api-key", api.Url);
        var avatar = new Avatar
        {
            Id = Guid.NewGuid(), Username = "ipfsuser", Email = "ipfs@example.invalid",
            Password = "$2a$11$stored-password-hash", VerificationToken = "verification-token-value", ResetToken = "reset-token-value",
            JwtToken = "jwt-token-value", RefreshToken = "refresh-token-value",
            RefreshTokens = new List<RefreshToken> { new() { Token = "stored-refresh-token-value" } },
            ProviderWallets = new Dictionary<ProviderType, List<IProviderWallet>>
            {
                [ProviderType.EthereumOASIS] = new() { new ProviderWallet { WalletAddress = "0xabc", PrivateKey = "wallet-private-key-value" } }
            }
        };

        var result = await provider.SaveAvatarAsync(avatar);

        Assert.IsFalse(result.IsError, result.Message);
        var upload = api.Requests.Single(r => r.Target.EndsWith("/ipfs/uploadFolder"));
        using var body = JsonDocument.Parse(upload.Body);
        var content = Encoding.UTF8.GetString(Convert.FromBase64String(UploadContent(body.RootElement)));
        foreach (var secret in Secrets)
            Assert.IsFalse(content.Contains(secret), $"the IPFS upload must not hold {secret}");
        StringAssert.Contains(content, "ipfsuser");
        StringAssert.Contains(content, avatar.Id.ToString());
    }

    private static string UploadContent(JsonElement body) =>
        (body.ValueKind == JsonValueKind.Array ? body[0] : body).GetProperty("content").GetString()!;
}

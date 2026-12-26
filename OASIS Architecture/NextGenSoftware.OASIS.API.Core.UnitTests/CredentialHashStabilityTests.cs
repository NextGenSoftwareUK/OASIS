using System.Security.Cryptography;
using System.Text;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Managers;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>
/// Stored refresh-token hashes and messaging allowance record ids are persisted, so the way Core computes them (which must
/// also build for netstandard2.1) may never change their values.
/// </summary>
public class CredentialHashStabilityTests
{
    [Fact]
    public void TheStoredRefreshTokenFormIsTheLowercaseSha256OfTheToken()
    {
        // SHA-256("abc"), the FIPS 180-2 test vector.
        Assert.Equal("h1-ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", RefreshCredentialStorage.StoredForm("abc"));
        const string token = "a-presented-refresh-token-\u00e9";
        Assert.Equal("h1-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token))), RefreshCredentialStorage.StoredForm(token));
    }

    [Fact]
    public void AMessagingAllowanceRecordIdIsTheFirst16BytesOfItsSha256()
    {
        var avatar = Guid.Parse("6f1f6c1e-0d3b-4d36-9a55-2f9b8c1f0a11");
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"oasis-messaging-quota|{MessageSendQuota.SendKind}|{avatar:D}"));
        Assert.Equal(new Guid(hash.AsSpan(0, 16)), MessageSendQuota.RecordId(MessageSendQuota.SendKind, avatar));
    }
}

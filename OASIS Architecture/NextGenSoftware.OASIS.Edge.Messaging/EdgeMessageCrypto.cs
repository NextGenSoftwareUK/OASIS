using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace NextGenSoftware.OASIS.Edge.Messaging;

/// <summary>
/// End-to-end encryption of message content, byte-compatible with @oasisomniverse/web4-api/messaging (crypto.ts):
/// "oasis-e2e:v1:" + base64(JSON envelope). AES-256-GCM content key wrapped per device under
/// SHA-256(ECDH shared secret || "oasis-e2e:v1:" + deviceId); content bound to "oasis-e2e:v1|messageId|fromAvatarId".
/// </summary>
public static class EdgeMessageCrypto
{
    public const string Prefix = "oasis-e2e:v1:";
    private const int TagLength = 16;

    public static bool IsEncrypted(string content) => content.StartsWith(Prefix, StringComparison.Ordinal);

    public static string Encrypt(string plain, Guid messageId, Guid fromAvatarId, Guid senderDeviceId,
        IReadOnlyCollection<EdgeDevicePublicKey> recipients)
    {
        if (recipients.Count == 0) throw new InvalidOperationException("There is no recipient device to encrypt for.");
        using var ephemeral = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var contentKey = Random(32);
        var iv = Random(12);
        var envelope = new EdgeE2eEnvelope
        {
            Sender = senderDeviceId.ToString("D"),
            EphemeralKey = Convert.ToBase64String(ephemeral.ExportSubjectPublicKeyInfo()),
            Iv = Convert.ToBase64String(iv),
            CipherText = Convert.ToBase64String(Seal(contentKey, iv, Encoding.UTF8.GetBytes(plain), Aad(messageId, fromAvatarId)))
        };
        foreach (var recipient in recipients)
        {
            using var other = ImportPublic(recipient.PublicKey);
            var wrapIv = Random(12);
            envelope.Keys.Add(new EdgeE2eWrappedKey
            {
                DeviceId = recipient.DeviceId.ToString("D"),
                Iv = Convert.ToBase64String(wrapIv),
                Key = Convert.ToBase64String(Seal(WrappingKey(ephemeral, other, recipient.DeviceId), wrapIv, contentKey, null))
            });
        }
        return Prefix + Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(envelope));
    }

    /// <summary>Throws <see cref="CryptographicException"/> when this device is not a recipient or the data was altered.</summary>
    public static string Decrypt(string content, Guid messageId, Guid fromAvatarId, EdgeDeviceIdentity identity)
    {
        if (!IsEncrypted(content)) throw new CryptographicException("Not an encrypted message.");
        var envelope = JsonSerializer.Deserialize<EdgeE2eEnvelope>(Convert.FromBase64String(content.Substring(Prefix.Length)))
                       ?? throw new CryptographicException("The encrypted envelope is empty.");
        var id = identity.DeviceId.ToString("D");
        var mine = envelope.Keys.FirstOrDefault(k => string.Equals(k.DeviceId, id, StringComparison.OrdinalIgnoreCase))
                   ?? throw new CryptographicException("This message was not encrypted for this device.");
        using var privateKey = identity.OpenPrivateKey();
        using var ephemeral = ImportPublic(envelope.EphemeralKey);
        var contentKey = Open(WrappingKey(privateKey, ephemeral, identity.DeviceId), Convert.FromBase64String(mine.Iv),
            Convert.FromBase64String(mine.Key), null);
        return Encoding.UTF8.GetString(Open(contentKey, Convert.FromBase64String(envelope.Iv),
            Convert.FromBase64String(envelope.CipherText), Aad(messageId, fromAvatarId)));
    }

    private static byte[] Aad(Guid messageId, Guid fromAvatarId) =>
        Encoding.UTF8.GetBytes($"oasis-e2e:v1|{messageId:D}|{fromAvatarId:D}");

    private static byte[] WrappingKey(ECDiffieHellman mine, ECDiffieHellman other, Guid deviceId) =>
        mine.DeriveKeyFromHash(other.PublicKey, HashAlgorithmName.SHA256, null,
            Encoding.UTF8.GetBytes($"{Prefix}{deviceId:D}"));

    private static ECDiffieHellman ImportPublic(string spki)
    {
        var ecdh = ECDiffieHellman.Create();
        ecdh.ImportSubjectPublicKeyInfo(Convert.FromBase64String(spki), out _);
        return ecdh;
    }

    private static byte[] Random(int length)
    {
        var bytes = new byte[length];
        using var generator = RandomNumberGenerator.Create();
        generator.GetBytes(bytes);
        return bytes;
    }

    // WebCrypto appends the GCM tag to the cipher text; keep the same layout.
    private static byte[] Seal(byte[] key, byte[] iv, byte[] plain, byte[]? aad)
    {
        var cipher = new byte[plain.Length];
        var tag = new byte[TagLength];
        using (var aes = new AesGcm(key)) aes.Encrypt(iv, plain, cipher, tag, aad);
        return cipher.Concat(tag).ToArray();
    }

    private static byte[] Open(byte[] key, byte[] iv, byte[] data, byte[]? aad)
    {
        if (data.Length < TagLength) throw new CryptographicException("The cipher text is too short.");
        var plain = new byte[data.Length - TagLength];
        using var aes = new AesGcm(key);
        aes.Decrypt(iv, data.AsSpan(0, plain.Length), data.AsSpan(plain.Length, TagLength), plain, aad);
        return plain;
    }
}

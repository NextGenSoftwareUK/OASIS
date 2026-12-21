using System.Text;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Edge.Messaging;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests.Messaging;

public sealed partial class MessagingSqliteTests
{
    /// <summary>
    /// The end-to-end invariant: a client encrypts before sending, WEB4 stores and syncs only the oasis-e2e:v1 envelope,
    /// and the plain text never reaches the server's storage. Every file under the real SQLite store is scanned.
    /// </summary>
    [Fact]
    public async Task EncryptedContent_IsStoredAndSyncedAsTheEnvelopeOnly_TheServerNeverSeesPlainText()
    {
        var bobDevice = EdgeDeviceIdentity.Create(Guid.NewGuid());
        var aliceDevice = EdgeDeviceIdentity.Create(Guid.NewGuid());
        Assert.False((await _messaging.PublishDeviceKeyAsync(_bob, new PublishDeviceKeyRequest
            { DeviceId = bobDevice.DeviceId, PublicKey = bobDevice.PublicKey })).IsError);

        // The sender reads the recipient's device directory from WEB4, as the SDK and Edge clients do.
        var directory = (await _messaging.GetDeviceKeysAsync(_bob)).Result
            .Select(k => new EdgeDevicePublicKey { DeviceId = k.DeviceId, PublicKey = k.PublicKey }).ToList();
        directory.Add(new EdgeDevicePublicKey { DeviceId = aliceDevice.DeviceId, PublicKey = aliceDevice.PublicKey });

        var secret = "plain-" + Guid.NewGuid().ToString("N");
        var id = Guid.NewGuid();
        var envelope = EdgeMessageCrypto.Encrypt(secret, id, _alice, aliceDevice.DeviceId, directory);
        var sent = await _messaging.SendMessageAsync(_alice, new MessageSendRequest { Id = id, ToAvatarId = _bob, Content = envelope });
        Assert.False(sent.IsError, sent.Message);

        var synced = (await _messaging.GetMessagesSinceAsync(_bob, null, 50)).Result.Messages.Single(m => m.Id == id);
        Assert.Equal(envelope, synced.Content);
        Assert.Equal(secret, EdgeMessageCrypto.Decrypt(synced.Content, id, _alice, bobDevice));
        Assert.Equal(secret, EdgeMessageCrypto.Decrypt(synced.Content, id, _alice, aliceDevice));

        var marker = Encoding.UTF8.GetBytes(secret);
        var storeDirectory = Path.GetDirectoryName(_database.Split(';')[0].Substring("Data Source=".Length))!;
        var files = Directory.GetFiles(storeDirectory, "*", SearchOption.AllDirectories);
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            byte[] bytes;
            using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var copy = new MemoryStream()) { stream.CopyTo(copy); bytes = copy.ToArray(); }
            Assert.True(bytes.AsSpan().IndexOf(marker) < 0, $"Plain text found in server storage file {Path.GetFileName(file)}.");
        }
    }
}

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.ONODE.Core.Network;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.ONET.IntegrationTests;

/// <summary>Two real ONET nodes on loopback TCP; the device node runs one HyperDrive sync exchange against the host node.</summary>
public static class SyncOverTcp
{
    public static async Task<(SyncExchangeRequest Sent, OASISResult<SyncExchangeResponse> Received)> ExchangeAsync()
    {
        var (device, deviceId, devicePublic) = await StartAsync();
        var (host, hostId, hostPublic) = await StartAsync();
        try
        {
            device.RegisterNodePublicKey(hostId, hostPublic);
            host.RegisterNodePublicKey(deviceId, devicePublic);
            Check(await device.ConnectToNodeAsync(hostId, $"127.0.0.1:{host.ListenPort}"));
            Check(await host.ConnectToNodeAsync(deviceId, $"127.0.0.1:{device.ListenPort}"));

            var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            using var deviceEndpoint = new ONETRequestResponseEndpoint(new ONETTcpApplicationMessageChannel(device));
            using var hostEndpoint = new ONETRequestResponseEndpoint(new ONETTcpApplicationMessageChannel(host));
            hostEndpoint.RegisterHandler(ONETHyperDriveSyncTransport.OperationName, (context, _) =>
            {
                var request = JsonSerializer.Deserialize<SyncExchangeRequest>(context.PayloadJson, web);
                var response = new SyncExchangeResponse { NextPullCheckpoint = "after-" + request.DeviceId.ToString("N") };
                return Task.FromResult(new OASISResult<string> { Result = JsonSerializer.Serialize(response, web) });
            });

            var sent = new SyncExchangeRequest { DeviceId = Guid.NewGuid(), AvatarId = Guid.NewGuid(), MaximumRemoteChanges = 10 };
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            return (sent, await new ONETHyperDriveSyncTransport(deviceEndpoint, hostId).ExchangeAsync(sent, timeout.Token));
        }
        finally
        {
            await device.StopNetworkAsync();
            await host.StopNetworkAsync();
        }
    }

    private static async Task<(ONETProtocol Node, string Id, string PublicKey)> StartAsync()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var publicKey = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
        var id = Convert.ToHexString(SHA256.HashData(Convert.FromBase64String(publicKey))).ToLowerInvariant();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        var node = new ONETProtocol(storageProvider: null) { ListenPort = port };
        Check(await node.StartNetworkAsync());
        node.RegisterLocalNodeIdentity(id, publicKey, Convert.ToBase64String(key.ExportPkcs8PrivateKey()));
        return (node, id, publicKey);
    }

    private static void Check<T>(OASISResult<T> result)
    {
        if (result.IsError) throw new InvalidOperationException(result.Message);
    }
}

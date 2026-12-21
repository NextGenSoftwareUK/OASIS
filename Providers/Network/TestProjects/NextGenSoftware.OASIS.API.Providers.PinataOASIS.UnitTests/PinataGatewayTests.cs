using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace NextGenSoftware.OASIS.API.Providers.PinataOASIS.UnitTests;

[TestClass]
public class PinataGatewayTests
{
    [DataTestMethod]
    [DataRow("fixture", 200)]
    [DataRow("", 200)]
    [DataRow("fixture", 403)]
    public async Task MetadataDoesNotCarryApiCredentialsOrReturnErrorPages(string jwt, int status)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var gateway = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";
        var service = new PinataService("key", "secret", jwt, "https://api.invalid", gateway);
        var read = service.GetFileContentAsync("test-cid");
        using var client = await listener.AcceptTcpClientAsync(timeout.Token);
        using var stream = client.GetStream();
        using var reader = new StreamReader(stream);
        Assert.AreEqual("GET /ipfs/test-cid HTTP/1.1", await reader.ReadLineAsync(timeout.Token));
        while (await reader.ReadLineAsync(timeout.Token) is { Length: > 0 } line)
        {
            var name = line.Split(':')[0].ToLowerInvariant();
            Assert.IsFalse(name is "authorization" or "pinata_api_key" or "pinata_secret_api_key" or "cookie");
        }
        var response = $"HTTP/1.1 {status} Test\r\nContent-Length: 4\r\nConnection: close\r\n\r\ndata";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(response), timeout.Token);
        Assert.AreEqual(status == 200 ? "data" : "", await read.WaitAsync(timeout.Token));
    }
}

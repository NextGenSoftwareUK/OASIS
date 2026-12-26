using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace NextGenSoftware.OASIS.API.Providers.PinataOASIS.UnitTests;

[TestClass]
public class PinataGatewayTests
{
    [DataTestMethod]
    [DataRow("fixture", 200, false)]
    [DataRow("", 200, false)]
    [DataRow("fixture", 403, false)]
    [DataRow("fixture", 206, true)]
    [DataRow("fixture", 206, false)]
    [DataRow("fixture", 200, true)]
    public async Task MetadataDoesNotCarryApiCredentialsOrReturnErrorPages(string jwt, int status, bool ranged)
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
        var range = ranged ? "Content-Range: bytes 0-3/8\r\n" : "";
        var response = $"HTTP/1.1 {status} Test\r\n{range}Content-Length: 4\r\nConnection: close\r\n\r\ndata";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(response), timeout.Token);
        Assert.AreEqual(status == 200 && !ranged ? "data" : "", await read.WaitAsync(timeout.Token));
    }
}

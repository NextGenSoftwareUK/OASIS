using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.UnitTests;

/// <summary>A failed activation names the setting only: neither the endpoint's address nor what it answered is in the
/// reply or the log.</summary>
[TestClass]
public class SolanaActivationMessageTests
{
    [TestMethod]
    public async Task ARefusedHealthCheckNamesTheSettingOnly()
    {
        var socket = new TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        var port = ((IPEndPoint)socket.LocalEndpoint).Port;
        socket.Stop();

        using var endpoint = new HttpListener();
        endpoint.Prefixes.Add($"http://127.0.0.1:{port}/");
        endpoint.Start();
        var answering = Task.Run(async () =>
        {
            var call = await endpoint.GetContextAsync();
            call.Response.StatusCode = 401;
            var body = Encoding.UTF8.GetBytes("unknown key MARKER-made-up-rpc-key");
            await call.Response.OutputStream.WriteAsync(body);
            call.Response.Close();
        });

        var logged = new List<string>();
        void Capture(object sender, OASISErrorEventArgs e) => logged.Add($"{e.Reason} {e.Exception}");
        OASISErrorHandling.OnError += Capture;
        try
        {
            var provider = new SolanaOASIS($"http://127.0.0.1:{port}/?api-key=MARKER-made-up-rpc-key", "", "");
            var result = await provider.ActivateProviderAsync();

            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "ConnectionString");
            Assert.IsFalse($"{result.Message} {result.DetailedMessage} {result.Exception}".Contains("MARKER"), "the reply carries the value");
            Assert.IsTrue(logged.Count > 0, "the failure is logged");
            Assert.IsFalse(logged.Any(line => line.Contains("MARKER")), "the log carries the value");
            await answering;
        }
        finally { OASISErrorHandling.OnError -= Capture; }
    }
}

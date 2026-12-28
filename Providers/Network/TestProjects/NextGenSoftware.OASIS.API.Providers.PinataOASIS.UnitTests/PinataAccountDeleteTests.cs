using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.PinataOASIS.UnitTests;

/// <summary>Account delete over real HTTP against a local server speaking Pinata's paths; nothing calls Pinata.</summary>
[TestClass]
public class PinataAccountDeleteTests
{
    private static readonly Guid Id = Guid.NewGuid();

    [TestMethod]
    public async Task EveryCopyUnderTheAccountIdIsRemovedAndNothingElse()
    {
        var files = new Dictionary<string, string?>
        {
            ["detail"] = $"{{\"Id\":\"{Id}\"}}",
            ["text"] = "not json",
            ["other"] = $"{{\"Id\":\"{Guid.NewGuid()}\"}}",
            ["account"] = $"{{\"Id\":\"{Id}\"}}"
        };
        var (result, unpinned) = await Delete(files);

        Assert.IsFalse(result.IsError, result.Message);
        CollectionAssert.AreEquivalent(new[] { "detail", "account" }, unpinned);
    }

    [TestMethod]
    public async Task AFileThatCannotBeReadFailsTheDeleteInsteadOfSayingNotFound()
    {
        var (result, unpinned) = await Delete(new Dictionary<string, string?> { ["account"] = null });

        Assert.IsTrue(result.IsError);
        Assert.IsFalse(result.Message.Contains("not found in Pinata"), result.Message);
        Assert.AreEqual(0, unpinned.Length);
    }

    /// <summary>A null content is served as a server error.</summary>
    private static async Task<(NextGenSoftware.OASIS.Common.OASISResult<bool> Result, string[] Unpinned)> Delete(Dictionary<string, string?> files)
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var url = $"http://127.0.0.1:{((IPEndPoint)probe.LocalEndpoint).Port}";
        probe.Stop();

        var unpinned = new ConcurrentBag<string>();
        using var server = new HttpListener();
        server.Prefixes.Add(url + "/");
        server.Start();
        var serving = Task.Run(async () =>
        {
            while (server.IsListening)
            {
                HttpListenerContext context;
                try { context = await server.GetContextAsync(); }
                catch (Exception) when (!server.IsListening) { return; }

                var path = context.Request.Url!.AbsolutePath;
                var name = path.Split('/').Last();
                string? body = "{}";
                if (path == "/data/pinList")
                    body = "{\"rows\":[" + string.Join(",", files.Keys.Select(x => $"{{\"ipfs_pin_hash\":\"{x}\"}}")) + "]}";
                else if (path.StartsWith("/ipfs/"))
                    body = files[name];
                else if (path.StartsWith("/pinning/unpin/"))
                    unpinned.Add(name);

                context.Response.StatusCode = body == null ? 500 : 200;
                var bytes = Encoding.UTF8.GetBytes(body ?? "unavailable");
                await context.Response.OutputStream.WriteAsync(bytes);
                context.Response.Close();
            }
        });

        var provider = new PinataOASIS(url, "key", "secret", "jwt", url);
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        var result = await provider.DeleteAvatarAsync(Id);
        server.Stop();
        await serving;
        return (result, unpinned.ToArray());
    }
}

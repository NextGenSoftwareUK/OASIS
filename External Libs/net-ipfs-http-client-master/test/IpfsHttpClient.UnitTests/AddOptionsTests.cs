using System.Net;
using System.Net.Sockets;
using System.Text;
using Ipfs.CoreApi;
using Ipfs.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IpfsHttpClient.UnitTests;

/// <summary>What the client puts on the wire for an add, captured by a loopback listener.</summary>
[TestClass]
public class AddOptionsTests
{
    [TestMethod]
    public async Task Chosen_hash_and_cid_base_are_sent_as_their_names()
    {
        var query = await QueryOfAsync(new AddFileOptions { Hash = "sha2-512", Encoding = "base32", Pin = false });

        StringAssert.Contains(query, "&hash=sha2-512&");
        StringAssert.Contains(query, "&cid-base=base32&");
        StringAssert.Contains(query, "pin=false");
    }

    [TestMethod]
    public async Task Default_options_send_only_the_chunker()
    {
        var query = await QueryOfAsync(new AddFileOptions());

        Assert.IsFalse(query.Contains("hash=") || query.Contains("cid-base=") || query.Contains("pin="), query);
        StringAssert.Contains(query, "chunker=size-");
    }

    private static async Task<string> QueryOfAsync(AddFileOptions options)
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var url = $"http://127.0.0.1:{((IPEndPoint)probe.LocalEndpoint).Port}";
        probe.Stop();
        using var listener = new HttpListener();
        listener.Prefixes.Add(url + "/");
        listener.Start();
        var received = Task.Run(async () =>
        {
            var context = await listener.GetContextAsync();
            var query = Uri.UnescapeDataString(context.Request.Url.Query) + "&";
            await context.Request.InputStream.CopyToAsync(Stream.Null);
            await context.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(
                "{\"Name\":\"\",\"Hash\":\"QmaozNR7DZHQK1ZcU9p7QdrshMvXqWK6gpu5rmrkPdT3L4\",\"Size\":\"11\"}"));
            context.Response.Close();
            return query;
        });

        await new IpfsClient(url).FileSystem.AddTextAsync("hello world", options);
        return await received.WaitAsync(TimeSpan.FromSeconds(30));
    }
}

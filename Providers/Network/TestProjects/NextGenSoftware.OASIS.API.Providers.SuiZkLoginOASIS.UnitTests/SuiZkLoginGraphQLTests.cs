using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Common;
using Provider = NextGenSoftware.OASIS.API.Providers.SuiZkLoginOASIS.SuiZkLoginOASIS;

namespace NextGenSoftware.OASIS.API.Providers.SuiZkLoginOASIS.UnitTests
{
    /// <summary>The provider against a loopback server that answers in the GraphQL RPC's response shape.</summary>
    [TestClass]
    public class SuiZkLoginGraphQLTests
    {
        private static string Page(string id, string name, bool more) =>
            "{\"data\":{\"address\":{\"objects\":{\"pageInfo\":{\"hasNextPage\":" + (more ? "true" : "false") + ",\"endCursor\":\"c1\"},\"nodes\":[{\"address\":\"" + id +
            "\",\"contents\":{\"type\":{\"repr\":\"0x2::x::Y\"},\"display\":" + (name == null ? "null" : "{\"output\":{\"name\":\"" + name + "\"}}") + "}}]}}}}";

        [TestMethod]
        public async Task ExportFollowsTheCursorAndResolvesTheLinkedAddress()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var url = $"http://127.0.0.1:{((IPEndPoint)probe.LocalEndpoint).Port}/";
            probe.Stop();
            using var server = new HttpListener();
            server.Prefixes.Add(url);
            server.Start();
            var requests = new System.Collections.Generic.List<string>();
            var serving = Task.Run(async () =>
            {
                foreach (var body in new[] { Page("0x1", "first", true), Page("0x2", null, false) })
                {
                    var context = await server.GetContextAsync();
                    requests.Add(await new System.IO.StreamReader(context.Request.InputStream).ReadToEndAsync());
                    context.Response.ContentType = "application/json";
                    await context.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(body));
                    context.Response.Close();
                }
            });

            var provider = new Provider(url) { AddressForAvatar = _ => new OASISResult<string>("0xabc") };
            var export = await provider.ExportAllDataForAvatarByIdAsync(Guid.NewGuid());
            await serving;

            Assert.IsFalse(export.IsError, export.Message);
            CollectionAssert.AreEqual(new[] { "first", "0x2" }, export.Result.Select(h => h.Name).ToArray());
            StringAssert.Contains(requests[0], "0xabc");
            StringAssert.Contains(requests[1], "\"c\":\"c1\"");
        }

        [TestMethod]
        public async Task AnAvatarWithoutALinkedAddressIsRefused()
        {
            var provider = new Provider("http://127.0.0.1:1/") { AddressForAvatar = _ => new OASISResult<string>((string)null) };
            var detail = await provider.LoadAvatarDetailAsync(Guid.NewGuid());
            Assert.IsTrue(detail.IsError);
            StringAssert.Contains(detail.Message, "no linked Sui address");
        }
    }
}

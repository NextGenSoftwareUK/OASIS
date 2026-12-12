using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Common;
using Provider = NextGenSoftware.OASIS.API.Providers.DecentralandOASIS.DecentralandOASIS;

namespace NextGenSoftware.OASIS.API.Providers.DecentralandOASIS.UnitTests
{
    [TestClass]
    public class DecentralandByAvatarIdTests
    {
        [TestMethod]
        public async Task TheLinkedAddressIsWhatTheCatalystIsAskedFor()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var url = $"http://127.0.0.1:{((IPEndPoint)probe.LocalEndpoint).Port}/";
            probe.Stop();
            using var catalyst = new HttpListener();
            catalyst.Prefixes.Add(url);
            catalyst.Start();
            var path = Task.Run(async () =>
            {
                var context = await catalyst.GetContextAsync();
                await context.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes("{\"avatars\":[{\"name\":\"Ada\",\"description\":\"builder\"}]}"));
                context.Response.Close();
                return context.Request.Url!.AbsolutePath;
            });

            var provider = new Provider(url) { AddressForAvatar = _ => new OASISResult<string>("0xabc") };
            var detail = await provider.LoadAvatarDetailAsync(Guid.NewGuid());

            Assert.AreEqual("/lambdas/profiles/0xabc", await path);
            Assert.IsFalse(detail.IsError, detail.Message);
            Assert.AreEqual("builder", detail.Result.Description);
        }

        [TestMethod]
        public async Task AnAvatarWithoutALinkedAddressIsRefused()
        {
            var provider = new Provider("http://127.0.0.1:1") { AddressForAvatar = _ => new OASISResult<string>((string)null!) };
            foreach (var message in new[]
            {
                (await provider.LoadAvatarAsync(Guid.NewGuid())).Message,
                (await provider.LoadAvatarDetailAsync(Guid.NewGuid())).Message,
                (await provider.ExportAllDataForAvatarByIdAsync(Guid.NewGuid())).Message
            })
                StringAssert.Contains(message, "no linked Ethereum address");
        }
    }
}

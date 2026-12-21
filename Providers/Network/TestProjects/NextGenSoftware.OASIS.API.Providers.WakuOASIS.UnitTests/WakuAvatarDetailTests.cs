using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using Waku = NextGenSoftware.OASIS.API.Providers.WakuOASIS.WakuOASIS;

namespace NextGenSoftware.OASIS.API.Providers.WakuOASIS.UnitTests
{
    [TestClass]
    public class WakuAvatarDetailTests
    {
        [TestMethod]
        public void TheLastMessageForAnIdIsTheCurrentDetail()
        {
            var first = new AvatarDetail { Id = Guid.NewGuid(), Username = "ada", Email = "ada@example.com", Town = "London" };
            var second = new AvatarDetail { Id = first.Id, Username = "ada", Email = "ada@example.com", Town = "Paris" };
            var other = new AvatarDetail { Id = Guid.NewGuid(), Username = "bob", Email = "bob@example.com" };

            var current = Waku.CurrentDetails(new[] { Waku.ToDetailRecord(first), new Holon { Name = "not a detail" }, Waku.ToDetailRecord(other), Waku.ToDetailRecord(second) });

            Assert.AreEqual(2, current.Count);
            Assert.AreEqual("Paris", current.Single(d => d.Id == first.Id).Town);
            Assert.AreEqual("bob@example.com", current.Single(d => d.Id == other.Id).Email);
        }

        [TestMethod]
        public async Task ReadsAndWritesFailClearlyWithoutANode()
        {
            var provider = WakuOASISTestFactory.Create();
            Assert.IsTrue((await provider.SaveAvatarDetailAsync(new AvatarDetail())).IsError);
            Assert.IsTrue((await provider.ImportAsync(null)).IsError);
        }

        [TestMethod]
        public async Task ActivationAndDeactivationSetTheProviderState()
        {
            var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            probe.Start();
            var url = $"http://127.0.0.1:{((System.Net.IPEndPoint)probe.LocalEndpoint).Port}/";
            probe.Stop();
            using var node = new System.Net.HttpListener();
            node.Prefixes.Add(url);
            node.Start();
            var answer = Task.Run(async () => (await node.GetContextAsync()).Response.Close());

            var provider = new Waku(url.TrimEnd('/'));
            var activated = await provider.ActivateProviderAsync();
            await answer;

            Assert.IsFalse(activated.IsError, activated.Message);
            Assert.IsTrue(provider.IsProviderActivated);
            await provider.DeActivateProviderAsync();
            Assert.IsFalse(provider.IsProviderActivated);
        }
    }
}

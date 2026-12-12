using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using Provider = NextGenSoftware.OASIS.API.Providers.ZkSyncSSOOASIS.ZkSyncSSOOASIS;

namespace NextGenSoftware.OASIS.API.Providers.ZkSyncSSOOASIS.UnitTests
{
    /// <summary>Once ConfigureEvm is called these members must run the shared EVM storage, not the unconfigured refusal.
    /// The on-chain behaviour is proven by the EVM storage conformance run.</summary>
    [TestClass]
    public class ZkSyncSSOConfiguredDelegationTests
    {
        private static IEnumerable<(string Name, Func<Provider, Task<string>> Call)> Members()
        {
            yield return ("LoadAllAvatarsAsync", async p => (await p.LoadAllAvatarsAsync()).Message);
            yield return ("LoadAvatarDetailAsync", async p => (await p.LoadAvatarDetailAsync(Guid.NewGuid())).Message);
            yield return ("LoadAvatarDetailByEmailAsync", async p => (await p.LoadAvatarDetailByEmailAsync("a@b.c")).Message);
            yield return ("LoadAvatarDetailByUsernameAsync", async p => (await p.LoadAvatarDetailByUsernameAsync("a")).Message);
            yield return ("LoadAllAvatarDetailsAsync", async p => (await p.LoadAllAvatarDetailsAsync()).Message);
            yield return ("SaveAvatarDetailAsync", async p => (await p.SaveAvatarDetailAsync(new AvatarDetail { Id = Guid.NewGuid() })).Message);
            yield return ("DeleteAvatarAsync", async p => (await p.DeleteAvatarAsync(Guid.NewGuid())).Message);
            yield return ("DeleteAvatarByEmailAsync", async p => (await p.DeleteAvatarByEmailAsync("a@b.c")).Message);
            yield return ("DeleteAvatarByUsernameAsync", async p => (await p.DeleteAvatarByUsernameAsync("a")).Message);
            yield return ("LoadAllHolonsAsync", async p => (await p.LoadAllHolonsAsync()).Message);
            yield return ("LoadHolonsByMetaDataAsync", async p => (await p.LoadHolonsByMetaDataAsync("k", "v")).Message);
            yield return ("ImportAsync", async p => (await p.ImportAsync(new[] { (IHolon)new Holon { Id = Guid.NewGuid() } })).Message);
            yield return ("ExportAllDataForAvatarByIdAsync", async p => (await p.ExportAllDataForAvatarByIdAsync(Guid.NewGuid())).Message);
            yield return ("ExportAllDataForAvatarByUsernameAsync", async p => (await p.ExportAllDataForAvatarByUsernameAsync("a")).Message);
            yield return ("ExportAllDataForAvatarByEmailAsync", async p => (await p.ExportAllDataForAvatarByEmailAsync("a@b.c")).Message);
            yield return ("ExportAllAsync", async p => (await p.ExportAllAsync()).Message);
        }

        [TestMethod]
        public async Task ConfiguredMembersLeaveTheUnconfiguredPath()
        {
            var unconfigured = new Provider();
            // A closed loopback port: the call reaches the EVM client and fails there, without any network traffic.
            var configured = new Provider().ConfigureEvm("http://127.0.0.1:1",
                "0xac0974bec39a17e36ba4a6b4d238ff944bacb478cbed5efcae784d7bf4f2ff80", "0x5FbDB2315678afecb367f032d93F642f64180aa3", 31337);
            foreach (var (name, call) in Members())
            {
                var refusal = await call(unconfigured);
                Assert.IsFalse(string.IsNullOrEmpty(refusal), name + " should refuse when unconfigured");
                Assert.AreNotEqual(refusal, await call(configured), name + " did not delegate");
            }
        }
    }
}

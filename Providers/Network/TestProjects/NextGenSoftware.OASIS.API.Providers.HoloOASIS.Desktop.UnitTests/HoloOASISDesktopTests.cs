using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using DesktopHolo = NextGenSoftware.OASIS.API.Providers.HoloOASIS.Desktop.HoloOASIS;
using CanonicalHolo = NextGenSoftware.OASIS.API.Providers.HoloOASIS.HoloOASIS;

namespace NextGenSoftware.OASIS.API.Providers.HoloOASIS.Desktop.UnitTests
{
    [TestClass]
    public class HoloOASISDesktopTests
    {
        private const string UnreachableAdmin = "ws://127.0.0.1:1";

        [TestMethod]
        public void DesktopAdapter_IsAnObsoleteSealedSubclassOfTheCanonicalProvider()
        {
            Assert.IsTrue(typeof(CanonicalHolo).IsAssignableFrom(typeof(DesktopHolo)));
            Assert.IsTrue(typeof(DesktopHolo).IsSealed);
            var obsolete = (ObsoleteAttribute)Attribute.GetCustomAttribute(typeof(DesktopHolo), typeof(ObsoleteAttribute));
            Assert.IsNotNull(obsolete);
            StringAssert.Contains(obsolete.Message, "canonical");
        }

        [TestMethod]
        public void AdminUriConstructor_DefaultsToLocalNodeWithoutHoloNetwork()
        {
            var desktop = new DesktopHolo(UnreachableAdmin);
            Assert.IsTrue(desktop.UseLocalNode);
            Assert.IsFalse(desktop.UseHoloNetwork, "The desktop adapter targets a local conductor and must not default to the hosted Holo network.");
            Assert.AreEqual("https://holo.host", desktop.HoloNetworkURI);
            Assert.IsTrue(desktop.UseHoloNETORMReflection);
            Assert.IsNotNull(desktop.HoloNETClientAdmin);
            Assert.IsNull(desktop.HoloNETClientAppAgent);
        }

        [TestMethod]
        public void DesktopDefault_DiffersFromTheCanonicalHoloNetworkDefault()
        {
            var canonical = new CanonicalHolo(UnreachableAdmin);
            var desktop = new DesktopHolo(UnreachableAdmin);
            Assert.IsTrue(canonical.UseHoloNetwork);
            Assert.IsFalse(desktop.UseHoloNetwork);
        }

        [TestMethod]
        public void Constructors_ForwardExplicitSettingsAndProviderIdentity()
        {
            var desktop = new DesktopHolo(UnreachableAdmin, "ws://127.0.0.1:2", null, "https://example.invalid",
                useLocalNode: false, useHoloNetwork: true, useHoloNETORMReflection: false);
            Assert.IsFalse(desktop.UseLocalNode);
            Assert.IsTrue(desktop.UseHoloNetwork);
            Assert.IsFalse(desktop.UseHoloNETORMReflection);
            Assert.AreEqual("https://example.invalid", desktop.HoloNetworkURI);
            Assert.AreEqual("HoloOASIS", desktop.ProviderName);
            Assert.AreEqual(ProviderType.HoloOASIS, desktop.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.StorageLocalAndNetwork, desktop.ProviderCategory.Value);
        }

        [TestMethod]
        public async Task Activation_WithoutAnyConductorClient_IsRefused()
        {
            var desktop = new DesktopHolo(adminClient: null, appAgentClient: null);
            var result = await desktop.ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(result.Result);
            StringAssert.Contains(result.Message, "requires an app client");
            Assert.IsFalse(desktop.IsProviderActivated);
        }

        [TestMethod]
        public async Task Activation_AgainstAnUnreachableConductor_IsAnError()
        {
            var desktop = new DesktopHolo(UnreachableAdmin);
            var activation = desktop.ActivateProviderAsync();
            var finished = await Task.WhenAny(activation, Task.Delay(TimeSpan.FromSeconds(90)));
            Assert.AreSame(activation, finished, "Activation against a closed port must fail, not hang.");
            Assert.IsTrue(activation.Result.IsError);
            Assert.IsFalse(activation.Result.Result);
            Assert.IsFalse(desktop.IsProviderActivated);
        }
    }
}

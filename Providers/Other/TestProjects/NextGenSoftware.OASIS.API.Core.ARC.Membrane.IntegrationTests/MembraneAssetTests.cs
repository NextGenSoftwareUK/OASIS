using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using NextGenSoftware.OASIS.API.Core.ARC.Membrane;

namespace NextGenSoftware.OASIS.API.Core.ARC.Membrane.IntegrationTests
{
    [TestClass]
    public class MembraneAssetTests
    {
        /// <summary>Runs the shipped addNumbers.js module with the real Node runtime.</summary>
        [TestMethod]
        public void ShippedNodeModule_AddsItsArguments()
        {
            var module = Path.Combine(AppContext.BaseDirectory, "addNumbers.js");
            var start = new ProcessStartInfo("node") { RedirectStandardOutput = true, UseShellExecute = false };
            start.ArgumentList.Add("-e");
            start.ArgumentList.Add("require(process.argv[1])((e, r) => console.log(r), 2, 3)");
            start.ArgumentList.Add(module);
            using var node = Process.Start(start);
            var output = node.StandardOutput.ReadToEnd();
            node.WaitForExit();
            Assert.AreEqual(0, node.ExitCode);
            Assert.AreEqual("5", output.Trim());
        }

        [TestMethod]
        public void EveryDrawingCall_RefusesBecauseNoRendererExists()
        {
            var methods = typeof(PsyberManager).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            Assert.IsTrue(methods.Length > 0);
            foreach (var method in methods)
            {
                var arguments = method.GetParameters().Select(p => p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null).ToArray();
                var error = Assert.ThrowsException<TargetInvocationException>(() => method.Invoke(new PsyberManager(), arguments));
                Assert.IsInstanceOfType(error.InnerException, typeof(NotSupportedException), method.Name);
            }
        }
    }
}

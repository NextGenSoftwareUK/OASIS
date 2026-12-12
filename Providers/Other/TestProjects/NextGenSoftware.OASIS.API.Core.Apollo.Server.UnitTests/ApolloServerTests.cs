using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Apollo.Server;

namespace NextGenSoftware.OASIS.API.Core.Apollo.Server.UnitTests
{
    [TestClass]
    public class ApolloServerTests
    {
        [TestMethod]
        public void ShutdownServer_WhenNothingWasStarted_IsANoOp()
        {
            ApolloServer.ShutdownServer();
            ApolloServer.ShutdownServer();
        }

        [TestMethod]
        public void StartServer_WithoutInstalledDependencies_RefusesAndNamesTheServerDirectory()
        {
            var serverDirectory = Path.Combine(AppContext.BaseDirectory, "server");
            Assert.IsFalse(Directory.Exists(Path.Combine(serverDirectory, "node_modules")), "Precondition: no npm install in the test output.");

            var error = Assert.ThrowsException<InvalidOperationException>(() => ApolloServer.StartServer());
            StringAssert.Contains(error.Message, "npm install");
            StringAssert.Contains(error.Message, serverDirectory);
        }
    }
}

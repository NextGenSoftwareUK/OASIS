using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Apollo.Server;

namespace NextGenSoftware.OASIS.API.Core.Apollo.Server.IntegrationTests
{
    [TestClass]
    public class ApolloServerProcessTests
    {
        /// <summary>Installs the shipped server with npm (needs Node and the npm registry), starts it and queries it.</summary>
        [TestMethod]
        public async Task StartedServer_AnswersAGraphQLQueryAndStops()
        {
            var directory = Path.Combine(AppContext.BaseDirectory, "server");
            using var install = Process.Start(new ProcessStartInfo
            {
                WorkingDirectory = directory,
                FileName = OperatingSystem.IsWindows() ? "npm.cmd" : "npm",
                Arguments = "ci",
                UseShellExecute = false
            });
            await install.WaitForExitAsync();
            Assert.AreEqual(0, install.ExitCode, "npm ci failed.");

            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            ApolloServer.StartServer();
            try
            {
                string body = null;
                var deadline = DateTime.UtcNow.AddSeconds(60);
                while (body == null && DateTime.UtcNow < deadline)
                {
                    try
                    {
                        using var response = await http.PostAsync("http://127.0.0.1:4000/",
                            new StringContent("{\"query\":\"{ __typename }\"}", Encoding.UTF8, "application/json"));
                        body = await response.Content.ReadAsStringAsync();
                    }
                    catch (HttpRequestException) { await Task.Delay(500); }
                }
                StringAssert.Contains(body, "\"__typename\":\"Query\"");
            }
            finally { ApolloServer.ShutdownServer(); }
        }
    }
}

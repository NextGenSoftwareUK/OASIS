using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Driver;

namespace MongoReplicaSetCoordinator.IntegrationTests
{
    /// <summary>
    /// Runs the real tool as a process against a real local MongoDB replica set (never Atlas). CI starts the container and sets
    /// OASIS_COORDINATOR_TEST_MONGODB_URI to its connection string; a missing variable FAILS these tests, they never skip.
    /// Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class MongoReplicaSetCoordinatorIntegrationTests
    {
        public const string Variable = "OASIS_COORDINATOR_TEST_MONGODB_URI";

        private static string Uri()
        {
            var uri = Environment.GetEnvironmentVariable(Variable);
            Assert.IsFalse(string.IsNullOrWhiteSpace(uri), $"{Variable} must name a real local MongoDB replica set started by CI.");
            Assert.IsFalse(uri.Contains("mongodb.net", StringComparison.OrdinalIgnoreCase), "The shared Atlas cluster must never be used for tests.");
            return uri;
        }

        private static string FirstHost(string uri) => MongoUrl.Create(uri).Servers.First().ToString();

        private static (int Exit, string Out, string Err) Run(params string[] args)
        {
            var dll = Path.Combine(AppContext.BaseDirectory, "MongoReplicaSetCoordinator.dll");
            Assert.IsTrue(File.Exists(dll), dll);
            var info = new ProcessStartInfo("dotnet") { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
            info.ArgumentList.Add(dll);
            foreach (var arg in args) info.ArgumentList.Add(arg);
            using var process = Process.Start(info);
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            Assert.IsTrue(process.WaitForExit(120000), "tool did not finish");
            return (process.ExitCode, output.Result, error.Result);
        }

        [TestMethod, TestCategory("Integration")]
        public void InitOnAnAlreadyInitialisedReplicaSetReturnsOnceThePrimaryIsWritable()
        {
            var uri = Uri();
            var (exit, _, err) = Run("init", uri, FirstHost(uri));
            Assert.AreEqual(0, exit, err);
        }

        [TestMethod, TestCategory("Integration")]
        public void InitIsRepeatable()
        {
            var uri = Uri();
            Assert.AreEqual(0, Run("init", uri, FirstHost(uri)).Exit);
            Assert.AreEqual(0, Run("init", uri, FirstHost(uri)).Exit);
        }

        [TestMethod, TestCategory("Integration")]
        public void PrimaryPortPrintsThePortOfTheWritablePrimary()
        {
            var uri = Uri();
            Assert.AreEqual(0, Run("init", uri, FirstHost(uri)).Exit);
            var (exit, output, err) = Run("primary-port", uri);
            Assert.AreEqual(0, exit, err);
            Assert.AreEqual(MongoUrl.Create(uri).Servers.First().Port, int.Parse(output.Trim()));
        }

        [TestMethod, TestCategory("Integration")]
        public void InitWithoutAnyHostIsRefused()
        {
            var (exit, _, err) = Run("init", Uri());
            Assert.AreNotEqual(0, exit);
            StringAssert.Contains(err, "At least one replica-set host is required");
        }
    }
}

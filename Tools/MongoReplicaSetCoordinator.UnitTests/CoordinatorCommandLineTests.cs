using System;
using System.Diagnostics;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MongoReplicaSetCoordinator.UnitTests
{
    /// <summary>
    /// Command-line contract of the real tool, run as a process. The replica-set commands need a real MongoDB and are covered
    /// by the CI Mongo container jobs, never by the shared Atlas cluster. Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class CoordinatorCommandLineTests
    {
        private static (int Exit, string Err) Run(params string[] args)
        {
            var dll = Path.Combine(AppContext.BaseDirectory, "MongoReplicaSetCoordinator.dll");
            Assert.IsTrue(File.Exists(dll), dll);
            var info = new ProcessStartInfo("dotnet") { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
            info.ArgumentList.Add(dll);
            foreach (var arg in args) info.ArgumentList.Add(arg);
            using var process = Process.Start(info);
            var error = process.StandardError.ReadToEndAsync();
            process.StandardOutput.ReadToEnd();
            Assert.IsTrue(process.WaitForExit(60000));
            return (process.ExitCode, error.Result);
        }

        [TestMethod]
        public void MissingArgumentsPrintUsageAndExitTwo()
        {
            var (exit, error) = Run();
            Assert.AreEqual(2, exit);
            StringAssert.Contains(error, "Usage");
            Assert.AreEqual(2, Run("init").Exit);
        }

        [TestMethod]
        public void UnknownCommandIsRejectedWithoutConnecting()
        {
            var (exit, error) = Run("bogus", "mongodb://127.0.0.1:1");
            Assert.AreEqual(2, exit);
            StringAssert.Contains(error, "Unknown command 'bogus'");
        }
    }
}

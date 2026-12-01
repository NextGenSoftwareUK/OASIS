using System;
using System.Diagnostics;
using System.IO;

namespace NextGenSoftware.OASIS.API.Core.Apollo.Server
{
    public static class ApolloServer
    {
        static Process apolloProcess = null;

        public static void StartServer()
        {
            //Make sure the server is not already running
            if (apolloProcess != null && !apolloProcess.HasExited)
                return;

            string serverDirectory = Path.Combine(AppContext.BaseDirectory, "server");

            if (!Directory.Exists(Path.Combine(serverDirectory, "node_modules")))
                throw new InvalidOperationException($"Apollo server dependencies are missing: run 'npm install' in {serverDirectory}.");

            apolloProcess = Process.Start(new ProcessStartInfo
            {
                WorkingDirectory = serverDirectory,
                FileName = OperatingSystem.IsWindows() ? "npm.cmd" : "npm",
                Arguments = "start",
                UseShellExecute = false
            });
        }

        public static void ShutdownServer()
        {
            if (apolloProcess == null)
                return;

            // Only the server this class started (npm and its node children), never other npm processes on the machine.
            if (!apolloProcess.HasExited)
                apolloProcess.Kill(entireProcessTree: true);

            apolloProcess.Dispose();
            apolloProcess = null;
        }
    }
}

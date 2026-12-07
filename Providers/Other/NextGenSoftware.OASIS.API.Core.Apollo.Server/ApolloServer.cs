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
                // Node runs the server directly: started by bare name, npm.cmd looks for npm inside the working folder on Windows.
                FileName = "node",
                Arguments = "src/index.js",
                UseShellExecute = false
            });
        }

        public static void ShutdownServer()
        {
            if (apolloProcess == null)
                return;

            // Only the server this class started (and its children), never other node processes on the machine.
            if (!apolloProcess.HasExited)
                apolloProcess.Kill(entireProcessTree: true);

            apolloProcess.Dispose();
            apolloProcess = null;
        }
    }
}

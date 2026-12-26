using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers.Interop;
using NextGenSoftware.OASIS.API.ONODE.Core.Network;
using NextGenSoftware.OASIS.API.ONODE.Core.Providers.Interop;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests
{
    /// <summary>
    /// A shared host (every process unless it chose local mode) never loads or runs libraries and never makes the
    /// gateway's outbound calls: an interop provider cannot even be made there, so no script, program or assembly is
    /// started or loaded, and the gateway answers with an error before any request leaves the host.
    /// </summary>
    [Collection("OASIS singletons")]
    public sealed class InteropAndGatewayServerModeTests : IDisposable
    {
        public InteropAndGatewayServerModeTests() => ServerFiles.ResetToDefault();

        public void Dispose() => ServerFiles.ResetToDefault();

        [Fact]
        public async Task ProcessExecutionHelper_OnAServer_StartsNothing()
        {
            string dir = Path.Combine(Path.GetTempPath(), "oasis-helper-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string script = Path.Combine(dir, "s.sh");
            File.WriteAllText(script, "echo hi\n");
            try
            {
                var run = await ProcessExecutionHelper.ExecuteScriptFunctionAsync<string>(Path.Combine(Environment.SystemDirectory, "cmd.exe"), script, "f", new object[0]);

                run.IsError.Should().BeTrue();
                run.ErrorCode.Should().Be(ServerFiles.LocalOnlyErrorCode);
                ProcessExecutionHelper.DetectRuntime("dotnet").Should().BeNull("probing a runtime starts a program");
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Fact]
        public async Task ShellScriptProvider_OnAServer_NeverRunsTheScript()
        {
            string dir = Path.Combine(Path.GetTempPath(), "oasis-interop-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string marker = Path.Combine(dir, "ran.txt");
            string script = Path.Combine(dir, "lib.sh");
            File.WriteAllText(script, "greet() { echo hi > \"" + marker.Replace("\\", "/") + "\"; }\n");

            try
            {
                Func<Task> use = async () =>
                {
                    var provider = new ShellScriptInteropProvider();
                    await provider.InitializeAsync();
                    var loaded = await provider.LoadLibraryAsync(script);
                    if (!loaded.IsError && loaded.Result != null)
                        await provider.InvokeAsync<string>(loaded.Result.LibraryId, "greet; echo y");
                };

                await use.Should().ThrowAsync<UnauthorizedAccessException>();
                File.Exists(marker).Should().BeFalse("nothing may run on a shared host");
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Theory]
        [InlineData(typeof(DotNetInteropProvider))]
        [InlineData(typeof(NativePInvokeProvider))]
        [InlineData(typeof(PythonInteropProvider))]
        [InlineData(typeof(JavaScriptInteropProvider))]
        [InlineData(typeof(PowerShellInteropProvider))]
        [InlineData(typeof(RestApiInteropProvider))]
        [InlineData(typeof(GrpcInteropProvider))]
        [InlineData(typeof(WebAssemblyInteropProvider))]
        public void EveryInteropProvider_OnAServer_CannotBeMade(Type providerType)
        {
            Action make = () => Activator.CreateInstance(providerType);

            make.Should().Throw<TargetInvocationException>().WithInnerException<UnauthorizedAccessException>();
        }

        [Fact]
        public void EveryInteropProviderType_HasTheGuard()
        {
            var providers = typeof(ShellScriptInteropProvider).Assembly.GetTypes();
            foreach (var type in providers)
            {
                if (type.IsAbstract || type.IsInterface || type.Namespace != typeof(ShellScriptInteropProvider).Namespace)
                    continue;
                if (!typeof(NextGenSoftware.OASIS.API.ONODE.Core.Interfaces.Interop.ILibraryInteropProvider).IsAssignableFrom(type))
                    continue;

                Action make = () => Activator.CreateInstance(type);
                make.Should().Throw<TargetInvocationException>($"{type.Name} must refuse on a shared host")
                    .WithInnerException<UnauthorizedAccessException>();
            }
        }

        [Fact]
        public async Task InteropFactoryAndManager_OnAServer_Refuse()
        {
            var factory = await NextGenSoftware.OASIS.API.ONODE.Core.Managers.Interop.LibraryInteropFactory.CreateDefaultManagerAsync();
            Action makeManager = () => new NextGenSoftware.OASIS.API.ONODE.Core.Managers.Interop.LibraryInteropManager();

            factory.IsError.Should().BeTrue();
            factory.ErrorCode.Should().Be(ServerFiles.LocalOnlyErrorCode);
            makeManager.Should().Throw<UnauthorizedAccessException>();
        }

        [Fact]
        public void InteropProvider_InLocalMode_CanBeMade()
        {
            ServerFiles.UseLocalMode();

            Action make = () => new ShellScriptInteropProvider();

            make.Should().NotThrow();
        }

        [Fact]
        public async Task Gateway_OnAServer_SendsNothing()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            int accepted = 0;
            using var stop = new CancellationTokenSource();
            var acceptLoop = Task.Run(async () =>
            {
                try
                {
                    while (!stop.IsCancellationRequested)
                    {
                        using var client = await listener.AcceptTcpClientAsync(stop.Token);
                        Interlocked.Increment(ref accepted);
                    }
                }
                catch (OperationCanceledException) { }
                catch (SocketException) { }
                catch (ObjectDisposedException) { }
            });

            try
            {
                var gateway = new ONETAPIGateway(storageProvider: null);
                typeof(ONETAPIGateway).GetField("_isInitialized", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(gateway, true);
                var bridge = new APIBridge
                {
                    Id = "local", Name = "Local", Status = "Active", IsActive = true, Type = "web2", NetworkType = "web2",
                    Endpoints = new List<string> { $"http://127.0.0.1:{port}/data" }
                };
                typeof(ONETAPIGateway).GetField("_apiBridges", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .SetValue(gateway, new Dictionary<string, APIBridge> { ["local"] = bridge });

                var result = await gateway.CallUnifiedAPIAsync("data", null, "web2");
                await Task.Delay(300);

                result.IsError.Should().BeTrue();
                Volatile.Read(ref accepted).Should().Be(0, "a shared host makes no gateway calls");
            }
            finally
            {
                stop.Cancel();
                listener.Stop();
                await acceptLoop;
            }
        }
    }
}

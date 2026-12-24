using System.Net;
using System.Runtime.CompilerServices;
using NextGenSoftware.OASIS.API.ONODE.Core.Network;

internal static class LoopbackOnly
{
    // Runs before any test: nothing here may listen where another machine could reach it.
    [ModuleInitializer]
    internal static void Use() => ONETListenAddress.HostOverride = IPAddress.Loopback;
}

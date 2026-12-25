using System;
using System.IO;
using System.Runtime.InteropServices;

namespace OGEditorSDK.Native.TestHarness
{
    /// <summary>
    /// The published NativeAOT library, loaded the way a C++ editor loads it. OGEDITOR_API_PATH must name it
    /// (dotnet publish "OASIS Omniverse/OGEditorSDK/Native" -r &lt;rid&gt; -c Release). Missing is a failure, never a skip.
    /// </summary>
    public static unsafe class OGEditorNativeLibrary
    {
        public static void Exercise()
        {
            string path = Environment.GetEnvironmentVariable("OGEDITOR_API_PATH");
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                throw new InvalidOperationException("OGEDITOR_API_PATH must name the published ogeditor_api shared library.");

            IntPtr library = NativeLibrary.Load(Path.GetFullPath(path));
            var init = (delegate* unmanaged<byte*, byte*, IntPtr>)NativeLibrary.GetExport(library, "ogeditor_init");
            var dispose = (delegate* unmanaged<IntPtr, void>)NativeLibrary.GetExport(library, "ogeditor_dispose");
            var version = (delegate* unmanaged<byte*, int, int>)NativeLibrary.GetExport(library, "ogeditor_version");
            var adapters = (delegate* unmanaged<byte*, int, int>)NativeLibrary.GetExport(library, "ogeditor_list_adapters");
            var byType = (delegate* unmanaged<IntPtr, int, byte*, int, int>)NativeLibrary.GetExport(library, "ogeditor_get_asset_by_type");

            const int Length = 65536;
            byte[] buffer = new byte[Length];
            fixed (byte* b = buffer)
            {
                IntPtr handle = init(null, null);
                Require(handle != IntPtr.Zero, "ogeditor_init returned no handle");
                Require(version(b, Length) == 0 && Read(b) == "1.0.0", "ogeditor_version");
                Require(adapters(b, Length) == 0 && Read(b).Contains("\"formatId\":\"udmf\""), "ogeditor_list_adapters");
                Require(byType(handle, 5900, b, Length) == 0 && Read(b).Contains("oasis_portal"), "ogeditor_get_asset_by_type");
                dispose(handle);
                Require(byType(handle, 5900, b, Length) == -1, "a disposed handle must be refused");
            }
        }

        private static string Read(byte* buffer) => Marshal.PtrToStringUTF8((IntPtr)buffer);

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Native ABI check failed: " + message);
        }
    }
}

using System;
using System.Runtime.InteropServices;
using System.Text;
using OGEditorSDK.Native;
using Xunit;

namespace OGEditorSDK.Native.UnitTests
{
    public sealed unsafe class NativeExportsTests
    {
        private static IntPtr Init()
        {
            delegate* unmanaged<byte*, byte*, IntPtr> init = &NativeExports.Init;
            return init(null, null);
        }

        private static void Close(IntPtr handle)
        {
            delegate* unmanaged<IntPtr, void> dispose = &NativeExports.Dispose;
            dispose(handle);
        }

        [Fact]
        public void VersionIsWrittenAndATooSmallBufferIsRefused()
        {
            delegate* unmanaged<byte*, int, int> version = &NativeExports.Version;
            byte* buffer = stackalloc byte[16];
            Assert.Equal(0, version(buffer, 16));
            Assert.Equal("1.0.0", Marshal.PtrToStringUTF8((IntPtr)buffer));
            Assert.Equal(-2, version(buffer, 5));
            Assert.Equal(-2, version(null, 16));
        }

        [Fact]
        public void AssetLookupByTypeReturnsJsonAndRecordsTheLastError()
        {
            delegate* unmanaged<IntPtr, int, byte*, int, int> byType = &NativeExports.GetAssetByType;
            delegate* unmanaged<IntPtr, byte*, int, int> lastError = &NativeExports.LastError;
            byte* buffer = stackalloc byte[1024];
            IntPtr handle = Init();
            try
            {
                Assert.Equal(0, byType(handle, 5900, buffer, 1024));
                Assert.Contains("\"nativeClassname\":\"oasis_portal\"", Marshal.PtrToStringUTF8((IntPtr)buffer));
                Assert.Equal(-4, byType(handle, -5, buffer, 1024));
                Assert.Equal(0, lastError(handle, buffer, 1024));
                Assert.Equal("not found: -5", Marshal.PtrToStringUTF8((IntPtr)buffer));
            }
            finally { Close(handle); }
            Assert.Equal(-1, byType(handle, 5900, buffer, 1024));
        }

        [Fact]
        public void AFailedStarPushIsReportedAndRetryingDoesNotDuplicateThePortal()
        {
            delegate* unmanaged<byte*, byte*, IntPtr> init = &NativeExports.Init;
            delegate* unmanaged<IntPtr, byte*, byte*, int> append = &NativeExports.AppendPortal;
            delegate* unmanaged<IntPtr, byte*, int, int> lastError = &NativeExports.LastError;
            string directory = System.IO.Directory.CreateTempSubdirectory("ogeditor-native-").FullName;
            string map = System.IO.Path.Combine(directory, "e1m1.map");
            byte[] url = Encoding.UTF8.GetBytes("http://127.0.0.1:1\0");   // nothing listens here
            byte[] path = Encoding.UTF8.GetBytes(map + "\0");
            byte[] portal = Encoding.UTF8.GetBytes("{\"thingId\":1,\"destinationGame\":\"OQUAKE\",\"destinationMap\":\"e1m1\"}\0");
            byte* buffer = stackalloc byte[1024];
            IntPtr handle;
            fixed (byte* u = url) handle = init(u, null);
            try
            {
                fixed (byte* p = path, j = portal)
                {
                    Assert.Equal(-7, append(handle, p, j));
                    Assert.Equal(-7, append(handle, p, j));
                }
                Assert.Equal(0, lastError(handle, buffer, 1024));
                Assert.Contains("not to STAR", Marshal.PtrToStringUTF8((IntPtr)buffer));
                Assert.Single(OGEditorSDK.OGMapSidecar.Load(map).Portals);
            }
            finally
            {
                Close(handle);
                System.IO.Directory.Delete(directory, true);
            }
        }

        [Fact]
        public void ClassnameMapsToThingType()
        {
            delegate* unmanaged<IntPtr, byte*, byte*, int*, int> map = &NativeExports.ClassnameToThingType;
            byte[] game = Encoding.UTF8.GetBytes("OQUAKE\0"), name = Encoding.UTF8.GetBytes("monster_shambler\0");
            IntPtr handle = Init();
            try
            {
                int thingType = 0;
                fixed (byte* g = game, n = name)
                    Assert.Equal(0, map(handle, g, n, &thingType));
                Assert.Equal(5303, thingType);
            }
            finally { Close(handle); }
        }
    }
}

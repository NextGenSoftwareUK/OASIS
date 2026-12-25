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

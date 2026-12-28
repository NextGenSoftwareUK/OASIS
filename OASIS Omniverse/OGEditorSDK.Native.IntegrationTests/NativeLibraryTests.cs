using OGEditorSDK.Native.TestHarness;
using Xunit;

namespace OGEditorSDK.Native.IntegrationTests
{
    public sealed class NativeLibraryTests
    {
        [Fact]
        public void PublishedLibraryServesTheCAbi() => OGEditorNativeLibrary.Exercise();
    }
}

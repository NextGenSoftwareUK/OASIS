using System;
using OGEditorSDK.Native.TestHarness;

try
{
    OGEditorNativeLibrary.Exercise();
    Console.WriteLine("PASS ogeditor_api native ABI");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine("FAIL " + ex.Message);
    return 1;
}

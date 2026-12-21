using System.Diagnostics;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace OasisDnaTrim.IntegrationTests;

/// <summary>Runs the real built tool as a process on a DNA document, over stdin and stdout.</summary>
[TestClass]
public class OasisDnaTrimIntegrationTests
{
    private static async Task<(int Code, string Out, string Err)> Run(string input)
    {
        var start = new ProcessStartInfo("dotnet", "\"" + Path.Combine(AppContext.BaseDirectory, "OasisDnaTrim.dll") + "\"")
        { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(input);
        process.StandardInput.Close();
        await process.WaitForExitAsync();
        return (process.ExitCode, await output, await error);
    }

    [TestMethod, TestCategory("Integration")]
    public async Task Unknown_sections_are_kept_and_the_output_is_stable_when_trimmed_again()
    {
        var first = await Run("{\"OASIS\":{},\"SomethingElse\":{\"keep\":true}}");
        Assert.AreEqual(0, first.Code, first.Err);
        StringAssert.Contains(first.Out, "SomethingElse");
        var second = await Run(first.Out);
        Assert.AreEqual(0, second.Code, second.Err);
        Assert.AreEqual(first.Out, second.Out);
    }

    [TestMethod, TestCategory("Integration")]
    public async Task Invalid_json_fails_and_writes_no_output()
    {
        var result = await Run("{not json");
        Assert.AreNotEqual(0, result.Code);
        Assert.AreEqual(string.Empty, result.Out);
    }
}

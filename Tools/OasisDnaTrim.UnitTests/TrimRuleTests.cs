using System.Diagnostics;
using System.Text.Json.Nodes;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;

namespace OasisDnaTrim.UnitTests;

/// <summary>The trim rules, checked through the real tool (a top-level program that reads stdin).</summary>
public sealed class TrimRuleTests
{
    private static async Task<JsonNode> Trim(string input)
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "OasisDnaTrim.dll"));
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(input);
        process.StandardInput.Close();
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0, await error);
        return JsonNode.Parse(await output)!;
    }

    [Fact]
    public async Task AFileOfDefaultsTrimsToNothing()
    {
        var result = await Trim(Newtonsoft.Json.JsonConvert.SerializeObject(new OASISDNA()));
        Assert.Empty(result.AsObject());
    }

    [Fact]
    public async Task AChangedValueSurvivesTheTrim()
    {
        var dna = new OASISDNA();
        dna.OASIS.Security = new SecuritySettings();
        dna.OASIS.Security.SecretKey = "changed-value";

        var result = await Trim(Newtonsoft.Json.JsonConvert.SerializeObject(dna));

        Assert.Equal("changed-value", (string)result["OASIS"]!["Security"]!["SecretKey"]!);
    }
}

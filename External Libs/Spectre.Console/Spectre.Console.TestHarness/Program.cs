// Exit codes: 0 passed, 1 failed.
var directory = Directory.CreateTempSubdirectory("spectre-harness-");
try
{
    Console.WriteLine("PASS  " + Spectre.Console.TestHarness.RenderToFile.Run(Path.Combine(directory.FullName, "out.txt")));
    return 0;
}
catch (Exception ex)
{
    Console.WriteLine("FAIL  " + ex.Message);
    return 1;
}
finally
{
    directory.Delete(true);
}

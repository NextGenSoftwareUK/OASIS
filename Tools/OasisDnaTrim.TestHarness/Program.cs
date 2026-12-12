using System.Diagnostics;

// Usage: OasisDnaTrim.TestHarness <path to an OASIS_DNA.json>. Runs the real tool on it. Exit: tool's code, or 2 without a file.
if (args.Length != 1 || !File.Exists(args[0])) { Console.Error.WriteLine("Pass the path of an OASIS_DNA.json."); return 2; }
var start = new ProcessStartInfo("dotnet", "\"" + Path.Combine(AppContext.BaseDirectory, "OasisDnaTrim.dll") + "\"")
{ RedirectStandardInput = true, RedirectStandardOutput = true };
using var process = Process.Start(start)!;
var output = process.StandardOutput.ReadToEndAsync();
await process.StandardInput.WriteAsync(File.ReadAllText(args[0]));
process.StandardInput.Close();
await process.WaitForExitAsync();
Console.WriteLine($"exit {process.ExitCode}, {(await output).Length} characters written");
return process.ExitCode;

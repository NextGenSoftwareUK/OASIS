using NextGenSoftware.OASIS.KeyRotation;

// Rotates an OASISDNA Security.<key set>.Rijndael256Key: see RotationOptions.Usage (--help).
using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    // Finish the record in hand, then stop; the next run resumes (rotated values are skipped).
    e.Cancel = true;
    cancellation.Cancel();
};

try
{
    return await KeyRotationCli.RunAsync(args, Console.Out, Environment.GetEnvironmentVariable, new ConsoleSecretPrompt(),
        KeyRotationCli.OpenMongoStore, cancellation.Token);
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Stopped. Run again to continue: values already under the new key are skipped.");
    return ExitCodes.Problems;
}

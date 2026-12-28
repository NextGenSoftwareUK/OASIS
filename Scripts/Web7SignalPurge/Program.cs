using System;
using NextGenSoftware.OASIS.OASISBootLoader;
using NextGenSoftware.OASIS.Web7.Core.Managers;

if (args.Length < 1 || args.Length > 2 || (args.Length == 2 && args[1] != "--apply"))
{
    Console.Error.WriteLine("Usage: Web7SignalPurge <path to OASIS_DNA.json> [--apply]   (without --apply nothing is changed)");
    return 2;
}

var boot = await OASISBootLoader.BootOASISAsync(args[0]);
if (boot.IsError)
{
    Console.Error.WriteLine($"OASIS did not start: {boot.Message}");
    return 1;
}

bool apply = args.Length == 2;
var purge = await new SymbiosisSessionManager(Guid.Empty, OASISBootLoader.OASISDNA)
    .PurgeStoredEphemeralSessionsAsync(apply, DateTime.UtcNow);

if (purge.Result != null)
    Console.WriteLine($"{(apply ? "Applied" : "Dry run")}: {purge.Result.Sessions} session(s), {purge.Result.Matched} to delete, " +
                      $"{purge.Result.Deleted} deleted, {purge.Result.Failed} failed, {purge.Result.Skipped} skipped (details unreadable).");

if (purge.IsError)
{
    Console.Error.WriteLine(purge.Message);
    return 1;
}

return 0;

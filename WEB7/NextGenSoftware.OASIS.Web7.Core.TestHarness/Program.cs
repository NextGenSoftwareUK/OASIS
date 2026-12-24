using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.OASIS.Web7.Core.Enums;
using NextGenSoftware.OASIS.Web7.Core.Managers;
using NextGenSoftware.OASIS.Web7.Core.Models;

// WEB7 end to end on a real LocalFileOASIS store in a temporary folder: two avatars, one session each, a shared space.
Console.WriteLine("WEB7 Core Test Harness");
DirectoryInfo folder = Directory.CreateTempSubdirectory("oasis-web7-harness-");
OASISDNA dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { StorageProviders = new StorageProviderSettings() } };
NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader.OASISDNA = dna;
LocalFileOASIS store = new LocalFileOASIS(storageDirectory: folder.FullName);
int failures = 0;

void Check(bool ok, string what)
{
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {what}");
    if (!ok) failures++;
}

try
{
    Check(!(await store.ActivateProviderAsync()).IsError, "local store activates");
    ProviderManager.Instance.RegisterProvider(store);
    ProviderManager.Instance.SetAndActivateCurrentStorageProvider(store);

    Guid alice = Guid.NewGuid(), bob = Guid.NewGuid();
    List<BioSignalSample> samples = new List<BioSignalSample>
    {
        new BioSignalSample { SignalType = BioSignalType.HRV, Channel = "chest", SampleRateHz = 4, Values = new List<double> { 800, 850, 790, 860, 805, 840 } }
    };

    var aliceSession = await new SymbiosisSessionManager(store, alice, dna).StartSessionAsync(true);
    Check(!aliceSession.IsError && aliceSession.Result.AvatarId == alice, "alice starts her own session");
    Check(!(await new SymbiosisSessionManager(store, alice, dna).SubmitSignalsAsync(aliceSession.Result.Id, samples)).IsError, "alice submits signals");
    Check((await new SymbiosisSessionManager(store, bob, dna).GetSessionAsync(aliceSession.Result.Id)).IsError, "bob cannot read alice's session");

    var space = await new CollectiveConsciousnessManager(store, alice, dna).CreateSpaceAsync("Harness room");
    Check(!space.IsError, "alice creates a space");
    var bobSession = await new SymbiosisSessionManager(store, bob, dna).StartSessionAsync(true, RetentionMode.SessionScoped);
    Check((await new CollectiveConsciousnessManager(store, bob, dna).GetAggregateFieldAsync(space.Result.Id)).IsError, "bob cannot read the space before joining");
    Check(!(await new CollectiveConsciousnessManager(store, bob, dna).JoinSpaceAsync(space.Result.Id, bobSession.Result.Id)).IsError, "bob joins with his own session");
    var bobView = await new CollectiveConsciousnessManager(store, bob, dna).GetAggregateFieldAsync(space.Result.Id);
    Check(!bobView.IsError && bobView.Result.ParticipantSessionIds.Count == 0 && bobView.Result.ParticipantCount == 1, "bob sees the count, not the session ids");
    Check(!(await new SymbiosisSessionManager(store, alice, dna).EndSessionAsync(aliceSession.Result.Id)).IsError, "alice ends her session");
}
finally
{
    ProviderManager.Instance.UnRegisterProvider(store);
    folder.Delete(true);
}

Console.WriteLine(failures == 0 ? "WEB7 harness passed" : $"WEB7 harness: {failures} check(s) failed");
return failures == 0 ? 0 : 1;

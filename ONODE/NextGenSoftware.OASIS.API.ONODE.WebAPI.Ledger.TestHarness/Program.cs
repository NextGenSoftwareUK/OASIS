using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

/// <summary>Runs the ledger end to end: create, read, change and delete a record, then reload it each time.</summary>
public static class Program
{
    private sealed class Note { public string Id { get; set; } public decimal Amount { get; set; } }
    private static readonly LedgerKind<Note> Notes = new("harness_notes", note => note.Id);

    public static async Task<int> Main()
    {
        await using var ledger = await LoopbackLedger.CreateAsync();
        var store = ledger.Store;
        int failures = 0;
        void Check(string what, bool passed) { Console.WriteLine((passed ? "PASS " : "FAIL ") + what); if (!passed) failures++; }
        Task<Note> Load() => store.RunAsync((s, ct) => s.GetAsync(Notes, "one", ct), default);

        await store.RunAsync((s, ct) => Task.FromResult(s.Insert(Notes, new Note { Id = "one", Amount = 0.10m })), default);
        Check("a saved record loads with an exact decimal", (await Load())?.Amount == 0.10m);
        await store.RunAsync(async (s, ct) => { var note = await s.GetAsync(Notes, "one", ct); note.Amount += 0.20m; s.Replace(Notes, note); return note; }, default);
        Check("a change is saved", (await Load())?.Amount == 0.30m);
        await store.RunAsync(async (s, ct) => { var note = await s.GetAsync(Notes, "one", ct); s.Delete(Notes, note); return note; }, default);
        Check("a deleted record is gone", await Load() == null);
        return failures == 0 ? 0 : 1;
    }
}

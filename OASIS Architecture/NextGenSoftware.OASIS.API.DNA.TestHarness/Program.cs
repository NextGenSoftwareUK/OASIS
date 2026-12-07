// Loads the shipped default OASIS DNA, saves it to a new file and reads it back.
// Exit codes: 0 passed, 1 failed.
using NextGenSoftware.OASIS.API.DNA;
using Newtonsoft.Json;

var directory = Directory.CreateTempSubdirectory("oasis-dna-harness-");
try
{
    var shipped = OASISDNAManager.LoadDNA(Path.Combine(AppContext.BaseDirectory, "Default_OASIS_DNA.json"));
    Require(!shipped.IsError && shipped.Result?.OASIS != null, "load default: " + shipped.Message);

    var copy = Path.Combine(directory.FullName, "OASIS_DNA.json");
    var written = JsonConvert.SerializeObject(shipped.Result);
    var saved = await OASISDNAManager.SaveDNAAsync(copy, shipped.Result);
    Require(!saved.IsError, "save: " + saved.Message);

    var reloaded = await OASISDNAManager.LoadDNAAsync(copy);
    Require(!reloaded.IsError, "reload: " + reloaded.Message);
    Require(JsonConvert.SerializeObject(reloaded.Result) == written, "The reloaded DNA differs from what was saved.");

    var missing = OASISDNAManager.LoadDNA(Path.Combine(directory.FullName, "absent.json"));
    Require(missing.IsError, "Loading a missing DNA file reported success.");

    Console.WriteLine("PASS  default DNA loaded, saved and reloaded unchanged; a missing file is an error");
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

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

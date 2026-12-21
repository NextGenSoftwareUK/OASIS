using System;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
namespace NextGenSoftware.OASIS.API.Providers.TONOASIS.TestHarness;

internal static class TONOASISTestFactory
{
    private static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException("Explicit native configuration required: " + name);
    public static TONOASIS Create()
    {
        var options = new TonSandboxStorageOptions(Required("TONOASIS_NODE_EXECUTABLE"),
            Required("TONOASIS_WORKER_SCRIPT"), Required("TONOASIS_COMPILED_BINDING"), Required("TONOASIS_SOURCE_DIRECTORY"),
            Guid.Parse(Required("TONOASIS_SOURCE_ID")), Required("TONOASIS_CODE_HASH"), // Writing is an explicit opt-in, for a disposable sandbox source directory.
            ReadOnly: Environment.GetEnvironmentVariable("TONOASIS_WRITABLE") != "1");
        // A disposable, still empty sandbox has to be created before the provider can verify it.
        if (!options.ReadOnly && System.IO.Directory.GetFileSystemEntries(options.SourceDirectory).Length == 0)
            new TonSandboxStorageBackend(options).CreateSourceAsync().GetAwaiter().GetResult();
        return new TONOASIS(options, () => PersistedPrivateKeyValueBackend.ResolveEnvironmentKey("TONOASIS_STORAGE_ENCRYPTION_KEY"));
    }
}

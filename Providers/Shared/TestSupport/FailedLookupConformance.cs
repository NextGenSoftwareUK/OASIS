#nullable disable
using System;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.TestSupport;

/// <summary>A store that cannot be reached has not looked, so a username or email lookup on it must answer with an
/// error and never "not found": sign-up takes "not found" to mean the name is free.</summary>
public static class FailedLookupConformance
{
    /// <summary>Runs the lookups with web requests sent to a port nothing listens on, so a store with a fixed public
    /// address fails here without contacting its service.</summary>
    public static async Task AssertNeverNotFoundAsync(Func<IOASISStorageProvider> unreachableStore)
    {
        var proxy = HttpClient.DefaultProxy;
        HttpClient.DefaultProxy = new WebProxy("http://127.0.0.1:1");
        try
        {
            var store = unreachableStore();
            var name = "nobody-" + Guid.NewGuid().ToString("N");
            var email = name + "@example.invalid";

            // Connecting fails for most; the lookup is asked either way.
            try { await store.ActivateProviderAsync(); } catch (Exception) { }

            await Check("username", () => store.LoadAvatarByUsernameAsync(name));
            await Check("email", () => store.LoadAvatarByEmailAsync(email));
            await Check("username (sync)", () => Task.Run(() => store.LoadAvatarByUsername(name)));
            await Check("email (sync)", () => Task.Run(() => store.LoadAvatarByEmail(email)));
        }
        finally { HttpClient.DefaultProxy = proxy; }
    }

    private static async Task Check(string lookup, Func<Task<OASISResult<IAvatar>>> ask)
    {
        OASISResult<IAvatar> answer;
        try { answer = await ask(); }
        catch (Exception) { return; } // Throwing is an error, which is all that is required.

        // Plain exceptions, so MSTest and xunit projects can both use this.
        if (answer == null || !answer.IsError)
            throw new InvalidOperationException(lookup + " on an unreachable store answered without an error: " + answer?.Message);
        if (answer.ErrorCode == OASISResultErrorCodes.RecordNotFound)
            throw new InvalidOperationException(lookup + " on an unreachable store said the account does not exist: " + answer.Message);
    }
}

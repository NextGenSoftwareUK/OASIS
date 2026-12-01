using System;
using System.Collections.Generic;
using System.Linq;

namespace NextGenSoftware.OASIS.API.DNA
{
    /// <summary>How this node reaches a provider. See Docs/Devs/ONODE_HOST_PROFILES_AND_PROVIDER_HOSTING.md.</summary>
    [Newtonsoft.Json.JsonConverter(typeof(Newtonsoft.Json.Converters.StringEnumConverter))]
    // Provider sections are also read with System.Text.Json, which needs to be told the file holds the name.
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter))]
    public enum ProviderConnectionMode
    {
        /// <summary>A hosted service, addressed by ConnectionString. The default.</summary>
        External = 0,
        /// <summary>A service on the same machine or private network, addressed by LocalAddress.</summary>
        Local = 1,
        /// <summary>A helper process the node starts itself; needs a host that can run it.</summary>
        Sidecar = 2,
        /// <summary>Not used on this node.</summary>
        Disabled = 3
    }

    /// <summary>The machine this ONODE runs on.</summary>
    public class HostProfileSettings
    {
        /// <summary>Label only, for example Railway, Holo or RaspberryPi.</summary>
        public string Name { get; set; } = "";
        /// <summary>Whether the host can run local helper processes.</summary>
        public bool CanRunSidecars { get; set; } = true;
        /// <summary>Providers whose helper process may run here. Empty allows all.</summary>
        public List<string> AllowedSidecars { get; set; } = new List<string>();
        /// <summary>Memory the node should stay within, in MB. 0 means no stated limit. Informational.</summary>
        public int MaxMemoryMB { get; set; } = 0;
        /// <summary>x64 or arm64. Informational.</summary>
        public string Architecture { get; set; } = "x64";
        /// <summary>Lets the host go quiet when nobody is using it, so a platform such as Railway can put it to sleep.</summary>
        public IdleSleepSettings IdleSleep { get; set; } = new IdleSleepSettings();
    }

    /// <summary>See Docs/Devs/ONODE_HOST_PROFILES_AND_PROVIDER_HOSTING.md.</summary>
    public class IdleSleepSettings
    {
        /// <summary>
        /// Off by default. When on, background workers pause and database connections close after IdleMinutes without a
        /// request; the next request wakes them. Leave off where billing expiry, schedules or replication must run on time.
        /// </summary>
        public bool Enabled { get; set; } = false;
        /// <summary>Minutes without a request before going quiet. Values below 1 are treated as 1.</summary>
        public int IdleMinutes { get; set; } = 5;
    }

    public class ONODEHostingSettings
    {
        public HostProfileSettings HostProfile { get; set; } = new HostProfileSettings();
    }

    /// <summary>Which of the configured providers this host really has. A stated configuration rule, not a fallback.</summary>
    public static class ProviderHosting
    {
        private static object Section(OASISDNA dna, string provider)
        {
            var storage = dna?.OASIS?.StorageProviders;
            return storage?.GetType().GetProperty(provider)?.GetValue(storage);
        }

        public static ProviderConnectionMode ModeOf(OASISDNA dna, string provider)
            => Section(dna, provider) is IHostedProviderSettings settings ? settings.ConnectionMode : ProviderConnectionMode.External;

        /// <summary>The configured LocalAddress when the provider is in Local mode, otherwise null.</summary>
        public static string LocalAddressOf(OASISDNA dna, string provider)
        {
            if (Section(dna, provider) is not IHostedProviderSettings settings || settings.ConnectionMode != ProviderConnectionMode.Local)
                return null;
            if (string.IsNullOrWhiteSpace(settings.LocalAddress))
                throw new InvalidOperationException($"{provider} has ConnectionMode Local but no LocalAddress.");
            return settings.LocalAddress;
        }

        public static bool CanHost(OASISDNA dna, string provider, out string reason)
        {
            reason = null;
            var mode = ModeOf(dna, provider);
            var host = dna?.OASIS?.ONODE?.HostProfile ?? new HostProfileSettings();
            if (mode == ProviderConnectionMode.Disabled)
                reason = "its ConnectionMode is Disabled";
            else if (mode == ProviderConnectionMode.Sidecar && !host.CanRunSidecars)
                reason = "it needs a sidecar and this host cannot run sidecars";
            else if (mode == ProviderConnectionMode.Sidecar && host.AllowedSidecars?.Count > 0
                && !host.AllowedSidecars.Contains(provider, StringComparer.Ordinal))
                reason = "its sidecar is not in HostProfile.AllowedSidecars";
            return reason == null;
        }
    }

    /// <summary>Provider settings that carry a connection mode.</summary>
    public interface IHostedProviderSettings
    {
        ProviderConnectionMode ConnectionMode { get; set; }
        string LocalAddress { get; set; }
    }
}

namespace NextGenSoftware.OASIS.API.DNA
{
    public class SolidOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>Explicitly enroll bounded canonical resource-key membership.</summary>
        public bool EnableCqlRecordKeySets { get; set; }
        /// <summary>When true the Solid provider keeps earlier versions of a saved holon instead of overwriting it.</summary>
        public bool IsVersionControlEnabled { get; set; }
        /// <summary>Root URL of the Solid pod the provider stores data in.</summary>
        public string PodRoot { get; set; }
        /// <summary>Comma-separated Pod containers, relative to the Pod root, that native data import may read (never under oasis/).</summary>
        public string NativeImportContainers { get; set; }
        // Explicit selection; never infer anonymous access from missing credentials.
        public string AuthenticationMode { get; set; } = "DpopClientCredentials";
        /// <summary>OAuth token endpoint of the Solid identity provider.</summary>
        public string TokenEndpoint { get; set; }
        /// <summary>OAuth client id registered with the Solid identity provider.</summary>
        public string ClientId { get; set; }
        /// <summary>Name of the environment variable holding the storage key. The key itself is never in the DNA.</summary>
        public string StorageKeyEnvironmentVariable { get; set; } = "OASIS_SOLID_STORAGE_KEY";
        /// <summary>Name of the environment variable holding the OAuth client secret. The secret itself is never in the DNA.</summary>
        public string ClientSecretEnvironmentVariable { get; set; } = "OASIS_SOLID_CLIENT_SECRET";
        /// <summary>Name of the environment variable holding a bearer token. The token itself is never in the DNA.</summary>
        public string BearerTokenEnvironmentVariable { get; set; } = "OASIS_SOLID_BEARER_TOKEN";
    }
}

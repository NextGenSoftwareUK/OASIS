namespace NextGenSoftware.OASIS.API.DNA;

/// <summary>Configuration for an existing general-purpose S3 bucket. No implicit provisioning.</summary>
public class AWSS3OASISSettings : ProviderSettingsBase
{
    /// <summary>AWSS3 region the provider uses.</summary>
    public string Region { get; set; }
    /// <summary>Name of the AWSS3 bucket the provider stores objects in.</summary>
    public string BucketName { get; set; }
    /// <summary>Prefix added to every object key the AWSS3 provider writes, so several environments can share one bucket.</summary>
    public string KeyPrefix { get; set; } = "oasis/";
    /// <summary>Access key id the AWSS3 provider authenticates with. Secret: set per environment; never commit a real value.</summary>
    public string AccessKey { get; set; }
    /// <summary>Secret key (or secret access key) the AWSS3 provider authenticates with. Secret: set per environment; never commit a real value.</summary>
    public string SecretKey { get; set; }
    /// <summary>Temporary session token used with the access key for AWSS3. Secret: set per environment; never commit a real value.</summary>
    public string SessionToken { get; set; }
    /// <summary>When true the AWSS3 provider uses the default credential chain of the host (environment, profile or instance role) instead of the keys in this section.</summary>
    public bool UseDefaultCredentials { get; set; }
    /// <summary>Name of the environment variable that holds the key used to encrypt data stored through the AWSS3 provider. The key itself is never in the DNA.</summary>
    public string StorageEncryptionKeyEnvironmentVariable { get; set; } = "OASIS_AWS_S3_STORAGE_ENCRYPTION_KEY";
    /// <summary>When true the AWSS3 provider keeps earlier versions of a saved holon instead of overwriting it.</summary>
    public bool IsVersionControlEnabled { get; set; }
    /// <summary>Explicit anonymous read-only object metadata profile, separate from owned-record storage.</summary>
    public bool PublicObjectMetadataOnly { get; set; }
    /// <summary>Object metadata keys that are public.</summary>
    public string[] PublicObjectMetadataKeys { get; set; } = System.Array.Empty<string>();
    /// <summary>Avatar id that owns objects whose metadata is public.</summary>
    public System.Guid PublicObjectMetadataOwner { get; set; }
}

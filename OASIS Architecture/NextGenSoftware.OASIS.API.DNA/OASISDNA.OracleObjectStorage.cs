namespace NextGenSoftware.OASIS.API.DNA;

/// <summary>Non-secret OCI configuration. SDK profile and encryption key are persisted separately.</summary>
public class OracleObjectStorageOASISSettings : ProviderSettingsBase
{
    /// <summary>Path of the OCI configuration file.</summary>
    public string ConfigFilePath {get;set;}
    /// <summary>Profile name used from the OCI configuration file.</summary>
    public string ProfileName {get;set;}="DEFAULT";
    /// <summary>OCI region id (for example uk-london-1).</summary>
    public string RegionId {get;set;}
    /// <summary>Object Storage namespace of the tenancy.</summary>
    public string NamespaceName {get;set;}
    /// <summary>Name of the OracleObjectStorage bucket the provider stores objects in.</summary>
    public string BucketName {get;set;}
    /// <summary>Prefix added to every object key the OracleObjectStorage provider writes, so several environments can share one bucket.</summary>
    public string KeyPrefix {get;set;}="oasis/";
    /// <summary>Name of the environment variable that holds the key used to encrypt data stored through the OracleObjectStorage provider. The key itself is never in the DNA.</summary>
    public string StorageEncryptionKeyEnvironmentVariable {get;set;}="OASIS_ORACLE_OBJECT_STORAGE_ENCRYPTION_KEY";
    /// <summary>When true the OracleObjectStorage provider keeps earlier versions of a saved holon instead of overwriting it.</summary>
    public bool IsVersionControlEnabled {get;set;}
}

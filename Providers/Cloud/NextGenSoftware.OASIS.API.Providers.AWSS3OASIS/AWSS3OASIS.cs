using Amazon.S3;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.Providers.Shared.S3;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.AWSS3OASIS;

/// <summary>Private OASIS records over an existing general-purpose AWS S3 bucket.
/// SDK transport is shared; canonical record/query/history/encryption handling is not duplicated.</summary>
public sealed partial class AWSS3OASIS : S3StorageProviderBase
{
    protected override bool SupportsPublicAwsNativeObjects => true;

    public AWSS3OASIS(IAmazonS3 client, string bucketName, Func<byte[]> storageKeyResolver,
        string keyPrefix = "oasis/", bool ownsClient = false)
        : base(client, bucketName, storageKeyResolver, keyPrefix, ownsClient)
    {
        ProviderName = "AWSS3OASIS";
        ProviderDescription = "AWS S3 storage with encrypted OASIS records and opaque keyed indexes";
        ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.AWSS3OASIS);
        ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageAndNetwork);
        ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Storage));
        ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Cloud));
    }
}

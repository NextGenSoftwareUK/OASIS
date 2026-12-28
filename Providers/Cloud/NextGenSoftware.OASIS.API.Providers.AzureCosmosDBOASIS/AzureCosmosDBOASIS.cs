using Microsoft.Azure.Cosmos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Linq;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Providers.AzureCosmosDBOASIS.Infrastructure;
using NextGenSoftware.OASIS.API.Providers.AzureCosmosDBOASIS.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.AzureCosmosDBOASIS
{
    public partial class AzureCosmosDBOASIS : OASISStorageProviderBase, NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore, IOASISStorageProvider, IOASISNETProvider
    {
        private readonly Uri serviceEndpoint;
        private readonly string authKey;
        private readonly string databaseName;
        private readonly List<string> collectionNames;
        private readonly CosmosResourceInitializationMode resourceInitializationMode;
        private CosmosDbClientFactory dbClientFactory;
        private readonly System.Threading.SemaphoreSlim lifecycleGate=new(1,1);
        private IAvatarRepository avatarRepository;
        private IAvatarDetailRepository avatarDetailRepository;
        private IHolonRepository holonRepository;
        /// <summary>Begin retaining numbered versions. Existing item histories remain retained even when disabled later.</summary>
        public bool IsVersionControlEnabled { get; set; }

        public AzureCosmosDBOASIS(Uri serviceEndpoint, string authKey, string databaseName, List<string> collectionNames)
            : this(serviceEndpoint, authKey, databaseName, collectionNames, CosmosResourceInitializationMode.ProvisionMissingResources) { }

        public AzureCosmosDBOASIS(Uri serviceEndpoint, string authKey, string databaseName, List<string> collectionNames,
            CosmosResourceInitializationMode resourceInitializationMode)
        {
            if (!Enum.IsDefined(typeof(CosmosResourceInitializationMode), resourceInitializationMode))
                throw new ArgumentOutOfRangeException(nameof(resourceInitializationMode));
            this.ProviderName = "AzureCosmosDBOASIS";
            this.ProviderDescription = "Microsoft Azure Cosmos DB Provider";
            this.ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.AzureCosmosDBOASIS);
            this.ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageAndNetwork);
            this.ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Storage));
            this.ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Cloud));
            this.serviceEndpoint = serviceEndpoint;
            this.authKey = authKey;
            this.databaseName = databaseName;
            this.collectionNames = collectionNames?.ToList();
            this.resourceInitializationMode = resourceInitializationMode;
        }

    }
}

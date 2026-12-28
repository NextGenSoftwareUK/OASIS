using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Interfaces;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Context;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using System.Linq;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS
{
    public partial class SQLLiteDBOASIS : OASISStorageProviderBase, NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore, IOASISStorageProvider, IOASISDBStorageProvider, IOASISLocalStorageProvider, IOASISNETProvider, IOASISSuperStar, IDisposable,
        NextGenSoftware.OASIS.API.Core.Helpers.IOASISAvatarNameStore
    {
        public OASISResult<bool> IsAvatarNameTaken(string claim) => ((AvatarRepository)_avatarRepository).IsAvatarNameTaken(claim);

        // A context serves one operation at a time, and requests and background workers call this provider
        // concurrently, so every operation gets its own context and repository. Nothing here is shared.
        private Func<DataContext> _contextFactory;
        private Func<IHolonRepository> _holonRepositoryFactory;

        private IAvatarDetailRepository _avatarDetailRepository => new AvatarDetailRepository(NewContext());
        private IAvatarRepository _avatarRepository => new AvatarRepository(NewContext(), () => OASISDNA?.OASIS?.Security?.UniqueAvatarNames == true);
        private IHolonRepository _holonRepository => _holonRepositoryFactory();

        private DataContext NewContext() => _contextFactory();

        private string StoreConnectionString
        {
            get { using var context = NewContext(); return context.Database.GetConnectionString(); }
        }

        public SQLLiteDBOASIS(string connectionString)
        {
            this.ProviderName = "SQLLiteDBOASIS";
            this.ProviderDescription = "SQLLiteDBOASIS Provider";
            this.ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.SQLLiteDBOASIS);
            this.ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageLocalAndNetwork);

            _ownConnectionString = connectionString;
            _contextFactory = () => new DataContext(connectionString);
            _holonRepositoryFactory = () => new HolonRepository(NewContext(),()=>IsVersionControlEnabled);
        }

        public void Dispose()
        {
            IsProviderActivated = false;
            GC.SuppressFinalize(this);
        }
    }
}

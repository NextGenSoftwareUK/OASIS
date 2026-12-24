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
    public partial class SQLLiteDBOASIS : OASISStorageProviderBase, IOASISStorageProvider, IOASISDBStorageProvider, IOASISLocalStorageProvider, IOASISNETProvider, IOASISSuperStar, IDisposable
    {
        private readonly DataContext _appDataContext;

        // A DbContext serves one operation at a time and the API calls a provider concurrently, so every use of a
        // repository gets its own context. _appDataContext is for activation and schema work only.
        private IAvatarDetailRepository _avatarDetailRepository => new AvatarDetailRepository(NewContext());
        private IAvatarRepository _avatarRepository => new AvatarRepository(NewContext());
        private IHolonRepository _holonRepository => new HolonRepository(NewContext(), () => IsVersionControlEnabled);

        private DataContext NewContext() => new DataContext(_ownConnectionString);

        public SQLLiteDBOASIS(string connectionString)
        {
            this.ProviderName = "SQLLiteDBOASIS";
            this.ProviderDescription = "SQLLiteDBOASIS Provider";
            this.ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.SQLLiteDBOASIS);
            this.ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageLocalAndNetwork);

            _ownConnectionString = connectionString;
            _appDataContext = new DataContext(connectionString);
        }

        public void Dispose()
        {
            IsProviderActivated = false;
            _appDataContext.Dispose();
            GC.SuppressFinalize(this);
        }
    }
}

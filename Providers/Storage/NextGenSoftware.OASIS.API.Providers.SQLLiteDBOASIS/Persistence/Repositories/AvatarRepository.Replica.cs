using System.Linq;
using Microsoft.EntityFrameworkCore;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories
{
    public partial class AvatarRepository
    {
        /// <summary>Stages another store's record exactly as given. It is that store's committed revision, so it is not
        /// required to follow the one held here.</summary>
        internal void StageAvatarReplica(IAvatar avatar) => AddOrUpdateAvatar(CreateAvatarModel(avatar), replica: true);
    }
}

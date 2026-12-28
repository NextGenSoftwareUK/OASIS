using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

public partial class SQLLiteDBOASIS : IOASISBatchHolonReader
{
    public Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByIdsAsync(IReadOnlyCollection<Guid> ids)
        => ReadHolonBatchAsync(repository => repository.LoadHolonsByIdsAsync(ids));

    public Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentsAsync(IReadOnlyCollection<Guid> parentIds, HolonType type)
        => ReadHolonBatchAsync(repository => repository.LoadHolonsForParentsAsync(parentIds, type));

    private Task<OASISResult<IEnumerable<IHolon>>> ReadHolonBatchAsync(Func<HolonRepository, Task<OASISResult<IEnumerable<IHolon>>>> read)
        => IsProviderActivated && _holonRepository is HolonRepository repository
            ? read(repository)
            : Task.FromResult(new OASISResult<IEnumerable<IHolon>> { IsError = true, ErrorCount = 1, Message = "Activate SQLite first." });
}

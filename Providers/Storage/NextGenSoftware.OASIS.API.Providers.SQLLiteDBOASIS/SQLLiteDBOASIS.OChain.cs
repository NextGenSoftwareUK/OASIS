using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons.OChain;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

public partial class SQLLiteDBOASIS : IOChainWindowStorageProvider, IOChainHolonStorageProvider, IOChainRepairStorageProvider
{
    public Task<OASISResult<IReadOnlyList<string>>> ListOChainStampsAsync(string window, CancellationToken cancellationToken = default)
        => ReadOChainAsync(repository => repository.ListOChainStampsAsync(window, cancellationToken));

    public Task<OASISResult<IReadOnlyList<IHolon>>> LoadOChainChildrenAsync(IReadOnlyCollection<Guid> parents, int maximum, CancellationToken cancellationToken = default)
        => ReadOChainAsync(repository => repository.LoadOChainChildrenAsync(parents, maximum, cancellationToken));

    public Task<OASISResult<IReadOnlyList<IHolon>>> ReadOChainVersionsAsync(IHolon current, int minimumVersion, int maximumPayloadBytes, CancellationToken cancellationToken = default)
        => ReadOChainAsync(repository => repository.ReadOChainVersionsAsync(current, minimumVersion, maximumPayloadBytes, cancellationToken));

    private async Task<OASISResult<IReadOnlyList<T>>> ReadOChainAsync<T>(Func<HolonRepository, Task<IReadOnlyList<T>>> read)
    {
        try
        {
            if (!IsProviderActivated || _holonRepository is not HolonRepository repository) throw new InvalidOperationException("Activate SQLite first.");
            return new OASISResult<IReadOnlyList<T>>(await read(repository).ConfigureAwait(false)) { IsLoaded = true };
        }
        catch (Exception error) when (error is not OperationCanceledException)
        { return new OASISResult<IReadOnlyList<T>> { IsError = true, ErrorCount = 1, ErrorCode = (error as OChainException)?.Code, Message = error.Message, Exception = error }; }
    }
}

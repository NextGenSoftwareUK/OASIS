using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

public partial class SQLLiteDBOASIS : IOChainWindowStorageProvider
{
    public async Task<OASISResult<IReadOnlyList<string>>> ListOChainStampsAsync(string window, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!IsProviderActivated || _holonRepository is not HolonRepository repository) throw new InvalidOperationException("Activate SQLite first.");
            return new OASISResult<IReadOnlyList<string>>(await repository.ListOChainStampsAsync(window, cancellationToken).ConfigureAwait(false)) { IsLoaded = true };
        }
        catch (Exception error) when (error is not OperationCanceledException)
        { return new OASISResult<IReadOnlyList<string>> { IsError = true, ErrorCount = 1, Message = error.Message, Exception = error }; }
    }
}

using System;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS : IStorageServerClockProvider
{
    /// <summary>The primary's clock (<c>hello.localTime</c>).</summary>
    public async Task<OASISResult<DateTime>> GetServerUtcNowAsync(CancellationToken cancellationToken = default)
    {
        var result = new OASISResult<DateTime>();
        try
        {
            if (!IsProviderActivated)
            {
                var active = await ActivateProviderAsync().ConfigureAwait(false);
                if (active.IsError) return OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<bool, DateTime>(active);
            }
            var hello = await Database.MongoDB.RunCommandAsync<BsonDocument>(new BsonDocument("hello", 1),
                ReadPreference.Primary, cancellationToken).ConfigureAwait(false);
            result.Result = hello["localTime"].ToUniversalTime();
            result.IsLoaded = true;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception cause)
        {
            result.IsError = true;
            result.Exception = cause;
            result.Message = "Mongo server time could not be read.";
        }
        return result;
    }
}

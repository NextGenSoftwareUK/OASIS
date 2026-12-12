using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS : ICosmicUniqueKeyStorageProvider
{
    public Task<OASISResult<Guid>> FindUniqueKeyHolderAsync(string scope, string value, CancellationToken cancellationToken = default)
        =>ReadUniqueKeyAsync(scope,value,cancellationToken);

    private async Task<OASISResult<Guid>> ReadUniqueKeyAsync(string scope,string value,CancellationToken cancellationToken,NeoHeldTransactionCommands owner=null)
    {
        try
        {
            var key = new CosmicUniqueKeyClaim(Guid.NewGuid(), scope, value).NativeKey;
            cancellationToken.ThrowIfCancellationRequested();
            if(owner!=null&&(!IsQuerySourceActivated||!ReferenceEquals(_driver,owner.Driver)))
                return new(){IsError=true,ErrorCode="COSMIC_TRANSACTION_SOURCE_CHANGED",Message="The captured Neo4j driver changed."};
            await using var session=owner==null?_driver.AsyncSession():null;
            const string query="MATCH (k:CosmicUniqueKey {KeyId:$key}) RETURN k.HolonId AS holder LIMIT 2";
            var cursor=owner==null?await session.RunAsync(query,new{key}).ConfigureAwait(false)
                :await owner.Transaction.RunAsync(query,new{key}).ConfigureAwait(false);
            var rows=await cursor.ToListAsync().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if(rows.Count>1)throw new System.IO.InvalidDataException("A native unique key has multiple holders.");
            return new OASISResult<Guid>(rows.Count == 0 ? Guid.Empty : Guid.Parse(rows[0]["holder"].As<string>())) { IsLoaded = true };
        }
        catch (Exception cause)
        {
            return new OASISResult<Guid> { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_UNIQUE_KEY_LOOKUP_FAILED", Message = "The Neo4j unique key could not be read.", Exception = cause };
        }
    }
}

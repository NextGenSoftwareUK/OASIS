using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Compression;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Founders;

/// <summary>Founder records as system holons: only this manager path can write them.</summary>
public sealed class HolonFounderRecords : IFounderRecords
{
    private const string RecordKey = "founderRecord";
    private readonly Func<OASISDNA> dna;
    private readonly Func<HolonManager> holons;

    public HolonFounderRecords(Func<OASISDNA> dna, Func<HolonManager> holons) => (this.dna, this.holons) = (dna, holons);

    public async Task<OASISResult<TResult>> UpdateAsync<TRecord, TResult>(string kind, string key,
        Func<TRecord, (TRecord Save, OASISResult<TResult> Answer)> decide) where TRecord : class
    {
        var oasis = dna()?.OASIS;
        Guid system = await Subscription.SystemAccountId.ResolveAsync(dna());
        if (system == Guid.Empty)
            return new OASISResult<TResult> { IsError = true, Message = "Founder records are temporarily unavailable. Please try again later." };

        Guid id = SystemRecordIds.Derive(oasis.Security?.RecordIdKey, kind, key);
        return await holons().UpdateSystemRecordAsync<TResult>(id, system, stored =>
        {
            if (stored != null && stored.CreatedByAvatarId != system)
                return new OASISResult<SystemRecordDecision<TResult>> { IsError = true, Message = "The stored record was not created by the system account." };

            object json = null;
            stored?.MetaData?.TryGetValue(RecordKey, out json);
            var (save, answer) = decide(json == null ? null : JsonSerializer.Deserialize<TRecord>(json.ToString()));
            if (answer.IsError)
                return new OASISResult<SystemRecordDecision<TResult>> { IsError = true, ErrorCode = answer.ErrorCode, Message = answer.Message };
            if (save == null)
                return new OASISResult<SystemRecordDecision<TResult>>(SystemRecordDecision<TResult>.Keep(answer.Result));

            var next = new Holon
            {
                Id = id,
                Name = kind,
                CreatedByAvatarId = system,
                CreatedDate = stored?.CreatedDate ?? DateTime.UtcNow,
                ModifiedDate = DateTime.UtcNow,
                Version = stored?.Version ?? 0,
                IsPublic = false,
                MetaData = stored?.MetaData != null ? new Dictionary<string, object>(stored.MetaData) : new Dictionary<string, object>()
            };
            next.MetaData["oasisEntityType"] = kind;
            next.MetaData[RecordKey] = JsonSerializer.Serialize(save);
            return new OASISResult<SystemRecordDecision<TResult>>(SystemRecordDecision<TResult>.Write(next, answer.Result));
        });
    }
}

/// <summary>Asks the Digital Asset Standard RPC in the Solana settings who owns an NFT, compressed or not.</summary>
public sealed class DasNftOwners : INftOwners
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly Func<OASISDNA> dna;

    public DasNftOwners(Func<OASISDNA> dna) => this.dna = dna;

    public async Task<string> OwnerOfAsync(string mintAddress)
    {
        string url = dna()?.OASIS?.StorageProviders?.SolanaOASIS?.DasRpcUrl;
        if (string.IsNullOrWhiteSpace(url))
            throw new InvalidOperationException("SolanaOASIS.DasRpcUrl is not set.");

        DasAsset asset = await new DasClient(Http, url).GetAssetAsync(mintAddress);
        return asset.Burnt ? null : asset.Owner;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using Nethereum.Contracts;
using Nethereum.Web3;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

public sealed class Web3CoreSandboxQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation
{
    private const string Origin = "http://web3core-owned:8545/";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private readonly Web3 client = new(Origin);
    private readonly Function lookup;
    private readonly string address;
    private readonly string bytecodeSha256;
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid probe;

    public Web3CoreSandboxQuerySource(string contract, string deployedCodeSha256, IReadOnlyList<Guid> catalogue)
    {
        if (contract is not { Length: 42 } || !contract.StartsWith("0x", StringComparison.Ordinal) ||
            contract[2..].Any(c => !char.IsAsciiHexDigitLower(c)) ||
            deployedCodeSha256 is not { Length: 64 } || deployedCodeSha256.Any(c => !char.IsAsciiHexDigitLower(c)) ||
            catalogue is not { Count: 3 } || catalogue.Any(id => id == Guid.Empty) ||
            catalogue.Distinct().Count() != catalogue.Count)
            throw new ArgumentException("The owned Web3Core reader requires an exact deployed contract and three Holons.");

        address = contract;
        bytecodeSha256 = deployedCodeSha256;
        probe = catalogue[0];
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Read-only exact teaching Holons from the deployed Web3Core storage contract.";
        ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Storage);
        lookup = client.Eth.GetContract(Web3CoreOASISBaseProviderHelper.Abi, address)
            .GetFunction(Web3CoreOASISHelper.GetHolonByIdFuncName);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, 3, catalogue.ToHashSet());
    }

    private async Task<string> ReadAsync(Guid id, CancellationToken cancellationToken)
    {
        var entityId = new BigInteger(Convert.FromHexString(id.ToString("N")), isUnsigned: true, isBigEndian: true);
        var response = await lookup.CallDeserializingToObjectAsync<EntityOASISOutput>(entityId).WaitAsync(cancellationToken);
        var entity = response.Entity;
        if (entity.EntityId != entityId || entity.ExternalId.Length != 32 ||
            !entity.ExternalId.AsSpan(0, 16).SequenceEqual(Convert.FromHexString(id.ToString("N"))) ||
            entity.ExternalId.AsSpan(16).ContainsAnyExcept((byte)0) ||
            entity.Info is not { Length: > 0 and <= 65536 })
            throw new InvalidDataException("The owned Web3Core contract returned an invalid teaching record.");
        return StrictUtf8.GetString(entity.Info);
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.Web3CoreOASIS;
    public CosmicQueryCapabilities QueryCapabilities => BoundedIdentityCqlCompiler.Capabilities;
    public bool IsQuerySourceActivated => IsProviderActivated;
    public bool AdmitsPublicIdentityLookup<T>(CosmicQuery<T> plan) where T : IHolon =>
        query.AdmitsPublicIdentityLookup(plan);

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
        try
        {
            var chain = await client.Eth.ChainId.SendRequestAsync().WaitAsync(cancellationToken);
            var code = await client.Eth.GetCode.SendRequestAsync(address).WaitAsync(cancellationToken);
            if (chain.Value != 1337 || code is not { Length: > 2 and <= 160002 } ||
                !code.StartsWith("0x", StringComparison.Ordinal) ||
                Convert.ToHexStringLower(SHA256.HashData(Convert.FromHexString(code.AsSpan(2)))) != bytecodeSha256)
                throw new InvalidDataException("The Web3Core native authority differs from the configured owned deployment.");
        }
        catch (Exception error)
        {
            return new(false) { IsError = true, Exception = error,
                ErrorCode = cancellationToken.IsCancellationRequested ? "CQL_QUERY_CANCELLED" : "CQL_SOURCE_UNAVAILABLE" };
        }
        var result = await query.VerifyProbeAsync(probe, cancellationToken);
        IsProviderActivated = !result.IsError && result.Result;
        return result;
    }

    public override OASISResult<bool> ActivateProvider() => ActivateProviderAsync().GetAwaiter().GetResult();
    public override Task<OASISResult<bool>> ActivateProviderAsync() => ActivateQuerySourceAsync(default);

    public override OASISResult<bool> DeActivateProvider()
    {
        IsProviderActivated = false;
        return new(true);
    }

    public override Task<OASISResult<bool>> DeActivateProviderAsync() => Task.FromResult(DeActivateProvider());

    public Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan,
        int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon =>
        query.ExecuteAsync(plan, maximumResults, IsProviderActivated, false, cancellationToken);

}

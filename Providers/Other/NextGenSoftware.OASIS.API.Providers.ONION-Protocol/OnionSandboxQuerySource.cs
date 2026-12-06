using System;
using System.Collections.Generic;
using System.Linq;

using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.ONION_Protocol;

public sealed class OnionSandboxQuerySource : OASISProvider, ICosmicQueryStorageProvider,
    ICosmicReadOnlyQueryActivation, IDisposable
{
    private readonly IKeyValueBackend backend;
    private readonly BoundedPublicKeyValueQuery query;
    private readonly Guid probe;

    public OnionSandboxQuerySource(string onionUrl, string readerToken, byte[] key, IReadOnlyList<Guid> catalogue)
    {
        if (readerToken is not { Length: 64 } || readerToken.Any(c => !char.IsAsciiHexDigitLower(c)) ||
            catalogue is not { Count: 3 } || catalogue.Any(id => id == Guid.Empty) ||
            catalogue.Distinct().Count() != catalogue.Count)
            throw new ArgumentException("The isolated Tor onion reader requires a restricted token and three exact Holon IDs.");

        probe = catalogue[0];
        ProviderType = new EnumValue<ProviderType>(QueryProviderType);
        ProviderName = QueryProviderType.ToString();
        ProviderDescription = "Read-only exact teaching Holons from the native Tor onion service.";
        ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Storage);
        if (!Uri.TryCreate(onionUrl, UriKind.Absolute, out var origin) || origin.Scheme != "http" ||
            !origin.IsDefaultPort || origin.AbsolutePath != "/" || !string.IsNullOrEmpty(origin.Query) ||
            !string.IsNullOrEmpty(origin.Fragment) || !string.IsNullOrEmpty(origin.UserInfo) ||
            origin.Host.Length != 62 || !origin.Host.EndsWith(".onion", StringComparison.Ordinal) ||
            origin.Host[..56].Any(c => c is not (>= 'a' and <= 'z') and not (>= '2' and <= '7')))
            throw new ArgumentException("The Tor teaching service requires an exact version 3 onion origin.", nameof(onionUrl));
        backend = OnionOASIS.CreateBackend(onionUrl, readerToken, key, "onion-owned", 19050);
        query = new BoundedPublicKeyValueQuery(QueryProviderType, ReadAsync, 3, catalogue.ToHashSet());
    }

    private async Task<string> ReadAsync(Guid id, CancellationToken cancellationToken)
    {
        return (await backend.GetAsync($"oasis-teaching/{id:D}", cancellationToken))!;
    }

    public ProviderType QueryProviderType => Core.Enums.ProviderType.OnionOASIS;
    public CosmicQueryCapabilities QueryCapabilities => BoundedIdentityCqlCompiler.Capabilities;
    public bool IsQuerySourceActivated => IsProviderActivated;
    public bool AdmitsPublicIdentityLookup<T>(CosmicQuery<T> plan) where T : IHolon =>
        query.AdmitsPublicIdentityLookup(plan);

    public async Task<OASISResult<bool>> ActivateQuerySourceAsync(CancellationToken cancellationToken)
    {
        IsProviderActivated = false;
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

    public void Dispose()
    {
        IsProviderActivated = false;
        (backend as IDisposable)?.Dispose();
    }

}

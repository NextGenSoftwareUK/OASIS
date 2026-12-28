using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

/// <summary>
/// Controlled in-memory holon storage with revision-checked writes: every read decodes a new copy, and a write commits
/// only while the stored revision is the one the writer read. Shared by several providers to stand for several instances.
/// </summary>
internal sealed class ConditionalHolonStore
{
    private readonly object _sync = new();
    private readonly Dictionary<Guid, (string Json, Guid Revision)> _rows = new();
    private TaskCompletionSource? _barrier;
    private int _awaited;

    public int Conflicts { get; private set; }

    /// <summary>Holds the next <paramref name="readers"/> reads until all have arrived, so they all decide on the same version.</summary>
    public void RaceTheNextReads(int readers)
    {
        _awaited = readers;
        _barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>Puts a record straight into storage, as one a caller saved earlier.</summary>
    public void Put(IHolon holon) => Overwrite(holon);

    public Mock<IOASISStorageProvider> NewProvider(ProviderType type, string name, bool conditionalWrites = true)
    {
        var provider = new Mock<IOASISStorageProvider>();
        // As<T> must precede any use of provider.Object.
        var conditional = conditionalWrites ? provider.As<IConditionalHolonStorageProvider>() : null;
        provider.SetupAllProperties();
        provider.Object.ProviderType = new EnumValue<ProviderType>(type);
        provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Storage);
        provider.Object.ProviderName = name;
        provider.Object.IsProviderActivated = true;
        provider.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        provider.Setup(p => p.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
        provider.Setup(p => p.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(),
                It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns((Guid id, bool a, bool b, int c, bool d, bool e, int f) => ReadAsync(id, type));
        provider.Setup(p => p.SaveHolonAsync(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(),
                It.IsAny<bool>(), It.IsAny<bool>()))
            .ReturnsAsync((IHolon holon, bool a, bool b, int c, bool d, bool e) => Overwrite(holon));
        provider.Setup(p => p.LoadHolonsByMetaDataAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(), It.IsAny<bool>(),
                It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((string key, string value, HolonType a, bool b, bool c, int d, int e, bool f, bool g, int h) =>
                new OASISResult<IEnumerable<IHolon>>(Records().Where(holon => holon.MetaData != null
                    && holon.MetaData.TryGetValue(key, out var found) && found?.ToString() == value).ToList()));
        conditional?.Setup(p => p.ExecuteConditionalHolonWriteAsync(It.IsAny<ConditionalHolonWriteRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ConditionalHolonWriteRequest request, CancellationToken _) => Write(request));
        return provider;
    }

    /// <summary>A decoded copy of every stored record.</summary>
    public IReadOnlyList<IHolon> Records()
    {
        lock (_sync) return _rows.Values.Select(row => (IHolon)StoredRecordJson.Deserialize<Holon>(row.Json)).ToList();
    }

    private async Task<OASISResult<IHolon>> ReadAsync(Guid id, ProviderType type)
    {
        (bool Found, string Json, Guid Revision) row;
        TaskCompletionSource? barrier;
        lock (_sync)
        {
            row = _rows.TryGetValue(id, out var stored) ? (true, stored.Json, stored.Revision) : (false, "", Guid.Empty);
            barrier = _barrier;
            if (barrier != null && --_awaited <= 0) { _barrier = null; barrier.TrySetResult(); }
        }
        if (barrier != null) await barrier.Task.WaitAsync(TimeSpan.FromSeconds(30));
        if (!row.Found)
            return new OASISResult<IHolon> { IsError = true, ErrorCode = OASISResultErrorCodes.RecordNotFound, Message = "Not found." };
        var holon = StoredRecordJson.Deserialize<Holon>(row.Json);
        CosmicConcurrency.SetProviderRevisionId(holon, type, row.Revision);
        return new OASISResult<IHolon>(holon) { IsLoaded = true };
    }

    private OASISResult<IHolon> Overwrite(IHolon holon)
    {
        lock (_sync) _rows[holon.Id] = (StoredRecordJson.Serialize(holon), Guid.NewGuid());
        return new OASISResult<IHolon>(holon) { IsSaved = true, SavedCount = 1 };
    }

    private OASISResult<IEnumerable<IHolon>> Write(ConditionalHolonWriteRequest request)
    {
        var holon = request.Roots.Single();
        var expected = request.Write.Conditions.Single().ExpectedRevisionId;
        lock (_sync)
        {
            Guid? actual = _rows.TryGetValue(holon.Id, out var stored) ? stored.Revision : null;
            if (actual != expected)
            {
                Conflicts++;
                return new OASISResult<IEnumerable<IHolon>> { IsError = true, ErrorCode = CosmicConcurrencyException.Code, Message = "The record changed." };
            }
            // Like MongoDB, a stored record keeps its first creator.
            if (_rows.TryGetValue(holon.Id, out var first))
                holon.CreatedByAvatarId = StoredRecordJson.Deserialize<Holon>(first.Json).CreatedByAvatarId;
            var revision = Guid.NewGuid();
            _rows[holon.Id] = (StoredRecordJson.Serialize(holon), revision);
            CosmicConcurrency.SetProviderRevisionId(holon, request.Write.Authority, revision);
        }
        return new OASISResult<IEnumerable<IHolon>>(request.Roots) { IsSaved = true, SavedCount = 1 };
    }
}

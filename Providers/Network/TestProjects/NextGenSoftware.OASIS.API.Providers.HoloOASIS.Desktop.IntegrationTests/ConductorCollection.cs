using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.HoloOASIS.IntegrationTests;

/// <summary>The Desktop provider shares one disposable conductor with the canonical provider's runs, so its classes run serially.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class HolochainConductorCollection
{
    public const string Name = "Shared Holochain conductor";
}

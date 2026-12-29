using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    /// <summary>Tests that touch process-wide state (singletons, DNA, environment) and so never run alongside others.</summary>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public class SerialTestsCollection
    {
        public const string Name = "Serial";
    }
}

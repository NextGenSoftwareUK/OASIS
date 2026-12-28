using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests.HyperDrive
{
    /// <summary>
    /// Regression tests for PredictiveFailoverEngine's per-request override mechanism.
    ///
    /// Before the race-condition fix, the background prediction loop called
    /// SetAndActivateCurrentStorageProviderAsync globally, which mutated shared state and raced
    /// with concurrent in-flight requests.  The fix stores a per-provider override in a
    /// ConcurrentDictionary that RouteToProviderAsync reads on the hot path, then clears on
    /// success.  These tests verify that lifecycle.
    /// </summary>
    [Collection("ProviderManagerSingleton")]
    public class PredictiveFailoverEngineTests
    {
        private static readonly PredictiveFailoverEngine _engine = PredictiveFailoverEngine.Instance;

        // Helper: call the private ExecutePreventiveFailoverAsync via reflection.
        private static async Task ExecutePreventiveFailoverAsync(ProviderType from, ProviderType to)
        {
            var method = typeof(PredictiveFailoverEngine)
                .GetMethod("ExecutePreventiveFailoverAsync", BindingFlags.NonPublic | BindingFlags.Instance);
            method.Should().NotBeNull("ExecutePreventiveFailoverAsync must exist");
            await (Task)method!.Invoke(_engine, new object[] { from, to })!;
        }

        // ── no override ───────────────────────────────────────────────────────

        [Fact]
        public void GetFailoverOverride_NoOverrideSet_ReturnsDefault()
        {
            // Use a provider type that we never set in these tests to avoid cross-test pollution.
            _engine.GetFailoverOverride(ProviderType.MongoDBOASIS)
                .Should().Be(ProviderType.Default);
        }

        // ── set override via background loop ──────────────────────────────────

        [Fact]
        public async Task ExecutePreventiveFailover_SetsOverride_GetFailoverOverrideReturnsTarget()
        {
            const ProviderType from = ProviderType.SolanaOASIS;
            const ProviderType to   = ProviderType.LocalFileOASIS;

            try
            {
                await ExecutePreventiveFailoverAsync(from, to);
                _engine.GetFailoverOverride(from).Should().Be(to);
            }
            finally
            {
                _engine.ClearFailoverOverride(from);
            }
        }

        // ── clear on success ──────────────────────────────────────────────────

        [Fact]
        public async Task ClearFailoverOverride_AfterOverrideSet_GetReturnsDefault()
        {
            const ProviderType from = ProviderType.SolanaOASIS;
            const ProviderType to   = ProviderType.LocalFileOASIS;

            await ExecutePreventiveFailoverAsync(from, to);
            _engine.GetFailoverOverride(from).Should().Be(to, "override should be active before clear");

            _engine.ClearFailoverOverride(from);

            _engine.GetFailoverOverride(from).Should().Be(ProviderType.Default,
                "override must be gone after a successful operation clears it");
        }

        // ── overwrite with a newer prediction ─────────────────────────────────

        [Fact]
        public async Task ExecutePreventiveFailover_CalledTwice_LatestOverrideWins()
        {
            const ProviderType from    = ProviderType.SolanaOASIS;
            const ProviderType firstTo = ProviderType.LocalFileOASIS;
            const ProviderType secondTo = ProviderType.MongoDBOASIS;

            try
            {
                await ExecutePreventiveFailoverAsync(from, firstTo);
                await ExecutePreventiveFailoverAsync(from, secondTo);

                _engine.GetFailoverOverride(from).Should().Be(secondTo,
                    "the most recent prediction should overwrite the earlier one");
            }
            finally
            {
                _engine.ClearFailoverOverride(from);
            }
        }

        // ── independent providers don't interfere ─────────────────────────────

        [Fact]
        public async Task ExecutePreventiveFailover_TwoProviders_OverridesAreIndependent()
        {
            const ProviderType fromA = ProviderType.SolanaOASIS;
            const ProviderType fromB = ProviderType.MongoDBOASIS;
            const ProviderType toA   = ProviderType.LocalFileOASIS;
            const ProviderType toB   = ProviderType.SolanaOASIS;

            try
            {
                await ExecutePreventiveFailoverAsync(fromA, toA);
                await ExecutePreventiveFailoverAsync(fromB, toB);

                _engine.GetFailoverOverride(fromA).Should().Be(toA);
                _engine.GetFailoverOverride(fromB).Should().Be(toB);

                _engine.ClearFailoverOverride(fromA);

                _engine.GetFailoverOverride(fromA).Should().Be(ProviderType.Default,
                    "clearing A must not affect B");
                _engine.GetFailoverOverride(fromB).Should().Be(toB);
            }
            finally
            {
                _engine.ClearFailoverOverride(fromA);
                _engine.ClearFailoverOverride(fromB);
            }
        }

        [Fact]
        public async Task InitiatePreventiveFailover_NullProviders_ReturnsStructuredError()
        {
            var result = await _engine.InitiatePreventiveFailoverAsync(null);

            result.IsError.Should().BeTrue();
            result.ErrorCode.Should().Be("HYPERDRIVE_FAILOVER_PROVIDERS_REQUIRED");
        }

        [Fact]
        public async Task InitiatePreventiveFailover_EmptyProviders_ReturnsSuccessfulNoOp()
        {
            var result = await _engine.InitiatePreventiveFailoverAsync(new List<ProviderType>());

            result.IsError.Should().BeFalse();
            result.Result.Should().BeTrue();
            result.Message.Should().Contain("No high-risk providers");
        }

        [Fact]
        public async Task InitiatePreventiveFailover_DuplicateProvider_RecordsSingleOverride()
        {
            const ProviderType provider = ProviderType.SolanaOASIS;
            // A provider only fails over to one this node lists and has registered, so the test supplies its own.
            var providers = ProviderManager.Instance;
            var listed = providers.GetProviderAutoFailOverList().ToList();
            var standIn = new Moq.Mock<NextGenSoftware.OASIS.API.Core.Interfaces.IOASISStorageProvider>();
            standIn.SetupAllProperties();
            standIn.Object.ProviderType = new NextGenSoftware.Utilities.EnumValue<ProviderType>(ProviderType.LocalFileOASIS);
            standIn.Setup(x => x.DeActivateProvider()).Returns(new NextGenSoftware.OASIS.Common.OASISResult<bool>(true));
            var registered = providers.GetProvider(ProviderType.LocalFileOASIS) == null && providers.RegisterProvider(standIn.Object);
            providers.SetAndReplaceAutoFailOverListForProviders(new[]
                { new NextGenSoftware.Utilities.EnumValue<ProviderType>(ProviderType.LocalFileOASIS) });
            try
            {
                var result = await _engine.InitiatePreventiveFailoverAsync(new List<ProviderType> { provider, provider });

                result.IsError.Should().BeFalse();
                result.Result.Should().BeTrue();
                _engine.GetFailoverOverride(provider).Should().Be(ProviderType.LocalFileOASIS);
            }
            finally
            {
                _engine.ClearFailoverOverride(provider);
                providers.SetAndReplaceAutoFailOverListForProviders(listed);
                if (registered) providers.UnRegisterProvider(standIn.Object);
            }
        }
    }
}

using System;
using System.Linq;
using System.Threading;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Temporalio.Testing;
using Temporalio.Worker;
using Temporalio.Workflows;

namespace NextGenSoftware.OASIS.API.Providers.TemporalOASIS.IntegrationTests
{
    [Workflow]
    public class QuestWorkflow
    {
        private int _progress;
        private bool _finished;

        [WorkflowRun]
        public async Task<string> RunAsync(string questName)
        {
            await Workflow.WaitConditionAsync(() => _finished);
            return $"{questName} completed at {_progress}%";
        }

        [WorkflowSignal]
        public Task ProgressAsync(int percent)
        {
            _progress = percent;
            _finished = percent >= 100;
            return Task.CompletedTask;
        }

        [WorkflowQuery]
        public int Progress() => _progress;
    }

    /// <summary>Runs against Temporal's dev server, which the SDK downloads and starts on first use.</summary>
    [TestClass]
    [DoNotParallelize]
    public class TemporalOASISIntegrationTests
    {
        private const string TaskQueue = "oasis-tests";
        private static WorkflowEnvironment _env;

        [ClassInitialize]
        public static async Task Start(TestContext _) => _env = await WorkflowEnvironment.StartLocalAsync(
            new WorkflowEnvironmentStartLocalOptions { DownloadDirectory = Environment.GetEnvironmentVariable("OASIS_TRACK4_TEMPORAL_DOWNLOADS") });

        [ClassCleanup]
        public static async Task Stop() { if (_env != null) await _env.ShutdownAsync(); }

        [TestMethod]
        public async Task Workflow_lifecycle_runs_through_the_provider()
        {
            using var worker = new TemporalWorker(_env.Client, new TemporalWorkerOptions(TaskQueue).AddWorkflow<QuestWorkflow>());
            await worker.ExecuteAsync(async () =>
            {
                var provider = new TemporalOASIS(_env.Client, TaskQueue);
                Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);

                var id = $"quest-{Guid.NewGuid():N}";
                var started = await provider.StartWorkflowAsync("QuestWorkflow", id, new object[] { "Find the Oracle" });
                Assert.IsFalse(started.IsError, started.Message);

                Assert.IsFalse((await provider.SignalWorkflowAsync(id, "Progress", new object[] { 40 })).IsError);
                var progress = await provider.QueryWorkflowAsync<int>(id, "Progress");
                Assert.AreEqual(40, progress.Result);

                var described = await provider.DescribeWorkflowAsync(id);
                Assert.AreEqual("Running", described.Result.Status);
                Assert.AreEqual("QuestWorkflow", described.Result.WorkflowType);

                await provider.SignalWorkflowAsync(id, "Progress", new object[] { 100 });
                var result = await provider.GetWorkflowResultAsync<string>(id);
                Assert.AreEqual("Find the Oracle completed at 100%", result.Result);

                var listed = await provider.ListWorkflowsAsync($"WorkflowId='{id}'");
                Assert.IsFalse(listed.IsError, listed.Message);
            });
        }

        [TestMethod, TestCategory("CosmicNativeCql")]
        public async Task NativeCqlReturnsEventsOfARealRun()
        {
            using var worker = new TemporalWorker(_env.Client, new TemporalWorkerOptions(TaskQueue).AddWorkflow<QuestWorkflow>());
            await worker.ExecuteAsync(async () =>
            {
                var provider = new TemporalOASIS(_env.Client, TaskQueue);
                var id = $"cql-history-{Guid.NewGuid():N}";
                var started = await provider.StartWorkflowAsync("QuestWorkflow", id, new object[] { "Query fixture" });
                Assert.IsFalse(started.IsError, started.Message);
                Assert.IsFalse((await provider.SignalWorkflowAsync(id, "Progress", new object[] { 100 })).IsError);
                Assert.IsFalse((await provider.GetWorkflowResultAsync<string>(id)).IsError);

                var connection = new NativeConnection
                {
                    ["endpoint"] = "http://" + _env.Client.Connection.Options.TargetHost,
                    ["namespace"] = _env.Client.Options.Namespace,
                    ["workflowId"] = id,
                    ["runId"] = started.Result
                };
                var prior = NativeConnectionGuard.AllowPrivateOverride;
                NativeConnectionGuard.AllowPrivateOverride = true;
                try
                {
                    var owner = Guid.NewGuid();
                    var keys = new[] { "1", "2", "3" };
                    using var source = new TemporalHistoryQuerySource(connection, owner, keys);
                    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                    var activation = await source.ActivateQuerySourceAsync(deadline.Token);
                    Assert.IsFalse(activation.IsError, activation.Message);
                    var (full, subset) = await CosmicCqlDemo.NativeIdentityWalkthrough.RunAsync(source,
                        NextGenSoftware.OASIS.API.Core.Enums.ProviderType.TemporalOASIS, owner,
                        System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(keys, source.LogicalId)), Console.Out, deadline.Token);
                    Assert.AreEqual(3, full.Count);
                    Assert.AreEqual(2, subset.Count);
                }
                finally { NativeConnectionGuard.AllowPrivateOverride = prior; }
            });
        }

        [TestMethod]
        public async Task ImportsExactRunHistoryAndVirtuallyProjectsSignalEvents()
        {
            using var worker = new TemporalWorker(_env.Client, new TemporalWorkerOptions(TaskQueue).AddWorkflow<QuestWorkflow>());
            await worker.ExecuteAsync(async () =>
            {
                var provider = new TemporalOASIS(_env.Client, TaskQueue);
                var id = $"track4-history-{Guid.NewGuid():N}";
                var started = await provider.StartWorkflowAsync("QuestWorkflow", id, new object[] { "Record fixture" });
                Assert.IsFalse(started.IsError, started.Message);
                Assert.IsFalse((await provider.SignalWorkflowAsync(id, "Progress", new object[] { 40 })).IsError);
                Assert.IsFalse((await provider.SignalWorkflowAsync(id, "Progress", new object[] { 100 })).IsError);
                var result = await provider.GetWorkflowResultAsync<string>(id);
                Assert.AreEqual("Record fixture completed at 100%", result.Result);

                const string source = "workflow-events";
                var endpoint = "http://" + _env.Client.Connection.Options.TargetHost;
                Assert.IsTrue(new Uri(endpoint).IsLoopback);
                var connection = new NativeConnection
                {
                    ["endpoint"] = endpoint,
                    ["namespace"] = _env.Client.Options.Namespace,
                    ["workflowId"] = id,
                    ["runId"] = started.Result
                };
                var prior = NativeConnectionGuard.AllowPrivateOverride;
                NativeConnectionGuard.AllowPrivateOverride = true;
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
                try
                {
                    var reader = new TemporalNativeDataReader();
                    var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
                    Assert.IsFalse(sources.IsError, sources.Message);
                    Assert.AreEqual(source, sources.Result.Single().Name);

                    var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection, deadline.Token);
                    Assert.IsFalse(first.IsError, first.Message);
                    Assert.AreEqual(started.Result + ":1", first.Result.Records.Single().NativeKey);
                    Assert.AreEqual("WorkflowExecutionStarted", first.Result.Records.Single().Fields["eventType"]);
                    var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection, deadline.Token);
                    Assert.IsFalse(second.IsError, second.Message);
                    Assert.AreEqual(started.Result + ":2", second.Result.Records.Single().NativeKey);

                    var signals = await reader.QueryNativeRecordsAsync(source, "eventType", "WorkflowExecutionSignaled",
                        new[] { "runId", "eventId", "event" }, 5, connection, deadline.Token);
                    Assert.IsFalse(signals.IsError, signals.Message);
                    Assert.AreEqual(2, signals.Result.Count);
                    Assert.IsTrue(signals.Result.All(record => (string)record.Fields["runId"] == started.Result));
                    var wrong = new NativeConnection(connection) { ["runId"] = Guid.NewGuid().ToString("D") };
                    Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ListNativeDataSourcesAsync(wrong, deadline.Token)).ErrorCode);
                }
                finally
                {
                    NativeConnectionGuard.AllowPrivateOverride = prior;
                }
            });
        }

        [TestMethod]
        public async Task ImportsExactRunHistoryAndVirtuallyProjectsSignalEvents()
        {
            using var worker = new TemporalWorker(_env.Client, new TemporalWorkerOptions(TaskQueue).AddWorkflow<QuestWorkflow>());
            await worker.ExecuteAsync(async () =>
            {
                var provider = new TemporalOASIS(_env.Client, TaskQueue);
                var id = $"track4-history-{Guid.NewGuid():N}";
                var started = await provider.StartWorkflowAsync("QuestWorkflow", id, new object[] { "Record fixture" });
                Assert.IsFalse(started.IsError, started.Message);
                Assert.IsFalse((await provider.SignalWorkflowAsync(id, "Progress", new object[] { 40 })).IsError);
                Assert.IsFalse((await provider.SignalWorkflowAsync(id, "Progress", new object[] { 100 })).IsError);
                var result = await provider.GetWorkflowResultAsync<string>(id);
                Assert.AreEqual("Record fixture completed at 100%", result.Result);

                const string source = "workflow-events";
                var endpoint = "http://" + _env.Client.Connection.Options.TargetHost;
                Assert.IsTrue(new Uri(endpoint).IsLoopback);
                var connection = new NativeConnection
                {
                    ["endpoint"] = endpoint,
                    ["namespace"] = _env.Client.Options.Namespace,
                    ["workflowId"] = id,
                    ["runId"] = started.Result
                };
                var prior = NativeConnectionGuard.AllowPrivateOverride;
                NativeConnectionGuard.AllowPrivateOverride = true;
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
                try
                {
                    var reader = new TemporalNativeDataReader();
                    var sources = await reader.ListNativeDataSourcesAsync(connection, deadline.Token);
                    Assert.IsFalse(sources.IsError, sources.Message);
                    Assert.AreEqual(source, sources.Result.Single().Name);

                    var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection, deadline.Token);
                    Assert.IsFalse(first.IsError, first.Message);
                    Assert.AreEqual(started.Result + ":1", first.Result.Records.Single().NativeKey);
                    Assert.AreEqual("WorkflowExecutionStarted", first.Result.Records.Single().Fields["eventType"]);
                    var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection, deadline.Token);
                    Assert.IsFalse(second.IsError, second.Message);
                    Assert.AreEqual(started.Result + ":2", second.Result.Records.Single().NativeKey);

                    var signals = await reader.QueryNativeRecordsAsync(source, "eventType", "WorkflowExecutionSignaled",
                        new[] { "runId", "eventId", "event" }, 5, connection, deadline.Token);
                    Assert.IsFalse(signals.IsError, signals.Message);
                    Assert.AreEqual(2, signals.Result.Count);
                    Assert.IsTrue(signals.Result.All(record => (string)record.Fields["runId"] == started.Result));
                    var wrong = new NativeConnection(connection) { ["runId"] = Guid.NewGuid().ToString("D") };
                    Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ListNativeDataSourcesAsync(wrong, deadline.Token)).ErrorCode);
                }
                finally
                {
                    NativeConnectionGuard.AllowPrivateOverride = prior;
                }
            });
        }

        [TestMethod]
        public async Task Operations_on_unknown_workflows_are_errors()
        {
            var provider = new TemporalOASIS(_env.Client, TaskQueue);
            var described = await provider.DescribeWorkflowAsync("does-not-exist");
            Assert.IsTrue(described.IsError);
        }
    }
}

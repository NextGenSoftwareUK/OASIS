// The shared storage suite's karma checks select the current provider on ProviderManager.Instance,
// so test classes in this assembly must not run alongside each other.
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]

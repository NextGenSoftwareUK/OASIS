using NextGenSoftware.OASIS.Web9.Core.Managers;

Console.WriteLine("WEB9 Core Test Harness");
var report = await new SingularityAggregationManager().GetUnifiedStatusAsync();
foreach (var l in report.Layers) Console.WriteLine($"{l.LayerName}: reachable={l.IsReachable} {l.ResponseTimeMs:F0}ms {l.Error}");
Console.WriteLine($"{report.HealthyLayerCount}/{report.TotalLayerCount} layers healthy");
return report.TotalLayerCount > 0 ? 0 : 1;

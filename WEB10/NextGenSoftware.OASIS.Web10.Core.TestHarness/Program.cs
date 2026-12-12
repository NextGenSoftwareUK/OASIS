using NextGenSoftware.OASIS.Web10.Core.Managers;

Console.WriteLine("WEB10 Core Test Harness");
var report = await new SourceManager().GetSourceAsync();
Console.WriteLine($"runtime {report.OasisRuntimeVersion}, api {report.OasisApiVersion}, star {report.StarApiVersion}");
Console.WriteLine($"{report.UnifiedStatus.HealthyLayerCount}/{report.UnifiedStatus.TotalLayerCount} layers healthy");
return string.IsNullOrWhiteSpace(report.OasisRuntimeVersion) ? 1 : 0;

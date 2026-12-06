using S3Provider = NextGenSoftware.OASIS.API.Providers.AWSS3OASIS.AWSS3OASIS;
// AWSS3OASIS test harness: round-trips a holon through a real S3 bucket.
// Exit codes: 0 passed, 1 a step failed, 2 a required variable is missing.
// Environment: OASIS_AWSS3_BUCKET, OASIS_AWSS3_STORAGE_KEY (64 hex chars), AWS credentials (standard variables),
// optional OASIS_AWSS3_SERVICE_URL (MinIO or other S3-compatible endpoint).
using Amazon.S3;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.AWSS3OASIS;

foreach (var name in new[] { "OASIS_AWSS3_BUCKET", "OASIS_AWSS3_STORAGE_KEY" })
    if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name))) { Console.WriteLine(name + " must be set."); return 2; }

var failures = 0;
void Report(string step, bool ok, string detail) { Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] {step}: {detail}"); if (!ok) failures++; }

var config = new AmazonS3Config { MaxErrorRetry = 0 };
if (Environment.GetEnvironmentVariable("OASIS_AWSS3_SERVICE_URL") is { Length: > 0 } url) { config.ServiceURL = url; config.ForcePathStyle = true; }
var key = Convert.FromHexString(Environment.GetEnvironmentVariable("OASIS_AWSS3_STORAGE_KEY")!);
var provider = new S3Provider(new AmazonS3Client(config), Environment.GetEnvironmentVariable("OASIS_AWSS3_BUCKET")!, () => key, ownsClient: true);
var activated = await provider.ActivateProviderAsync();
Report("ActivateProviderAsync", !activated.IsError && activated.Result, activated.Message);
if (!activated.IsError && activated.Result)
{
    var holon = new Holon { Id = Guid.NewGuid(), Name = "oasis-harness-" + Guid.NewGuid().ToString("N"), HolonType = HolonType.Holon };
    var saved = await provider.SaveHolonAsync(holon);
    Report("SaveHolonAsync", !saved.IsError, saved.Message);
    var loaded = await provider.LoadHolonAsync(holon.Id);
    Report("LoadHolonAsync", !loaded.IsError && loaded.Result?.Id == holon.Id, loaded.Message);
    var deleted = await provider.DeleteHolonAsync(holon.Id);
    Report("DeleteHolonAsync", !deleted.IsError, deleted.Message);
}
var deactivated = await provider.DeActivateProviderAsync();
Report("DeActivateProviderAsync", !deactivated.IsError && deactivated.Result, deactivated.Message);
Console.WriteLine(failures == 0 ? "AWSS3OASIS harness: all steps passed." : $"AWSS3OASIS harness: {failures} step(s) failed.");
return failures == 0 ? 0 : 1;

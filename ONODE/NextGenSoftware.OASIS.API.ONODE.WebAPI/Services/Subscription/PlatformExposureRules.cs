using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    public static class PlatformExposureRules
    {
        public static PlatformExposureConfig Current() =>
            OASISBootLoader.OASISBootLoader.OASISDNA?.OASIS?.SubscriptionConfig?.PlatformExposure ?? new PlatformExposureConfig();
    }
}

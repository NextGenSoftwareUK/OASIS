using XataProviderType = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;
using NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;

namespace NextGenSoftware.OASIS.API.Providers.XataOASIS;

/// <summary>Reads caller-owned branch tables over the PostgreSQL protocol used by Xata Core.</summary>
public sealed class XataCoreNativeDataReader()
    : PostgreSqlFamilyProviderBase("Host=reader.invalid", XataProviderType.XataOASIS, nameof(XataOASIS));

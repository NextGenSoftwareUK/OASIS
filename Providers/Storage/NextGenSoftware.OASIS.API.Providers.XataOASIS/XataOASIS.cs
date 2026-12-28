using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;

namespace NextGenSoftware.OASIS.API.Providers.XataOASIS
{
    /// <summary>
    /// OASIS provider for Xata, over a Xata branch's PostgreSQL connection string and the shared Npgsql PostgreSQL storage
    /// family: CRUD, search and native CQL (parameterised SQL) are the same implementation as PostgreSQLOASIS.
    /// The earlier Xata Lite REST data API was permanently retired on 28 February 2026
    /// (https://github.com/xataio/client-ts).
    /// </summary>
    public class XataOASIS : PostgreSqlFamilyProviderBase
    {
        protected override ProviderType NativeBoundedQueryAuthority => Core.Enums.ProviderType.XataOASIS;

        public XataOASIS(string connectionString)
            : base(connectionString, Core.Enums.ProviderType.XataOASIS, nameof(XataOASIS)) { }
    }
}

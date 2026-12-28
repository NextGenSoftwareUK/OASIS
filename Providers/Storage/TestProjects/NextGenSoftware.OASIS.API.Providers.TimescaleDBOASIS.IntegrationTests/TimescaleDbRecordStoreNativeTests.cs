using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS.IntegrationTests;

namespace NextGenSoftware.OASIS.API.Providers.TimescaleDBOASIS.IntegrationTests;

[TestClass]
public class TimescaleDbRecordStoreNativeTests : PostgreSqlRecordStoreContract
{
    protected override string Variable => "TIMESCALEDBOASIS_CONNECTIONSTRING";

    protected override async Task<IOASISRecordStore> Open(string connectionString)
    {
        var store = new NextGenSoftware.OASIS.API.Providers.TimescaleDBOASIS.TimescaleDBOASIS(connectionString);
        var activated = await store.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        return store;
    }
}

using System;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.UnitTests;

[TestClass]
public sealed class MongoClientTimeoutTests
{
    [TestMethod]
    [DataRow("", 10000, 10000)]
    [DataRow("?serverSelectionTimeoutMS=2000&connectTimeoutMS=3000", 2000, 3000)]
    public void TimeoutsInTheConnectionStringAreKept(string options, int selection, int connect)
    {
        var settings = new MongoDbContext("mongodb://timeouts.invalid:27017/" + options, "unused").MongoClient.Settings;
        Assert.AreEqual(TimeSpan.FromMilliseconds(selection), settings.ServerSelectionTimeout);
        Assert.AreEqual(TimeSpan.FromMilliseconds(connect), settings.ConnectTimeout);
    }
}

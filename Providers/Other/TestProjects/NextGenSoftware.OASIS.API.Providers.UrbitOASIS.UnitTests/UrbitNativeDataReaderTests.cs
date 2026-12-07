using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.UrbitOASIS.UnitTests
{
    /// <summary>
    /// The application-table reader over real HTTP against Eyre's login and scry shapes served on loopback: paging, typed
    /// fields, key rules and refused connections. Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class UrbitNativeDataReaderTests
    {
        private static HttpListener _listener = null!;
        private static string _origin = "";
        private static string _rows = "[]";
        private static string? _cookie = "urbauth-~zod=0v1; Path=/";
        private static bool? _previous;

        [ClassInitialize]
        public static void Start(TestContext _)
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            _origin = $"http://127.0.0.1:{port}/";
            _listener = new HttpListener();
            _listener.Prefixes.Add(_origin);
            _listener.Start();
            _previous = NativeConnectionGuard.AllowPrivateOverride;
            NativeConnectionGuard.AllowPrivateOverride = true;
            Task.Run(async () =>
            {
                while (_listener.IsListening)
                {
                    HttpListenerContext context;
                    try { context = await _listener.GetContextAsync(); } catch { return; }
                    var login = context.Request.HttpMethod == "POST";
                    if (login && _cookie != null) context.Response.Headers.Add("Set-Cookie", _cookie);
                    context.Response.ContentType = "application/json";
                    await context.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(login ? "{}" : _rows));
                    context.Response.Close();
                }
            });
        }

        [ClassCleanup]
        public static void Stop()
        {
            NativeConnectionGuard.AllowPrivateOverride = _previous;
            _listener.Close();
        }

        [TestInitialize]
        public void Reset()
        {
            _cookie = "urbauth-~zod=0v1; Path=/";
            _rows = "[{\"id\":\"b\",\"n\":2,\"r\":1.5,\"t\":true,\"f\":false,\"z\":null,\"o\":{}},{\"id\":\"a\",\"n\":1}]";
        }

        private static NativeConnection Connection(string path = "/~/scry/app/rows.json", string key = "id") =>
            new() { ["endpoint"] = _origin, ["scryPath"] = path, ["keyField"] = key, ["loginCode"] = "code" };

        [TestMethod]
        public async Task Rows_ArePagedInKeyOrderWithTypedFields()
        {
            var reader = new UrbitNativeDataReader();
            Assert.AreEqual("scry-records", (await reader.ListNativeDataSourcesAsync(Connection())).Result.Single().Name);
            StringAssert.EndsWith(reader.DescribeVirtualQueryConnection(Connection()), "/~/scry/app/rows.json");
            var first = await reader.ReadNativeRecordsAsync("scry-records", null, 1, Connection());
            Assert.AreEqual("a", first.Result.Records.Single().NativeKey);
            var second = await reader.ReadNativeRecordsAsync("scry-records", first.Result.ContinuationToken, 5, Connection());
            var row = second.Result.Records.Single();
            Assert.AreEqual(2L, row.Fields["n"]);
            Assert.AreEqual(1.5, row.Fields["r"]);
            Assert.AreEqual(true, row.Fields["t"]);
            Assert.IsNull(row.Fields["z"]);
            Assert.IsNull(second.Result.ContinuationToken);
            var found = await reader.QueryNativeRecordsAsync("scry-records", "id", "a", new[] { "n" }, 5, Connection());
            Assert.IsFalse(found.IsError, found.Message);
            Assert.AreEqual("a", found.Result.Single().NativeKey);
        }

        [DataTestMethod]
        [DataRow("[{\"id\":\"a\"},{\"id\":\"a\"}]")]
        [DataRow("[{\"other\":1}]")]
        [DataRow("[{\"id\":true}]")]
        [DataRow("not json")]
        public async Task BadTables_AreReadErrors(string rows)
        {
            _rows = rows;
            var page = await new UrbitNativeDataReader().ReadNativeRecordsAsync("scry-records", null, 5, Connection());
            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", page.ErrorCode);
        }

        [TestMethod]
        public async Task MissingCookieBadInputAndRefusedOrigins_AreErrors()
        {
            var reader = new UrbitNativeDataReader();
            _cookie = null;
            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ListNativeDataSourcesAsync(Connection())).ErrorCode);
            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ListNativeDataSourcesAsync(Connection("/~/scry/../x.json"))).ErrorCode);
            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ReadNativeRecordsAsync("other", null, 5, Connection())).ErrorCode);
            var remote = Connection();
            remote["endpoint"] = "ftp://ship.example/";
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(remote)).ErrorCode);
        }
    }
}

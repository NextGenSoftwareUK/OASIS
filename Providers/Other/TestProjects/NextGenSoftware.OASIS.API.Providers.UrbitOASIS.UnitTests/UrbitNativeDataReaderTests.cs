using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.UrbitOASIS.UnitTests
{
    /// <summary>
    /// The native table reader against Eyre's login and scry exchange served on a loopback socket: settings refusals, key
    /// rules, paging, field types and bounds. The real ship is covered by the native workflow. Signed: Tess (Claude).
    /// </summary>
    [TestClass, DoNotParallelize]
    public class UrbitNativeDataReaderTests
    {
        private bool? _prior;
        private HttpListener _listener = null!;
        private string _origin = "";
        private string _body = "[]";
        private string _cookie = "urbauth-~zod=abc; Path=/";

        [TestInitialize]
        public void Start()
        {
            _prior = NativeConnectionGuard.AllowPrivateOverride;
            NativeConnectionGuard.AllowPrivateOverride = true;
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            _origin = $"http://127.0.0.1:{port}/";
            _listener = new HttpListener();
            _listener.Prefixes.Add(_origin);
            _listener.Start();
            _ = Serve(_listener);
        }

        [TestCleanup]
        public void Stop()
        {
            NativeConnectionGuard.AllowPrivateOverride = _prior;
            _listener.Close();
        }

        private async Task Serve(HttpListener listener)
        {
            try
            {
                while (true)
                {
                    var context = await listener.GetContextAsync();
                    var response = context.Response;
                    if (context.Request.HttpMethod == "POST")
                        response.Headers.Add("Set-Cookie", _cookie);
                    else if (context.Request.Headers["Cookie"] != "urbauth-~zod=abc")
                        response.StatusCode = 403;
                    else
                        await response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(_body));
                    response.Close();
                }
            }
            catch (Exception cause) when (cause is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                // The listener was closed by the test cleanup.
            }
        }

        private NativeConnection Connection(string key = "id") => new()
        {
            ["endpoint"] = _origin, ["scryPath"] = "/~/scry/app/rows.json", ["keyField"] = key, ["loginCode"] = "code"
        };

        [TestMethod]
        public async Task Records_ArePagedInKeyOrder_WithTypedFields()
        {
            _body = "[{\"id\":\"b\",\"n\":2.5},{\"id\":\"a\",\"n\":7,\"t\":true,\"f\":false,\"z\":null,\"o\":{\"x\":1}}]";
            var reader = new UrbitNativeDataReader();

            var first = await reader.ReadNativeRecordsAsync("scry-records", null, 1, Connection());
            var second = await reader.ReadNativeRecordsAsync("scry-records", first.Result.ContinuationToken, 1, Connection());

            Assert.IsFalse(first.IsError, first.Message);
            var record = first.Result.Records.Single();
            Assert.AreEqual("a", record.NativeKey);
            Assert.AreEqual(7L, record.Fields["n"]);
            Assert.AreEqual(true, record.Fields["t"]);
            Assert.AreEqual(false, record.Fields["f"]);
            Assert.IsNull(record.Fields["z"]);
            Assert.AreEqual("b", second.Result.Records.Single().NativeKey);
            Assert.AreEqual(2.5, second.Result.Records.Single().Fields["n"]);
            Assert.IsNull(second.Result.ContinuationToken);
        }

        [TestMethod]
        public async Task Sources_AreListed_ForNumericKeys_AndStringEncodedPayloads()
        {
            _body = "\"[{\\\"id\\\":5}]\"";

            var result = await new UrbitNativeDataReader().ListNativeDataSourcesAsync(Connection());

            Assert.IsFalse(result.IsError, result.Message);
            Assert.AreEqual(1, result.Result.Count);
        }

        [DataTestMethod]
        [DataRow("[{\"other\":1}]")]
        [DataRow("[{\"id\":true}]")]
        [DataRow("[{\"id\":\"\"}]")]
        [DataRow("[{\"id\":\"a\"},{\"id\":\"a\"}]")]
        [DataRow("{\"id\":1}")]
        [DataRow("not json")]
        public async Task BadData_IsAReadFailure(string body)
        {
            _body = body;

            var result = await new UrbitNativeDataReader().ReadNativeRecordsAsync("scry-records", null, 10, Connection());

            Assert.IsTrue(result.IsError);
            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", result.ErrorCode);
        }

        [TestMethod]
        public async Task MoreThanAThousandRows_AndForeignCookies_AreRefused()
        {
            _body = "[" + string.Join(",", Enumerable.Range(0, 1001).Select(i => $"{{\"id\":{i}}}")) + "]";
            var reader = new UrbitNativeDataReader();
            Assert.IsTrue((await reader.ReadNativeRecordsAsync("scry-records", null, 10, Connection())).IsError);

            _body = "[]";
            _cookie = "other=1; Path=/";
            Assert.IsTrue((await reader.ReadNativeRecordsAsync("scry-records", null, 10, Connection())).IsError);
        }

        [DataTestMethod]
        [DataRow("other", 10)]
        [DataRow("scry-records", 0)]
        [DataRow("scry-records", 1001)]
        public async Task BadRequests_AreRefused(string source, int pageSize) =>
            Assert.IsTrue((await new UrbitNativeDataReader().ReadNativeRecordsAsync(source, null, pageSize, Connection())).IsError);

        [DataTestMethod]
        [DataRow("endpoint", "ftp://ship.example/", "NATIVE_IMPORT_CONNECTION_REFUSED")]
        [DataRow("endpoint", "https://ship.example/path", "NATIVE_IMPORT_CONNECTION_REFUSED")]
        [DataRow("scryPath", "/~/scry/app/../x.json", "NATIVE_IMPORT_READ_FAILED")]
        [DataRow("scryPath", "/other", "NATIVE_IMPORT_READ_FAILED")]
        [DataRow("loginCode", "has space", "NATIVE_IMPORT_READ_FAILED")]
        [DataRow("keyField", "", "NATIVE_IMPORT_CONNECTION_REFUSED")]
        public async Task UnsafeSettings_AreRefusedBeforeAnyRequest(string setting, string value, string code)
        {
            var connection = Connection();
            connection[setting] = value;

            var result = await new UrbitNativeDataReader().ListNativeDataSourcesAsync(connection);

            Assert.AreEqual(code, result.ErrorCode);
        }

        [TestMethod]
        public async Task Queries_FilterRows_AndRefuseNoPredicate()
        {
            _body = "[{\"id\":1,\"kind\":\"a\"},{\"id\":2,\"kind\":\"b\"}]";
            var reader = new UrbitNativeDataReader();

            var matched = await reader.QueryNativeRecordsAsync("scry-records", "kind", "b", new[] { "kind" }, 10, Connection());
            var empty = await reader.QueryNativeRecordsAsync("scry-records", Array.Empty<KeyValuePair<string, object>>(),
                new[] { "kind" }, 10, Connection());

            Assert.IsFalse(matched.IsError, matched.Message);
            Assert.AreEqual("2", matched.Result.Single().NativeKey);
            Assert.AreEqual("NATIVE_QUERY_INVALID", empty.ErrorCode);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.ThreeFoldOASIS
{
    /// <summary>
    /// Key-value backend over a ThreeFold 0-db (zdb) namespace in user mode, speaking zdb's Redis-protocol (RESP)
    /// interface directly: SET/GET/DEL for records, SCAN for listing, PING for verification. One connection,
    /// commands serialized. A missing key reads as null and deletes succeed.
    /// </summary>
    public sealed class ZdbKeyValueBackend : IKeyValueBackend, IDisposable
    {
        private readonly string _host;
        private readonly int _port;
        private readonly string _namespace;
        private readonly string _password;
        private readonly SemaphoreSlim _gate = new(1, 1);
        private TcpClient _client;
        private Stream _stream;

        public ZdbKeyValueBackend(string host, int port = 9900, string zdbNamespace = null, string password = null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(host);
            _host = host; _port = port; _namespace = zdbNamespace; _password = password;
        }

        public async Task<string> GetAsync(string key, CancellationToken cancellationToken = default)
        {
            var reply = await CommandAsync(cancellationToken, "GET", key).ConfigureAwait(false);
            return reply is byte[] bytes ? Encoding.UTF8.GetString(bytes) : null;
        }

        public async Task PutAsync(string key, string value, CancellationToken cancellationToken = default)
        {
            var reply = await CommandAsync(cancellationToken, "SET", key, value).ConfigureAwait(false);
            if (reply is ZdbError error) throw new IOException("zdb SET failed: " + error.Message);
        }

        public async Task DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            var reply = await CommandAsync(cancellationToken, "DEL", key).ConfigureAwait(false);
            if (reply is ZdbError error && !error.Message.Contains("not found", StringComparison.OrdinalIgnoreCase))
                throw new IOException("zdb DEL failed: " + error.Message);
        }

        public async Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken cancellationToken = default)
        {
            // zdb SCAN walks the namespace: each reply is [next-cursor, [[key, size, timestamp], ...]] and the
            // walk ends with the error "No more data". Prefix filtering happens here.
            var keys = new List<string>();
            object cursor = null;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var reply = cursor == null
                    ? await CommandAsync(cancellationToken, "SCAN").ConfigureAwait(false)
                    : await CommandAsync(cancellationToken, "SCAN", cursor).ConfigureAwait(false);
                if (reply is ZdbError error)
                {
                    if (error.Message.Contains("No more data", StringComparison.OrdinalIgnoreCase)) break;
                    throw new IOException("zdb SCAN failed: " + error.Message);
                }
                if (reply is not object[] page || page.Length != 2 || page[1] is not object[] entries)
                    throw new InvalidDataException("zdb SCAN reply is malformed.");
                cursor = page[0];
                foreach (var entry in entries)
                {
                    if (entry is object[] fields && fields.Length > 0 && fields[0] is byte[] raw)
                    {
                        var key = Encoding.UTF8.GetString(raw);
                        if (key.StartsWith(prefix ?? string.Empty, StringComparison.Ordinal)) keys.Add(key);
                    }
                }
            }
            return keys;
        }

        public async Task VerifyAsync(CancellationToken cancellationToken = default)
        {
            var reply = await CommandAsync(cancellationToken, "PING").ConfigureAwait(false);
            if (reply is not string pong || !pong.Equals("PONG", StringComparison.Ordinal))
                throw new IOException("zdb did not answer PING.");
        }

        private async Task<object> CommandAsync(CancellationToken token, params object[] args)
        {
            await _gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                await EnsureConnectedAsync(token).ConfigureAwait(false);
                return await SendAsync(token, args).ConfigureAwait(false);
            }
            catch (IOException) { Reset(); throw; }
            finally { _gate.Release(); }
        }

        private async Task EnsureConnectedAsync(CancellationToken token)
        {
            if (_client is { Connected: true }) return;
            Reset();
            _client = new TcpClient { NoDelay = true };
            await _client.ConnectAsync(_host, _port, token).ConfigureAwait(false);
            _stream = _client.GetStream();
            if (!string.IsNullOrEmpty(_namespace))
            {
                var selected = string.IsNullOrEmpty(_password)
                    ? await SendAsync(token, "SELECT", _namespace).ConfigureAwait(false)
                    : await SendAsync(token, "SELECT", _namespace, _password).ConfigureAwait(false);
                if (selected is ZdbError error) throw new IOException("zdb SELECT failed: " + error.Message);
            }
        }

        private async Task<object> SendAsync(CancellationToken token, params object[] args)
        {
            var buffer = new MemoryStream();
            void Write(string s) { var b = Encoding.UTF8.GetBytes(s); buffer.Write(b, 0, b.Length); }
            Write("*" + args.Length + "\r\n");
            foreach (var arg in args)
            {
                var bytes = arg as byte[] ?? Encoding.UTF8.GetBytes(Convert.ToString(arg, System.Globalization.CultureInfo.InvariantCulture));
                Write("$" + bytes.Length + "\r\n"); buffer.Write(bytes, 0, bytes.Length); Write("\r\n");
            }
            await _stream.WriteAsync(buffer.ToArray(), token).ConfigureAwait(false);
            await _stream.FlushAsync(token).ConfigureAwait(false);
            return await ReadReplyAsync(token).ConfigureAwait(false);
        }

        private async Task<object> ReadReplyAsync(CancellationToken token)
        {
            var line = await ReadLineAsync(token).ConfigureAwait(false);
            var body = line.Substring(1);
            switch (line[0])
            {
                case '+': return body;
                case '-': return new ZdbError(body);
                case ':': return long.Parse(body, System.Globalization.CultureInfo.InvariantCulture);
                case '$':
                {
                    var length = int.Parse(body, System.Globalization.CultureInfo.InvariantCulture);
                    if (length < 0) return null;
                    var data = new byte[length + 2];
                    var read = 0;
                    while (read < data.Length)
                    {
                        var n = await _stream.ReadAsync(data.AsMemory(read), token).ConfigureAwait(false);
                        if (n == 0) throw new IOException("zdb closed the connection.");
                        read += n;
                    }
                    return data.AsSpan(0, length).ToArray();
                }
                case '*':
                {
                    var count = int.Parse(body, System.Globalization.CultureInfo.InvariantCulture);
                    if (count < 0) return null;
                    var items = new object[count];
                    for (var i = 0; i < count; i++) items[i] = await ReadReplyAsync(token).ConfigureAwait(false);
                    return items;
                }
                default: throw new InvalidDataException("Unexpected zdb reply: " + line);
            }
        }

        private async Task<string> ReadLineAsync(CancellationToken token)
        {
            var bytes = new List<byte>();
            var one = new byte[1];
            while (true)
            {
                var n = await _stream.ReadAsync(one, token).ConfigureAwait(false);
                if (n == 0) throw new IOException("zdb closed the connection.");
                if (one[0] == (byte)'\n' && bytes.Count > 0 && bytes[^1] == (byte)'\r') { bytes.RemoveAt(bytes.Count - 1); break; }
                bytes.Add(one[0]);
            }
            return Encoding.UTF8.GetString(bytes.ToArray());
        }

        private void Reset() { try { _stream?.Dispose(); _client?.Dispose(); } catch { } _stream = null; _client = null; }
        public void Dispose() { Reset(); _gate.Dispose(); }

        private sealed record ZdbError(string Message);
    }
}

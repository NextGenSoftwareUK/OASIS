"""Serves a local Solana test validator's JSON-RPC over TLS, so providers keep their HTTPS-only guard in tests."""
import http.client
import ssl
import sys
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer


class RpcTlsProxy(BaseHTTPRequestHandler):
    def do_POST(self):
        size = int(self.headers.get("Content-Length", "0"))
        if self.path != "/" or not 0 < size <= 1048576:
            self.send_error(400)
            return
        rpc = http.client.HTTPConnection("127.0.0.1", int(sys.argv[3]), timeout=20)
        try:
            rpc.request("POST", "/", self.rfile.read(size), {"Content-Type": "application/json"})
            response = rpc.getresponse()
            data = response.read()
        finally:
            rpc.close()
        self.send_response(response.status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)


if __name__ == "__main__":
    tls = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    tls.load_cert_chain(sys.argv[1], sys.argv[2])
    with ThreadingHTTPServer(("127.0.0.1", int(sys.argv[4])), RpcTlsProxy) as server:
        server.socket = tls.wrap_socket(server.socket, server_side=True)
        server.serve_forever()

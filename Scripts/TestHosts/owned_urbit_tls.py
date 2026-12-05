"""Publish only the owned Contacts fixture over private, certificate-checked HTTPS."""
import contextlib
import http.client
import ipaddress
import json
import os
from pathlib import Path
import re
import select
import signal
import ssl
import subprocess
import sys
import tempfile
import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import urlencode


PAGE_IDS = ('0v1', '0v2', '0v3')
PATHS = {cid: '/~/scry/contacts/v1/book/id/' + cid + '.json' for cid in PAGE_IDS}
LOGIN = '/~/login'
RESPONSE_LIMIT = 65536


class ContactsBridge(BaseHTTPRequestHandler):
    def log_message(self, *_args):
        # Native cookies and bodies are deliberately absent from runner logs.
        return

    def do_GET(self):
        if self.path not in PATHS.values():
            self.send_error(404)
            return
        cookie = self.headers.get('Cookie')
        if cookie and not re.fullmatch(r'urbauth-~zod=0v[0-9a-v.]{1,254}', cookie):
            self.send_error(403)
            return
        self.forward('GET', headers={'Cookie': cookie} if cookie else {})

    def do_POST(self):
        if self.path != LOGIN or self.headers.get('Content-Type') != 'application/x-www-form-urlencoded':
            self.send_error(404)
            return
        size = self.headers.get('Content-Length', '')
        if not re.fullmatch(r'[1-9][0-9]{0,2}', size) or int(size) > 256:
            self.send_error(400)
            return
        body = self.rfile.read(int(size))
        if len(body) != int(size) or not re.fullmatch(br'password=[a-z-]{8,128}', body):
            self.send_error(400)
            return
        self.forward('POST', body, {'Content-Type': 'application/x-www-form-urlencoded'})

    def forward(self, method, body=None, headers=None):
        client = http.client.HTTPConnection('127.0.0.1', 80, timeout=5)
        try:
            client.request(method, self.path, body=body, headers=headers or {})
            response = client.getresponse()
            payload = response.read(RESPONSE_LIMIT + 1)
            if len(payload) > RESPONSE_LIMIT:
                self.send_error(502)
                return
            self.send_response(response.status)
            self.send_header('Content-Type', response.getheader('Content-Type', 'application/octet-stream'))
            if method == 'POST':
                for name, value in response.getheaders():
                    if name.lower() == 'set-cookie':
                        self.send_header('Set-Cookie', value)
            self.send_header('Content-Length', str(len(payload)))
            self.end_headers()
            self.wfile.write(payload)
        finally:
            client.close()


def serve(host, cert, key):
    address = ipaddress.IPv4Address(host)
    if not address.is_private or address.is_loopback or address.is_unspecified:
        raise ValueError('Expected the private address of the owned ship network.')
    tls = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
    tls.minimum_version = ssl.TLSVersion.TLSv1_2
    tls.load_cert_chain(cert, key)
    with ThreadingHTTPServer((host, 0), ContactsBridge) as server:
        server.socket = tls.wrap_socket(server.socket, server_side=True)
        thread = threading.Thread(target=server.serve_forever, daemon=True)
        thread.start()
        print(server.server_port, flush=True)
        try:
            sys.stdin.read(1)
        finally:
            server.shutdown()
            thread.join(timeout=5)


@contextlib.contextmanager
def owned_contacts_https(context):
    host = context['private_http_address']()
    with tempfile.TemporaryDirectory(prefix='oasis-urbit-tls-', dir=os.environ['RUNNER_TEMP']) as folder:
        state = Path(folder)
        cert, key = state / 'cert.pem', state / 'key.pem'
        subprocess.run(['openssl', 'req', '-x509', '-newkey', 'rsa:2048', '-nodes', '-days', '1',
                        '-subj', '/CN=' + host, '-addext', 'subjectAltName=IP:' + host,
                        '-keyout', str(key), '-out', str(cert)], check=True, timeout=20,
                       stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        key.chmod(0o600)
        command = context['http_command']([sys.executable, '-B', str(Path(__file__).resolve()),
                                           'serve', host, str(cert), str(key)])
        with subprocess.Popen(command, stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                              stderr=subprocess.DEVNULL, text=True, start_new_session=True) as child:
            try:
                readable, _, _ = select.select([child.stdout], [], [], 10)
                port = child.stdout.readline().strip() if readable else ''
                if not port.isdecimal() or not 1024 <= int(port) <= 65535 or child.poll() is not None:
                    raise RuntimeError('Owned Urbit HTTPS bridge did not start.')
                yield host, port, cert
            finally:
                child.stdin.close()
                try:
                    stopped = child.wait(timeout=15)
                except subprocess.TimeoutExpired:
                    with contextlib.suppress(ProcessLookupError):
                        os.killpg(child.pid, signal.SIGKILL)
                    child.wait(timeout=5)
                    raise RuntimeError('Owned Urbit HTTPS bridge shutdown deadline exceeded.') from None
                if stopped != 0:
                    raise RuntimeError('Owned Urbit HTTPS bridge did not stop cleanly.')


def qualify_contacts_https(context, code):
    with owned_contacts_https(context) as (host, port, certificate):
        executable = [sys.executable, '-B', str(Path(__file__).resolve()), 'probe',
                      host, port, str(certificate)]
        result = subprocess.run(context['http_command'](executable), input=code,
                                capture_output=True, text=True, timeout=45)
        if result.returncode != 0:
            raise RuntimeError('Owned Urbit HTTPS probe failed certificate, login or exact page validation.')
        proof = json.loads(result.stdout)
        if proof != {'verifiedCertificate': True, 'fullCount': 3, 'subsetCount': 2,
                      'anonymousDenied': True, 'unlistedPathDenied': True}:
            raise RuntimeError('Owned Urbit HTTPS evidence differs.')
        return proof


def probe(host, port, certificate, *, token_only=False):
    code = sys.stdin.read(129)
    if not re.fullmatch(r'[a-z-]{8,128}', code):
        raise ValueError('Expected the owned native fixture login code.')
    trust = ssl.create_default_context(cafile=certificate)

    def request(conn, method, route, body=None, headers=None):
        try:
            conn.request(method, route, body=body, headers=headers or {})
            response = conn.getresponse()
            payload = response.read(RESPONSE_LIMIT + 1)
            if len(payload) > RESPONSE_LIMIT:
                raise ValueError('Urbit HTTPS payload exceeded its bound.')
            return response.status, response.getheaders(), payload
        finally:
            conn.close()

    def https(method, route, body=None, headers=None):
        return request(http.client.HTTPSConnection(host, port, context=trust, timeout=5),
                       method, route, body, headers)

    denied, _, _ = https('GET', PATHS[PAGE_IDS[0]])
    missing, _, _ = https('GET', '/~/scry/contacts/v1/book/id/0v9.json')
    status, headers, _ = https('POST', LOGIN, urlencode({'password': code}),
                               {'Content-Type': 'application/x-www-form-urlencoded'})
    cookies = [value.split(';', 1)[0] for key, value in headers if key.lower() == 'set-cookie'
               and value.startswith('urbauth-~zod=')]
    if denied not in (401, 403) or missing != 404 or status != 200 or len(cookies) != 1:
        raise ValueError('Native HTTPS identity controls differ.')
    if token_only:
        print(cookies[0].split('=', 1)[1])
        return
    for ids in (PAGE_IDS, ('0v1', '0v3')):
        for cid in ids:
            native = http.client.HTTPConnection('127.0.0.1', 80, timeout=5)
            native_status, _, native_body = request(native, 'GET', PATHS[cid], headers={'Cookie': cookies[0]})
            tls_status, _, tls_body = https('GET', PATHS[cid], headers={'Cookie': cookies[0]})
            if native_status != 200 or tls_status != 200 or tls_body != native_body or not json.loads(tls_body):
                raise ValueError('Authenticated HTTPS did not preserve an exact native page.')
    print(json.dumps(dict(verifiedCertificate=True, fullCount=3, subsetCount=2,
                          anonymousDenied=True, unlistedPathDenied=True)))


if __name__ == '__main__':
    if len(sys.argv) != 5 or os.environ.get('GITHUB_ACTIONS') != 'true':
        raise SystemExit('Owned runner inputs are required.')
    if sys.argv[1] == 'serve':
        serve(*sys.argv[2:])
    elif sys.argv[1] in ('probe', 'token'):
        probe(sys.argv[2], int(sys.argv[3]), sys.argv[4], token_only=sys.argv[1] == 'token')
    else:
        raise SystemExit('Unknown owned HTTPS action.')

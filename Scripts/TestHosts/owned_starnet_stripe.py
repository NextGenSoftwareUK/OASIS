"""Owned Stripe Sandbox webhook delivery using the official pinned Stripe CLI."""
import hashlib
import hmac
import http.client
import http.server
import io
import json
import os
from pathlib import Path
import re
import subprocess
import tarfile
import threading
from urllib.parse import urlparse
from urllib.request import Request, urlopen
from uuid import UUID


CLI_URL = 'https://github.com/stripe/stripe-cli/releases/download/v1.57.0/stripe_1.57.0_linux_x86_64.tar.gz'
CLI_SHA256 = '6928521fa1cdffa49948c4aafc56283642b0d8b822ce75db1023686dc6a22458'
EVENT_TYPES = (
    'checkout.session.completed', 'checkout.session.expired',
    'customer.subscription.created', 'customer.subscription.updated', 'customer.subscription.deleted',
)


def applied_receipt(event_type, status, receipt):
    # WEB4 also acknowledges deliberately ignored events with HTTP 200.
    if (event_type not in EVENT_TYPES or status != 200 or not isinstance(receipt, dict)
            or receipt.get('processed') is not True):
        return False
    if event_type == 'checkout.session.expired':
        return receipt.get('diag') == 'checkout_expiry_recorded'
    return receipt.get('diag') in ('applied', 'already_applied')


def rejection_category(status, receipt):
    # Never emit WEB4 messages, provider payloads, signing headers or event IDs.
    if isinstance(receipt, dict) and receipt.get('code', receipt.get('Code')) == 'INVALID_STRIPE_WEBHOOK':
        message = str(receipt.get('message', receipt.get('Message', ''))).lower()
        if 'api version' in message or 'api_version' in message:
            return 'api-version'
        if 'signature' in message:
            return 'signature'
        return 'invalid-event'
    return 'http-' + str(status)


def event_release_date(body):
    # Called only for an owned event after WEB4 rejects its API version.
    # Expose only the public release date, never arbitrary provider strings.
    version = json.loads(body).get('api_version')
    if isinstance(version, str) and re.fullmatch(r'20[0-9]{2}-[01][0-9]-[0-3][0-9](?:[.][a-z]{1,24})?', version):
        return version[:10]
    return 'unknown'


def owned_event(body, owners_path, database_name):
    try:
        event = json.loads(body)
        owners = json.loads(owners_path.read_text())
        resource = event['data']['object']
        metadata = resource['metadata']
        avatar_id = metadata['avatar_id']
        valid_owner = isinstance(owners, list) and isinstance(avatar_id, str) and UUID(avatar_id) in {UUID(owner) for owner in owners}
        event_type = event['type']
        if (valid_owner and event.get('livemode') is False and resource.get('livemode') is False
                and event_type in EVENT_TYPES and metadata.get('oasis_ledger_scope') == database_name
                and metadata.get('plan_id') in ('bronze', 'silver', 'gold')):
            return event_type
    except (TypeError, ValueError, KeyError, OSError):
        pass
    return None


class OwnedStripeWebhook:
    def __init__(self, directory, key, marker):
        if os.environ.get('GITHUB_ACTIONS') != 'true' or not re.fullmatch(r'(?:sk|rk)_test_[A-Za-z0-9]+', key):
            raise RuntimeError('The webhook listener requires a protected Stripe Sandbox key and owned CI.')
        self.directory = Path(directory) / 'stripe-webhook'
        self.directory.mkdir(mode=0o700)
        self.cli = self.directory / 'stripe'
        self.owners_path = self.directory / 'owners.json'
        self.server = self.process = self.server_thread = self.reader_thread = None
        self.lock = threading.Lock()
        self.ready = threading.Event()
        self.accepted = {}
        self.ignored = 0
        self.rejected = 0
        self.rejections = {}
        self.mismatched_versions = set()
        self.stopped = False
        self._env = {name: os.environ[name] for name in ('PATH', 'HOME', 'LANG', 'SSL_CERT_FILE', 'SSL_CERT_DIR')
                     if name in os.environ}
        self._env.update(STRIPE_API_KEY=key, STRIPE_DEVICE_NAME=marker,
                         XDG_CONFIG_HOME=str(self.directory), XDG_CACHE_HOME=str(self.directory))
        self._install_cli()
        try:
            receipt = subprocess.run(self._command() + ['listen', '--print-secret'],
                                     env=self._env, cwd=self.directory, capture_output=True,
                                     check=True, text=True, timeout=45)
            secret = receipt.stdout.strip()
            if not re.fullmatch(r'whsec_[A-Za-z0-9]+', secret):
                raise RuntimeError('Stripe Sandbox listener returned an invalid signing secret.')
            self.signing_secret = secret
        except (subprocess.SubprocessError, OSError):
            raise RuntimeError('Stripe CLI could not obtain the Sandbox webhook signing secret.') from None

    def _command(self):
        return [str(self.cli), '--color', 'off', '--config', str(self.directory / 'config.toml')]

    def _install_cli(self):
        try:
            request = Request(CLI_URL, headers={'User-Agent': 'OASIS-STARNET-Sandbox-CI'})
            with urlopen(request, timeout=45) as response:
                archive = response.read(20 * 1024 * 1024 + 1)
            if len(archive) > 20 * 1024 * 1024 or hashlib.sha256(archive).hexdigest() != CLI_SHA256:
                raise RuntimeError('The Stripe CLI release archive did not match its pinned digest.')
            with tarfile.open(fileobj=io.BytesIO(archive), mode='r:gz') as tar:
                binaries = [member for member in tar.getmembers()
                            if member.isfile() and Path(member.name).name == 'stripe']
                if len(binaries) != 1 or binaries[0].size > 64 * 1024 * 1024:
                    raise RuntimeError('The pinned Stripe CLI archive has an unexpected format.')
                with tar.extractfile(binaries[0]) as binary:
                    self.cli.write_bytes(binary.read())
            self.cli.chmod(0o700)
        except (OSError, tarfile.TarError):
            raise RuntimeError('The official pinned Stripe CLI could not be installed.') from None

    def start(self, web4_origin, database_name):
        target = urlparse(web4_origin)
        if target.scheme != 'http' or target.hostname != '127.0.0.1' or not target.port:
            raise RuntimeError('The Stripe listener may forward only to the owned WEB4 loopback bridge.')
        owner = self

        class Handler(http.server.BaseHTTPRequestHandler):
            def log_message(self, *args):
                return

            def do_POST(self):
                try:
                    size = int(self.headers.get('Content-Length', '0'))
                except ValueError:
                    size = 0
                if self.path != '/stripe-webhook' or not 0 < size <= 2 * 1024 * 1024:
                    self.send_error(400)
                    return
                body = self.rfile.read(size)
                signature = self.headers.get('Stripe-Signature')
                event_type = owned_event(body, owner.owners_path, database_name)
                if not event_type:
                    with owner.lock:
                        owner.ignored += 1
                    self.send_response(200)
                    self.end_headers()
                    return
                if not signature:
                    self.send_error(400)
                    return
                connection = http.client.HTTPConnection('127.0.0.1', target.port, timeout=45)
                try:
                    connection.request('POST', '/api/subscription/webhooks/stripe', body=body,
                                       headers={'Content-Type': 'application/json', 'Stripe-Signature': signature})
                    response = connection.getresponse()
                    response_body = response.read(65537)
                    receipt = json.loads(response_body) if len(response_body) <= 65536 else None
                    accepted = applied_receipt(event_type, response.status, receipt)
                    with owner.lock:
                        if accepted:
                            owner.accepted[event_type] = owner.accepted.get(event_type, 0) + 1
                        else:
                            owner.rejected += 1
                            reason = rejection_category(response.status, receipt)
                            if reason == 'api-version':
                                owner.mismatched_versions.add(event_release_date(body))
                            owner.rejections[reason] = owner.rejections.get(reason, 0) + 1
                    self.send_response(200 if accepted else 502)
                    self.end_headers()
                except (OSError, ValueError, http.client.HTTPException):
                    with owner.lock:
                        owner.rejected += 1
                        owner.rejections['transport-or-json'] = owner.rejections.get('transport-or-json', 0) + 1
                    self.send_error(502)
                finally:
                    connection.close()

        self.server = http.server.ThreadingHTTPServer(('127.0.0.1', 0), Handler)
        self.server.daemon_threads = True
        self.server_thread = threading.Thread(target=self.server.serve_forever, daemon=True)
        self.server_thread.start()
        forward = 'http://127.0.0.1:' + str(self.server.server_port) + '/stripe-webhook'
        self.process = subprocess.Popen(self._command() + [
            'listen', '--events', ','.join(EVENT_TYPES), '--events-from', '@self', '--forward-to', forward,
        ], cwd=self.directory, env=self._env, stdout=subprocess.PIPE,
           stderr=subprocess.STDOUT, text=True, bufsize=1)

        def read_status():
            for line in self.process.stdout:
                match = re.search(r'whsec_[A-Za-z0-9]+', line)
                if 'Ready!' in line and match and hmac.compare_digest(match.group(), self.signing_secret):
                    self.ready.set()

        self.reader_thread = threading.Thread(target=read_status, daemon=True)
        self.reader_thread.start()
        if not self.ready.wait(timeout=45) or self.process.poll() is not None:
            self.close()
            raise RuntimeError('The real Stripe Sandbox webhook listener did not become ready.')

    def proof(self):
        with self.lock:
            return {'ready': self.ready.is_set(), 'stopped': self.stopped, 'acceptedEvents': dict(self.accepted),
                    'ignoredEvents': self.ignored, 'rejectedEvents': self.rejected,
                    'rejectionCategories': dict(self.rejections),
                    'mismatchedApiReleaseDates': sorted(self.mismatched_versions)}

    def close(self):
        if self.stopped:
            return
        if self.process and self.process.poll() is None:
            self.process.terminate()
            try:
                self.process.wait(timeout=10)
            except subprocess.TimeoutExpired:
                self.process.kill()
                self.process.wait(timeout=5)
        if self.server:
            self.server.shutdown()
            self.server.server_close()
        if self.reader_thread:
            self.reader_thread.join(timeout=5)
        if self.server_thread:
            self.server_thread.join(timeout=5)
        self.stopped = True

    def __enter__(self):
        return self

    def __exit__(self, *_):
        self.close()

"""Unit tests for the STARNET seed: seed-file rules and the create/publish/skip logic.

The HTTP stand-in here only records calls so the client logic can be checked; the real
WEB5 API is exercised by the integration harness (.github/workflows/starnet-seed.yml).
"""
import json
import sys
import threading
import unittest
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from uuid import uuid4

sys.path.insert(0, str(Path(__file__).resolve().parent))
import starnet_seed as s  # noqa: E402

REPO = Path(__file__).resolve().parents[2]


class FakeStar:
    def __init__(self):
        self.store = {}
        self.calls = []

    def handle(self, method, path, body):
        self.calls.append((method, path))
        parts = path.strip('/').split('/')
        if path == '/api/avatar/authenticate':
            if body.get('password') != 'pw':
                return {'isError': True, 'message': 'bad credentials'}
            return {'isError': False, 'result': {'result': {'jwtToken': 'tok'}}}
        kind = parts[1]
        items = self.store.setdefault(kind, [])
        if method == 'GET' and len(parts) == 2:
            return {'isError': False, 'result': items}
        if method == 'POST' and parts[2] == 'create':
            entry = {'id': str(uuid4()), 'name': body['name'], 'starnetdna': {'publishedOnSTARNET': False}}
            items.append(entry)
            return {'isError': False, 'result': entry}
        if method == 'POST' and parts[3] == 'publish':
            for entry in items:
                if entry['id'] == parts[2]:
                    entry['starnetdna']['publishedOnSTARNET'] = True
                    return {'isError': False, 'result': entry}
        return {'isError': True, 'message': 'unknown route ' + path}


class Server:
    def __init__(self, fake):
        outer = fake

        class Handler(BaseHTTPRequestHandler):
            def _do(self):
                length = int(self.headers.get('Content-Length') or 0)
                body = json.loads(self.rfile.read(length) or b'{}')
                if self.path != '/api/avatar/authenticate' and self.headers.get('Authorization') != 'Bearer tok':
                    self.send_response(401)
                    self.end_headers()
                    return
                out = json.dumps(outer.handle(self.command, self.path, body)).encode()
                self.send_response(200)
                self.send_header('Content-Type', 'application/json')
                self.end_headers()
                self.wfile.write(out)

            do_GET = do_POST = _do

            def log_message(self, *_):
                pass

        self.httpd = ThreadingHTTPServer(('127.0.0.1', 0), Handler)
        self.url = 'http://127.0.0.1:%d' % self.httpd.server_address[1]
        self.thread = threading.Thread(target=self.httpd.serve_forever)

    def __enter__(self):
        self.thread.start()
        return self

    def __exit__(self, *_):
        self.httpd.shutdown()
        self.httpd.server_close()


def quiet(*_):
    pass


class SeedFileTests(unittest.TestCase):
    def setUp(self):
        self.data = s.load_seed(s.DEFAULT_SEED)
        self.kinds = {k['kind']: k for k in self.data['kinds']}

    def names(self, kind):
        return {i['name'] for i in self.kinds[kind]['items']}

    def test_runtimes_present(self):
        self.assertTrue({'OASIS Runtime', 'STAR Runtime', 'Edge Runtime'} <= self.names('runtimes'))

    def test_every_ogame_folder_is_seeded(self):
        folders = {p.name for p in (REPO / 'OASIS Omniverse' / 'OGames').iterdir() if p.is_dir()}
        self.assertTrue(folders, 'OGames folder not found')
        self.assertEqual(set(), folders - self.names('games'))

    def test_our_world_present(self):
        self.assertIn('Our World', self.names('games'))

    def test_quests_reference_seeded_games(self):
        games = self.names('games')
        for quest in self.kinds['quests']['items']:
            self.assertIn(quest['gameSource'], games)
            self.assertTrue(quest['objectives'])

    def test_rejects_duplicates(self):
        bad = {'schemaVersion': 1, 'kinds': [{'kind': 'games', 'items': [
            {'name': 'A', 'description': 'x'}, {'name': 'a', 'description': 'y'}]}]}
        path = Path(self._testMethodName + '.json')
        path.write_text(json.dumps(bad))
        try:
            with self.assertRaises(s.SeedError):
                s.load_seed(path)
        finally:
            path.unlink()


class HelperTests(unittest.TestCase):
    def test_find_token_nested(self):
        self.assertEqual('t', s.find_token({'result': [{'avatar': {'JwtToken': 't'}}]}))
        self.assertIsNone(s.find_token({'result': {}}))

    def test_is_published(self):
        self.assertTrue(s.is_published({'starnetdna': {'publishedOnSTARNET': True}}))
        self.assertFalse(s.is_published({'starnetdna': {'publishedOnSTARNET': False}}))

    def test_quest_body(self):
        body = s.create_body({'createMode': 'quest'}, {'name': 'q', 'description': 'd', 'objectives': [1]})
        self.assertEqual([1], body['objectives'])
        self.assertNotIn('holonSubType', body)

    def test_live_needs_approval(self):
        with self.assertRaises(SystemExit):
            s.main(['--env', 'live', '--dry-run'])


class SeedRunTests(unittest.TestCase):
    def run_seed(self, fake, **kwargs):
        with Server(fake) as server:
            client = s.StarClient(server.url, log=quiet)
            client.authenticate('u', 'pw')
            return s.seed(client, s.load_seed(s.DEFAULT_SEED), log=quiet, **kwargs)

    def test_first_run_creates_second_run_changes_nothing(self):
        fake = FakeStar()
        first = self.run_seed(fake)
        self.assertTrue(first)
        self.assertTrue(all(r['action'] == 'created and published' for r in first))
        before = len(fake.calls)
        second = self.run_seed(fake)
        self.assertEqual([], s.changed(second))
        writes = [c for c in fake.calls[before:] if c[0] == 'POST' and 'authenticate' not in c[1]]
        self.assertEqual([], writes)
        self.assertEqual(len(first), sum(len(v) for v in fake.store.values()))

    def test_unpublished_entry_is_published_not_duplicated(self):
        fake = FakeStar()
        fake.store['games'] = [{'id': 'g1', 'name': 'odoom', 'starnetdna': {'publishedOnSTARNET': False}}]
        report = self.run_seed(fake, only={'games'})
        row = next(r for r in report if r['name'] == 'ODOOM')
        self.assertEqual('published (existed unpublished)', row['action'])
        self.assertEqual(1, sum(1 for g in fake.store['games'] if g['name'].lower() == 'odoom'))

    def test_dry_run_writes_nothing(self):
        fake = FakeStar()
        report = self.run_seed(fake, dry_run=True)
        self.assertTrue(all(r['action'].startswith('would') for r in report))
        self.assertFalse(any(m == 'POST' and 'authenticate' not in p for m, p in fake.calls))

    def test_bad_password_fails(self):
        with Server(FakeStar()) as server:
            with self.assertRaises(s.SeedError):
                s.StarClient(server.url, log=quiet).authenticate('u', 'nope')


if __name__ == '__main__':
    unittest.main()

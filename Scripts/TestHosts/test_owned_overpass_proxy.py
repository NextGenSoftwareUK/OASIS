import socket
import unittest
from owned_overpass_proxy import OwnedOverpassProxy

class OwnedCatalogueBoundaryTest(unittest.TestCase):
    def test_pinata_gateway_is_exact_and_isolated(self):
        url = 'https://fixture.mypinata.cloud'
        with self.assertRaises(ValueError):
            OwnedOverpassProxy('127.0.0.1', pinata_gateway=url)
        for bad in (url + '.example.org', url + ':443', url + '/path', 'https://user@fixture.mypinata.cloud'):
            with self.assertRaises(RuntimeError):
                OwnedOverpassProxy('127.0.0.1', pinata_test=True, pinata_gateway=bad)
        with OwnedOverpassProxy('127.0.0.1', pinata_test=True, pinata_gateway=url) as proxy:
            self.assertEqual(['api.pinata.cloud:443', 'fixture.mypinata.cloud:443'], proxy.proof()['allowedHosts'])
            proxy.admit('127.0.0.1')
            for host in ('other.mypinata.cloud', 'gateway.pinata.cloud'):
                with socket.create_connection(proxy.server.server_address, timeout=2) as stream:
                    stream.sendall(f'CONNECT {host}:443 HTTP/1.1\r\nHost: {host}:443\r\n\r\n'.encode())
                    self.assertIn(b' 403 ', stream.recv(4096).split(b'\r\n')[0])
            self.assertEqual(0, proxy.proof()['connections'])

    def test_unadmitted_client_and_other_targets_never_open_upstream(self):
        proxy = OwnedOverpassProxy('127.0.0.1')
        def refused(target):
            with socket.create_connection(proxy.server.server_address, timeout=2) as stream:
                stream.sendall(('CONNECT '+target+' HTTP/1.1\r\nHost: '+target+'\r\n\r\n').encode())
                self.assertIn(b' 403 ', stream.recv(4096).split(b'\r\n')[0])
        with proxy:
            refused('overpass-api.de:443')
            proxy.admit('127.0.0.1')
            for target in ('example.com:443','overpass-api.de:80','cluster.mongodb.net:27017'):
                refused(target)
            self.assertEqual(0, proxy.proof()['connections'])
            self.assertEqual(4, proxy.proof()['deniedConnections'])
        self.assertTrue(proxy.proof()['proxyStopped'])

        self.assertEqual(0, proxy.proof()['activeTunnels'])

    def test_public_boundary_admits_only_the_selected_owned_client_and_catalogues(self):
        with OwnedOverpassProxy('127.0.0.1', public_providers=('TelosOASIS', 'StellarOASIS', 'XRPLOASIS')) as proxy:
            def refuse(host):
                with socket.create_connection(proxy.server.server_address, timeout=2) as stream:
                    stream.sendall(f'CONNECT {host} HTTP/1.1\r\nHost: {host}\r\n\r\n'.encode())
                    self.assertIn(b' 403 ', stream.recv(4096).split(b'\r\n')[0])
            refuse('rpc.telos.net:443')
            refuse('horizon.stellar.org:443')
            refuse('s2.ripple.com:51234')
            proxy.admit('127.0.0.1')
            for host in ('vaulta.greymass.com:443', 'toncenter.com:443', 'rpc.telos.net:80',
                         'overpass-api.de:443', '127.0.0.1:443', 's2.ripple.com:443'):
                refuse(host)
            self.assertEqual(['rpc.telos.net:443', 'horizon.stellar.org:443', 's2.ripple.com:51234'],
                             proxy.proof()['allowedHosts'])
            self.assertEqual(0, proxy.proof()['connections'])
            self.assertEqual(9, proxy.proof()['deniedConnections'])
        self.assertTrue(proxy.proof()['proxyStopped'])

        with OwnedOverpassProxy('127.0.0.1', public_providers=('AlgorandOASIS',)) as algorand:
            self.assertEqual(['mainnet-api.algonode.cloud:443', 'mainnet-idx.algonode.cloud:443'],
                             algorand.proof()['allowedHosts'])
            self.assertEqual(0, algorand.proof()['connections'])

    def test_chromium_push_relay_refuses_other_hosts_and_unadmitted_clients(self):
        with self.assertRaises(ValueError):
            OwnedOverpassProxy('127.0.0.1', chromium_push=True, public_providers=('TelosOASIS',))

        with OwnedOverpassProxy('127.0.0.1', chromium_push=True) as proxy:
            def refuse(target):
                with socket.create_connection(proxy.server.server_address, timeout=2) as stream:
                    stream.sendall(f'CONNECT {target} HTTP/1.1\r\nHost: {target}\r\n\r\n'.encode())
                    self.assertIn(b' 403 ', stream.recv(4096).split(b'\r\n')[0])

            refuse('fcm.googleapis.com:443')
            proxy.admit('127.0.0.1')
            for target in ('fcm.googleapis.com:80', 'overpass-api.de:443', 'api.stripe.com:443', '127.0.0.1:443'):
                refuse(target)

            proof = proxy.proof()
            self.assertEqual('fcm.googleapis.com:443', proof['allowedHost'])
            self.assertEqual(0, proof['connections'])
            self.assertEqual(0, proof['ciphertextBytes'])
            self.assertEqual(5, proof['deniedConnections'])

        self.assertTrue(proxy.proof()['proxyStopped'])
        self.assertEqual(0, proxy.proof()['activeTunnels'])


    def test_stripe_sandbox_relay_has_only_the_reviewed_provider_destination(self):
        for mode in ({'chromium_push': True}, {'public_providers': ('TelosOASIS',)}):
            with self.assertRaises(ValueError):
                OwnedOverpassProxy('127.0.0.1', stripe_sandbox=True, **mode)

        with OwnedOverpassProxy('127.0.0.1', stripe_sandbox=True) as proxy:
            def refuse(target):
                with socket.create_connection(proxy.server.server_address, timeout=2) as stream:
                    stream.sendall(f'CONNECT {target} HTTP/1.1\r\nHost: {target}\r\n\r\n'.encode())
                    self.assertIn(b' 403 ', stream.recv(4096).split(b'\r\n')[0])

            refuse('api.stripe.com:443')
            proxy.admit('127.0.0.1')
            for target in ('api.stripe.com:80', 'fcm.googleapis.com:443', 'example.com:443', '127.0.0.1:443'):
                refuse(target)

            proof = proxy.proof()
            self.assertEqual('api.stripe.com:443', proof['allowedHost'])
            self.assertEqual(0, proof['connections'])
            self.assertEqual(5, proof['deniedConnections'])
            self.assertEqual(64, proof['maximumConnections'])

        self.assertTrue(proxy.proof()['proxyStopped'])
        self.assertEqual(0, proxy.proof()['activeTunnels'])


    def test_resend_test_relay_has_only_the_simulated_email_provider_destination(self):
        for mode in ({'chromium_push': True}, {'stripe_sandbox': True}, {'public_providers': ('TelosOASIS',)}):
            with self.assertRaises(ValueError):
                OwnedOverpassProxy('127.0.0.1', resend_test=True, **mode)
        with OwnedOverpassProxy('127.0.0.1', resend_test=True) as proxy:
            self.assertEqual('api.resend.com:443', proxy.proof()['allowedHost'])
            self.assertEqual(4, proxy.proof()['maximumConnections'])
            for target in ('api.resend.com:443', 'api.resend.com:80', 'api.stripe.com:443'):
                if target == 'api.resend.com:80':
                    proxy.admit('127.0.0.1')
                with socket.create_connection(proxy.server.server_address, timeout=2) as stream:
                    stream.sendall(f'CONNECT {target} HTTP/1.1\r\nHost: {target}\r\n\r\n'.encode())
                    self.assertIn(b' 403 ', stream.recv(4096).split(b'\r\n')[0])
            self.assertEqual(0, proxy.proof()['connections'])
        self.assertTrue(proxy.proof()['proxyStopped'])


    def test_pinata_fixture_relay_is_restricted_to_exact_pinning_api_and_gateway(self):
        for mode in ({'chromium_push': True}, {'stripe_sandbox': True}, {'resend_test': True}, {'public_providers': ('PinataOASIS',)}):
            with self.assertRaises(ValueError):
                OwnedOverpassProxy('127.0.0.1', pinata_test=True, **mode)
        with OwnedOverpassProxy('127.0.0.1', pinata_test=True) as proxy:
            self.assertEqual(['api.pinata.cloud:443', 'gateway.pinata.cloud:443'], proxy.proof()['allowedHosts'])
            proxy.admit('127.0.0.1')
            for target in ('api.pinata.cloud:80', 'api.stripe.com:443', 'ipfs.io:443'):
                with socket.create_connection(proxy.server.server_address, timeout=2) as stream:
                    stream.sendall(f'CONNECT {target} HTTP/1.1\r\nHost: {target}\r\n\r\n'.encode())
                    self.assertIn(b' 403 ', stream.recv(4096).split(b'\r\n')[0])
            self.assertEqual(0, proxy.proof()['connections'])
        self.assertTrue(proxy.proof()['proxyStopped'])

if __name__ == '__main__': unittest.main()

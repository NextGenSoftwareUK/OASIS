import socket
import unittest
from owned_overpass_proxy import OwnedOverpassProxy

class OwnedCatalogueBoundaryTest(unittest.TestCase):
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
        with OwnedOverpassProxy('127.0.0.1', catalogue='sandbox-public') as proxy:
            def refuse(host):
                with socket.create_connection(proxy.server.server_address, timeout=2) as stream:
                    stream.sendall(f'CONNECT {host} HTTP/1.1\r\nHost: {host}\r\n\r\n'.encode())
                    self.assertIn(b' 403 ', stream.recv(4096).split(b'\r\n')[0])
            refuse('vaulta.greymass.com:443')
            refuse('toncenter.com:443')
            refuse('mainnet.mirrornode.hedera.com:443')
            refuse('rpc.telos.net:443')
            proxy.admit('127.0.0.1')
            for host in ('vaulta.greymass.com:80', 'toncenter.com:80', 'overpass-api.de:443', '127.0.0.1:443'):
                refuse(host)
            self.assertEqual(['vaulta.greymass.com:443', 'toncenter.com:443', 'mainnet.mirrornode.hedera.com:443',
                              'rpc.telos.net:443'],
                             proxy.proof()['allowedHosts'])
            self.assertEqual(0, proxy.proof()['connections'])
            self.assertEqual(8, proxy.proof()['deniedConnections'])
        self.assertTrue(proxy.proof()['proxyStopped'])

if __name__ == '__main__': unittest.main()

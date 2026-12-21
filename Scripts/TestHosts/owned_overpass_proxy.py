"""Owned CONNECT bridge for a bounded real public catalogue check.

Mongo/API containers remain on the existing internal network. This bridge never
forwards plaintext HTTP or a destination outside the selected catalogue.
"""
import http.server
import ipaddress
import select
import socket
import threading
import time


class OwnedOverpassProxy:
    def __init__(self, gateway, *, public_providers=(), chromium_push=False, stripe_sandbox=False, resend_test=False, pinata_test=False, pinata_gateway=None):
        if not ipaddress.ip_address(gateway).is_private:
            raise ValueError('Owned Docker gateway must be private.')
        public_hosts = {
            'EOSIOOASIS': ('vaulta.greymass.com:443',),
            'TONOASIS': ('toncenter.com:443',),
            'HashgraphOASIS': ('mainnet.mirrornode.hedera.com:443',),
            'TelosOASIS': ('rpc.telos.net:443',),
            'StellarOASIS': ('horizon.stellar.org:443',),
            'AlgorandOASIS': ('mainnet-api.algonode.cloud:443', 'mainnet-idx.algonode.cloud:443'),
            'BitcoinOASIS': ('blockstream.info:443',),
            'ArweaveOASIS': ('arweave.net:443',),
            'ZcashOASIS': ('api.zecblock.com:443',),
            'RadixOASIS': ('mainnet.radixdlt.com:443',),
            'ActivityPubOASIS': ('mastodon.social:443',),
            'XRPLOASIS': ('s2.ripple.com:51234',),
            'AptosOASIS': ('api.mainnet.aptoslabs.com:443',),
            'CardanoOASIS': ('api.koios.rest:443',),
            'StarknetOASIS': ('starknet-rpc.publicnode.com:443',),
            'ElrondOASIS': ('api.multiversx.com:443',),
            'BlockStackOASIS': ('api.hiro.so:443',),
            'CelestiaOASIS': ('public-endpoint.celestia-mainnet.quiknode.pro:443',),
            'AkashOASIS': ('console-api.akash.network:443',),
            'FilecoinOASIS': ('api.node.glif.io:443',),
            'BittensorOASIS': ('bittensor-finney.api.onfinality.io:443',),
            'EclipseOASIS': ('mainnetbeta-rpc.eclipse.xyz:443',),
            'AbstractOASIS': ('api.mainnet.abs.xyz:443',),
            'ZkSyncOASIS': ('mainnet.era.zksync.io:443',),
            'SeiOASIS': ('evm-rpc.sei-apis.com:443',),
            'BerachainOASIS': ('rpc.berachain.com:443',),
            'StoryProtocolOASIS': ('mainnet.storyrpc.io:443',),
            'BlueSkyOASIS': ('public.api.bsky.app:443',),
            'MatrixOASIS': ('matrix.org:443',),
            'ENSOASIS': ('ethereum-rpc.publicnode.com:443',),
            'ChainLinkOASIS': ('eth.drpc.org:443',),
            'BlockscoutOASIS': ('eth.blockscout.com:443',),
            'ThreeFoldOASIS': ('gridproxy.grid.tf:443',),
            'NostrOASIS': ('relay.damus.io:443',),
            'ChainflipOASIS': ('chainflip-swap.chainflip.io:443',),
            'RitualOASIS': ('rpc.ritualfoundation.org:443',),
            'HyperlaneOASIS': ('explorer4.hasura.app:443',),
            'QuestDBOASIS': ('demo.questdb.io:443',),
            'WormholeOASIS': ('api.wormholescan.io:443',),
            'CloudinaryOASIS': ('res.cloudinary.com:443',),
            'OracleObjectStorageOASIS': ('objectstorage.us-phoenix-1.oraclecloud.com:443',),
            'MapLibreOASIS': ('demotiles.maplibre.org:443',),
            'SEEDSOASIS': ('mainnet.telos.net:443',),
            'PolygonIDOASIS': ('raw.githubusercontent.com:443',),
            'LayerZeroOASIS': ('eth.drpc.org:443', 'tenderly.rpc.polygon.community:443', 'arb1.arbitrum.io:443'),
            'WorldIDOASIS': ('worldchain-mainnet.g.alchemy.com:443',),
            'ReclaimProtocolOASIS': ('mainnet.base.org:443', 'arb1.arbitrum.io:443', 'rpc-mainnet.matic.quiknode.pro:443'),
            'LivepeerOASIS': ('arb1.arbitrum.io:443',),
            'PushProtocolOASIS': ('backend.epns.io:443',),
            'DiscordOASIS': ('discord.com:443',),
            'TheGraphOASIS': ('api.studio.thegraph.com:443',),
            'FlowOASIS': ('rest-mainnet.onflow.org:443',),
            'EASOASIS': ('easscan.org:443',),
            'SignProtocolOASIS': ('mainnet-rpc.sign.global:443',),
            'RoninOASIS': ('api.roninchain.com:443',),
            'AztecOASIS': ('aztec-mainnet.drpc.org:443',),
            'FarcasterOASIS': ('haatz.quilibrium.com:443',),
            'TenderlyOASIS': ('tenderly.rpc.polygon.community:443',),
            'LensOASIS': ('rpc.lens.xyz:443',),
            'zkPassOASIS': ('eth-sepolia.blockscout.com:443',),
            'GoldskyOASIS': ('api.goldsky.com:443',),
            'AlgoliaOASIS': ('latency-dsn.algolia.net:443',),
            'AzureStorageOASIS': ('azureopendatastorage.blob.core.windows.net:443',),
            'GoogleCloudOASIS': ('storage.googleapis.com:443',),
            'TigrisOASIS': ('small-sky-6309.fly.storage.tigris.dev:443',),
            'LoomOASIS': ('www.loom.com:443',),
            'QuickNodeOASIS': ('docs-demo.quiknode.pro:443',),
            'GelatoNetworkOASIS': ('mainnet.base.org:443',),
            'GitcoinPassportOASIS': ('mainnet.base.org:443',),
            'TelegramOASIS': ('t.me:443',),
            'SuiOASIS': ('graphql.mainnet.sui.io:443',),
            'SuiZkLoginOASIS': ('graphql.mainnet.sui.io:443',),
            'AlchemyOASIS': ('eth-mainnet.g.alchemy.com:443',),
            'LitProtocolOASIS': ('mainnet.base.org:443',),
            'ChainlinkFunctionsOASIS': ('ethereum-rpc.publicnode.com:443',),
            'LensV2OASIS': ('tenderly.rpc.polygon.community:443',),
            'ZkSyncSSOOASIS': ('sepolia.era.zksync.dev:443',),
            'SafeOASIS': ('api.safe.global:443',),
            'PinataOASIS': ('gateway.pinata.cloud:443',),
            'AWSS3OASIS': ('s3.us-east-1.amazonaws.com:443',),
            'ImmutableZkEVMOASIS': ('rpc.immutable.com:443',),
            'CosmosBlockChainOASIS': ('cosmoshub.api.kjnodes.com:443',),
            'PolkadotOASIS': ('rpc.polkadot.io:443',),
            'NEAROASIS': ('rpc.mainnet.fastnear.com:443',),
            'SolanaOASIS': ('api.mainnet-beta.solana.com:443',),
            'ScrollOASIS': ('scroll-rpc.publicnode.com:443',),
            'FantomOASIS': ('rpcapi.fantom.network:443',),
            'MonadOASIS': ('rpc3.monad.xyz:443',),
            'RootstockOASIS': ('public-node.rsk.co:443',),
            'BNBChainOASIS': ('bsc-dataseed.bnbchain.org:443',),
            'OptimismOASIS': ('optimism-rpc.publicnode.com:443',),
            'LineaOASIS': ('linea-rpc.publicnode.com:443',),
            'EthereumOASIS': ('eth.drpc.org:443',),
            'BaseOASIS': ('mainnet.base.org:443',),
            'AvalancheOASIS': ('api.avax.network:443',),
            'PolygonOASIS': ('polygon-bor-rpc.publicnode.com:443',),
            'ArbitrumOASIS': ('arbitrum-one-rpc.publicnode.com:443',),
            'CivicOASIS': ('polygon-bor-rpc.publicnode.com:443',),
            'TheSandboxOASIS': ('polygon-bor-rpc.publicnode.com:443',),
            'DecentralandOASIS': ('peer.decentraland.org:443',),
            'SubqueryOASIS': ('dict-tyk.subquery.network:443',),
            'SelfProtocolOASIS': ('forno.celo.org:443',),
            'HolonymOASIS': ('mainnet-rpc.sign.global:443',),
            'ProofOfHumanityOASIS': ('rpc.gnosischain.com:443', 'ethereum-rpc.publicnode.com:443'),
            'LayerZeroV2OASIS': ('scan.layerzero-api.com:443',),
            'StargateOASIS': ('scan.layerzero-api.com:443',),
            'deBridgeOASIS': ('stats-api.dln.trade:443',),
            'ConnextOASIS': ('eth.blockscout.com:443',),
            'SynapseOASIS': ('api.synapseprotocol.com:443',),
            'ENSOffchainOASIS': ('api.web3.bio:443',),
            'MidenOASIS': ('rpc.testnet.miden.io:443',),
            'EspressoSystemsOASIS': ('query.main.net.espresso.network:443',),
            'AxelarOASIS': ('rest.axelar.posthuman.digital:443',),
            'EigenLayerOASIS': ('ethereum-rpc.publicnode.com:443',),
            'FhenixOASIS': ('eth.drpc.org:443', 'ethereum-sepolia-rpc.publicnode.com:443',
                             'base-sepolia-rpc.publicnode.com:443'),
        }
        if len(set(public_providers)) != len(public_providers) or any(p not in public_hosts for p in public_providers):
            raise ValueError('Choose distinct reviewed public catalogues.')
        if pinata_gateway is not None and not pinata_test:
            raise ValueError('A Pinata gateway requires the dedicated Pinata test mode.')
        if sum((chromium_push, stripe_sandbox, resend_test, pinata_test)) > 1 or ((chromium_push or stripe_sandbox or resend_test or pinata_test) and public_providers):
            raise ValueError('Owned provider checks require a relay dedicated to one provider.')
        count = len(public_providers)
        if chromium_push:
            self.destinations = ('fcm.googleapis.com:443',)
        elif stripe_sandbox:
            self.destinations = ('api.stripe.com:443',)
        elif resend_test:
            self.destinations = ('api.resend.com:443',)
        elif pinata_test:
            from owned_starnet_pinata import GATEWAY, gateway_target
            self.destinations = ('api.pinata.cloud:443', gateway_target(GATEWAY if pinata_gateway is None else pinata_gateway))
        else:
            self.destinations = tuple(host for p in public_providers for host in public_hosts[p]) if count else ('overpass-api.de:443',)
        # Ronin closes TLS between RPCs. The full journey includes idempotent
        # preparation and repeated owner/visitor reads, each with a chain proof.
        # Aztec connects for three activation RPCs and repeated exact-key block reads.
        connections_per_destination = 12
        if 'RoninOASIS' in public_providers:
            connections_per_destination = 96
        elif {'AztecOASIS', 'FarcasterOASIS'}.intersection(public_providers):
            connections_per_destination = 36
        self.maximum_connections = connections_per_destination * len(self.destinations) if count else 64 if stripe_sandbox or pinata_test else 4 if chromium_push or resend_test else 2
        self.maximum_window = 3600 if stripe_sandbox or pinata_test else 300 if resend_test else 120 * count if count else 90
        # These anonymous catalogue checks deliberately space requests and reuse TLS connections.
        paced_uses = {'BittensorOASIS', 'ENSOffchainOASIS', 'SafeOASIS'}
        self.maximum_tunnel_seconds = 180 if stripe_sandbox or pinata_test or paced_uses.intersection(public_providers) else 45
        self.maximum_bytes = (32 if stripe_sandbox or pinata_test else 5) * 1024 * 1024
        self.client = None
        self.lock = threading.Lock()
        self.connections = 0
        self.denied = 0
        self.bytes = 0
        self.first_connection = None
        self.sockets = set()
        self.failures = []
        self.closed = False
        self.deadline_closes = 0
        owner = self

        class Handler(http.server.BaseHTTPRequestHandler):
            protocol_version = 'HTTP/1.1'
            def log_message(self, *args):
                pass  # TLS/catalogue payloads and request headers are never evidence logs.
            def do_CONNECT(self):
                destination = self.path.lower()
                with owner.lock:
                    permitted = (owner.client is not None and self.client_address[0] == owner.client
                        and destination in owner.destinations
                        and owner.connections < owner.maximum_connections
                        and (owner.first_connection is None or time.monotonic()-owner.first_connection < owner.maximum_window))
                    if permitted:
                        owner.connections += 1
                        if owner.first_connection is None: owner.first_connection = time.monotonic()
                if not permitted:
                    with owner.lock: owner.denied += 1
                    self.send_error(403, 'Destination or owned connection limit refused.')
                    return
                upstream = None
                established = False
                try:
                    hostname, port_text = destination.rsplit(':', 1)
                    port = int(port_text)
                    addresses = socket.getaddrinfo(hostname, port, socket.AF_INET, socket.SOCK_STREAM)
                    if not addresses or any(not ipaddress.ip_address(row[4][0]).is_global for row in addresses):
                        raise ValueError('The reviewed catalogue must resolve to public IPv4 addresses.')
                    upstream = socket.create_connection((addresses[0][4][0], port), timeout=10)
                    upstream.settimeout(5)
                    self.connection.settimeout(5)
                    with owner.lock: owner.sockets.update((self.connection, upstream))
                    self.send_response(200, 'Connection Established')
                    self.end_headers()
                    established = True
                    self.close_connection = True
                    deadline = time.monotonic() + owner.maximum_tunnel_seconds
                    while time.monotonic() < deadline:
                        ready, _, _ = select.select([self.connection, upstream], [], [], 1)
                        for source in ready:
                            payload = source.recv(32768)
                            if not payload: return
                            with owner.lock:
                                owner.bytes += len(payload)
                                if owner.bytes > owner.maximum_bytes:
                                    raise ValueError('Owned catalogue transfer limit exceeded.')
                            target = upstream if source is self.connection else self.connection
                            target.sendall(payload)
                    with owner.lock: owner.deadline_closes += 1
                    return
                except (OSError, ValueError):
                    with owner.lock:
                        if not owner.closed: owner.failures.append('OWNED_CATALOGUE_TRANSPORT_FAILED')
                    if not established:
                        self.send_error(502, 'Real catalogue upstream connection failed.')
                finally:
                    with owner.lock:
                        owner.sockets.discard(self.connection)
                        if upstream is not None: owner.sockets.discard(upstream)
                    if upstream is not None: upstream.close()
            def do_GET(self):
                self.send_error(403, 'Only the owned HTTPS catalogue tunnel is admitted.')
            do_POST = do_GET

        self.server = http.server.ThreadingHTTPServer((gateway, 0), Handler)
        self.server.daemon_threads = True
        self.thread = threading.Thread(target=self.server.serve_forever, name='owned-overpass', daemon=True)
        self.url = 'http://' + gateway + ':' + str(self.server.server_port)

    def __enter__(self):
        self.thread.start()
        return self

    def admit(self, address):
        if not ipaddress.ip_address(address).is_private:
            raise ValueError('Only the owned API container can use the catalogue bridge.')
        with self.lock:
            if self.client is not None: raise ValueError('Owned API client already assigned.')
            self.client = address

    def proof(self):
        with self.lock:
            hosts = list(self.destinations)
            destinations = {'allowedHost': hosts[0]} if len(hosts) == 1 else {'allowedHosts': hosts}
            return {**destinations,'connections':self.connections,'deniedConnections':self.denied,
                'ciphertextBytes':self.bytes,'maximumConnections':self.maximum_connections,'maximumCiphertextBytes':self.maximum_bytes,
                'maximumTunnelSeconds':self.maximum_tunnel_seconds,
                'failures':len(self.failures),'boundedDeadlineCloses':self.deadline_closes,'proxyStopped':self.closed and not self.thread.is_alive(),
                'activeTunnels':len(self.sockets)}

    def __exit__(self, *args):
        with self.lock:
            self.closed = True
            sockets = list(self.sockets)
        for connection in sockets:
            try: connection.shutdown(socket.SHUT_RDWR)
            except OSError: pass  # Closing an already-ended owned connection is an allowed cleanup state.
            connection.close()
        self.server.shutdown()
        self.server.server_close()
        self.thread.join(3)
        deadline = time.monotonic()+3
        while time.monotonic() < deadline:
            with self.lock:
                if not self.sockets: break
            time.sleep(.02)
        if self.thread.is_alive() or self.proof()['activeTunnels']:
            raise RuntimeError('Owned catalogue bridge did not stop.')

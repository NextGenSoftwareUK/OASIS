"""Report bounded RPC failure categories for the three reviewed Fhenix networks."""
import json
import re
from http.client import HTTPException, HTTPSConnection


CHAINS = {
    '0x1': 'eth.drpc.org',
    '0xaa36a7': 'ethereum-sepolia-rpc.publicnode.com',
    '0x14a34': 'base-sepolia-rpc.publicnode.com',
}
TASK_MANAGER = {'to': '0xc0f4e00e531a2b086492ae3dcc1515038307196b',
                'data': '0x25adb56b' + '1'.rjust(64, '0')}


def rpc(host, method, params):
    connection = HTTPSConnection(host, timeout=8)
    try:
        connection.request('POST', '/', json.dumps(dict(jsonrpc='2.0', id=1, method=method, params=params)),
                                {'Content-Type': 'application/json', 'Accept': 'application/json'})
        with connection.getresponse() as response:
            if response.status != 200:
                return None, {'http': response.status}
            payload = response.read(262145)
        if len(payload) > 262144:
            return None, {'category': 'response-budget'}
        envelope = json.loads(payload)
        if type(envelope) is not dict or envelope.get('jsonrpc') != '2.0' or envelope.get('id') != 1:
            return None, {'category': 'invalid-envelope'}
        if 'error' in envelope:
            error = envelope['error']
            code = error.get('code') if isinstance(error, dict) else None
            return None, {'rpc': code if type(code) is int else None}
        return envelope.get('result'), {'category': 'result'}
    except (HTTPException, OSError, ValueError) as error:
        return None, {'category': type(error).__name__}
    finally:
        connection.close()


def check(expected_chain, host):
    actual, chain = rpc(host, 'eth_chainId', [])
    chain['matches'] = actual == expected_chain
    block, finalized = rpc(host, 'eth_getBlockByNumber', ['finalized', False])
    facts = {'chain': chain, 'finalized': finalized}
    if not isinstance(block, dict):
        return facts
    block_hash, height = block.get('hash'), block.get('number')
    if not (isinstance(block_hash, str) and re.fullmatch(r'0x[0-9a-f]{64}', block_hash)
            and isinstance(height, str) and re.fullmatch(r'0x(?:0|[1-9a-f][0-9a-f]{0,15})', height)):
        finalized['category'] = 'invalid-block-identity'
        return facts
    for key, selector in [('byHash', {'blockHash': block_hash, 'requireCanonical': True}), ('byHeight', height)]:
        result, outcome = rpc(host, 'eth_call', [TASK_MANAGER, selector])
        outcome['nonzeroAddress'] = bool(isinstance(result, str) and re.fullmatch(r'0x0{24}[0-9a-f]{40}', result)
                                         and result[26:] != '0' * 40)
        facts[key] = outcome
    same_block, confirmation = rpc(host, 'eth_getBlockByNumber', [height, False])
    confirmation['matches'] = isinstance(same_block, dict) and same_block.get('hash') == block_hash
    facts['canonicalHeight'] = confirmation
    return facts


if __name__ == '__main__':
    print(json.dumps({chain: check(chain, host) for chain, host in CHAINS.items()}, indent=2))

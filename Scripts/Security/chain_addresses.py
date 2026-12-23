"""Public addresses for chain private keys, in plain Python so the key scripts need nothing installed.

Only public values leave these functions. A bad key raises ValueError with a fixed message, never the input.
"""
import hashlib

P = 2 ** 256 - 2 ** 32 - 977
N = 0xFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFEBAAEDCE6AF48A03BBFD25E8CD0364141
G = (0x79BE667EF9DCBBAC55A06295CE870B07029BFCDB2DCE28D959F2815B16F81798,
     0x483ADA7726A3C4655DA4FBFC0E1108A8FD17B448A68554199C47D08FFB10D4B8)
B58 = "123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz"

# Published test keys, by address: anyone can sign with them, so they must never hold anything on a real chain.
WELL_KNOWN = {
    "0x12890d2cce102216644c59dae5baed380d84830c": "the Nethereum test-chain key",
    "0xf39fd6e51aad88f6f4ce6ab8827279cfffb92266": "the first Hardhat/Anvil key",
    "0x90f8bf6a479f320ead074411a4b0e7944ea8c9c1": "the first Ganache deterministic key",
    "EOS6MRyAjQq8ud7hVNYcfnVPJqcVpscN5So8BhtHuGYqET5GDW5CV": "the EOSIO development key",
}


def _keccak_f(a):
    rounds, r = [], 1
    for _ in range(24):
        rc = 0
        for j in range(7):
            r = ((r << 1) ^ ((r >> 7) * 0x71)) % 256
            if r & 2:
                rc ^= 1 << ((1 << j) - 1)
        rounds.append(rc)
    mask = (1 << 64) - 1

    def rot(v, n):
        return ((v << (n % 64)) | (v >> (64 - (n % 64)))) & mask

    for rc in rounds:
        c = [a[x][0] ^ a[x][1] ^ a[x][2] ^ a[x][3] ^ a[x][4] for x in range(5)]
        d = [c[(x + 4) % 5] ^ rot(c[(x + 1) % 5], 1) for x in range(5)]
        a = [[a[x][y] ^ d[x] for y in range(5)] for x in range(5)]
        x, y, current = 1, 0, a[1][0]
        for t in range(24):
            x, y = y, (2 * x + 3 * y) % 5
            current, a[x][y] = a[x][y], rot(current, (t + 1) * (t + 2) // 2)
        a = [[a[x][y] ^ (~a[(x + 1) % 5][y] & a[(x + 2) % 5][y] & mask) for y in range(5)] for x in range(5)]
        a[0][0] ^= rc
    return a


def keccak256(data):
    rate = 136
    padded = bytearray(data) + b"\x01" + b"\x00" * (rate - 1 - len(data) % rate)
    padded[-1] |= 0x80
    a = [[0] * 5 for _ in range(5)]
    for offset in range(0, len(padded), rate):
        for i in range(rate // 8):
            a[i % 5][i // 5] ^= int.from_bytes(padded[offset + 8 * i:offset + 8 * i + 8], "little")
        a = _keccak_f(a)
    return b"".join(a[i % 5][i // 5].to_bytes(8, "little") for i in range(4))


def ripemd160(data):
    r1 = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 7, 4, 13, 1, 10, 6, 15, 3, 12, 0, 9, 5, 2, 14, 11, 8,
          3, 10, 14, 4, 9, 15, 8, 1, 2, 7, 0, 6, 13, 11, 5, 12, 1, 9, 11, 10, 0, 8, 12, 4, 13, 3, 7, 15, 14, 5, 6, 2,
          4, 0, 5, 9, 7, 12, 2, 10, 14, 1, 3, 8, 11, 6, 15, 13]
    r2 = [5, 14, 7, 0, 9, 2, 11, 4, 13, 6, 15, 8, 1, 10, 3, 12, 6, 11, 3, 7, 0, 13, 5, 10, 14, 15, 8, 12, 4, 9, 1, 2,
          15, 5, 1, 3, 7, 14, 6, 9, 11, 8, 12, 2, 10, 0, 4, 13, 8, 6, 4, 1, 3, 11, 15, 0, 5, 12, 2, 13, 9, 7, 10, 14,
          12, 15, 10, 4, 1, 5, 8, 7, 6, 2, 13, 14, 0, 3, 9, 11]
    s1 = [11, 14, 15, 12, 5, 8, 7, 9, 11, 13, 14, 15, 6, 7, 9, 8, 7, 6, 8, 13, 11, 9, 7, 15, 7, 12, 15, 9, 11, 7, 13,
          12, 11, 13, 6, 7, 14, 9, 13, 15, 14, 8, 13, 6, 5, 12, 7, 5, 11, 12, 14, 15, 14, 15, 9, 8, 9, 14, 5, 6, 8, 6,
          5, 12, 9, 15, 5, 11, 6, 8, 13, 12, 5, 12, 13, 14, 11, 8, 5, 6]
    s2 = [8, 9, 9, 11, 13, 15, 15, 5, 7, 7, 8, 11, 14, 14, 12, 6, 9, 13, 15, 7, 12, 8, 9, 11, 7, 7, 12, 7, 6, 15, 13,
          11, 9, 7, 15, 11, 8, 6, 6, 14, 12, 13, 5, 14, 13, 13, 7, 5, 15, 5, 8, 11, 14, 14, 6, 14, 6, 9, 12, 9, 12, 5,
          15, 8, 8, 5, 12, 9, 12, 5, 14, 6, 8, 13, 6, 5, 15, 13, 11, 11]
    k1 = [0, 0x5A827999, 0x6ED9EBA1, 0x8F1BBCDC, 0xA953FD4E]
    k2 = [0x50A28BE6, 0x5C4DD124, 0x6D703EF3, 0x7A6D76E9, 0]
    fs = [lambda x, y, z: x ^ y ^ z, lambda x, y, z: (x & y) | (~x & z), lambda x, y, z: (x | ~y) ^ z,
          lambda x, y, z: (x & z) | (y & ~z), lambda x, y, z: x ^ (y | ~z)]
    mask = 0xFFFFFFFF

    def rol(v, n):
        v &= mask
        return ((v << n) | (v >> (32 - n))) & mask

    msg = bytearray(data) + b"\x80"
    msg += b"\x00" * ((56 - len(msg)) % 64) + (8 * len(data)).to_bytes(8, "little")
    h = [0x67452301, 0xEFCDAB89, 0x98BADCFE, 0x10325476, 0xC3D2E1F0]
    for offset in range(0, len(msg), 64):
        x = [int.from_bytes(msg[offset + 4 * i:offset + 4 * i + 4], "little") for i in range(16)]
        a1, b1, c1, d1, e1 = a2, b2, c2, d2, e2 = h
        for j in range(80):
            i = j // 16
            t = (rol(a1 + (fs[i](b1, c1, d1) & mask) + x[r1[j]] + k1[i], s1[j]) + e1) & mask
            a1, e1, d1, c1, b1 = e1, d1, rol(c1, 10), b1, t
            t = (rol(a2 + (fs[4 - i](b2, c2, d2) & mask) + x[r2[j]] + k2[i], s2[j]) + e2) & mask
            a2, e2, d2, c2, b2 = e2, d2, rol(c2, 10), b2, t
        t = (h[1] + c1 + d2) & mask
        h = [t, (h[2] + d1 + e2) & mask, (h[3] + e1 + a2) & mask, (h[4] + a1 + b2) & mask, (h[0] + b1 + c2) & mask]
    return b"".join(v.to_bytes(4, "little") for v in h)


def _add(a, b):
    if a is None:
        return b
    if b is None:
        return a
    if a[0] == b[0]:
        if (a[1] + b[1]) % P == 0:
            return None
        slope = 3 * a[0] * a[0] * pow(2 * a[1], -1, P) % P
    else:
        slope = (b[1] - a[1]) * pow(b[0] - a[0], -1, P) % P
    x = (slope * slope - a[0] - b[0]) % P
    return x, (slope * (a[0] - x) - a[1]) % P


def _public_point(secret):
    k = int.from_bytes(secret, "big")
    if not 0 < k < N:
        raise ValueError("not a secp256k1 private key")
    result, point = None, G
    while k:
        if k & 1:
            result = _add(result, point)
        point = _add(point, point)
        k >>= 1
    return result


def _checksum_address(raw):
    text = raw.hex()
    digest = keccak256(text.encode()).hex()
    return "0x" + "".join(c.upper() if int(digest[i], 16) >= 8 else c for i, c in enumerate(text))


def evm_address(private_key):
    text = private_key.strip()
    text = text[2:] if text[:2].lower() == "0x" else text
    try:
        secret = bytes.fromhex(text)
    except ValueError:
        raise ValueError("not a hex private key") from None
    if len(secret) != 32:
        raise ValueError("not a 32-byte private key")
    x, y = _public_point(secret)
    return _checksum_address(keccak256(x.to_bytes(32, "big") + y.to_bytes(32, "big"))[12:])


def b58encode(data):
    n, out = int.from_bytes(data, "big"), ""
    while n:
        n, r = divmod(n, 58)
        out = B58[r] + out
    return "1" * (len(data) - len(data.lstrip(b"\x00"))) + out


def eosio_public_key(wif):
    n = 0
    for char in wif.strip():
        if char not in B58:
            raise ValueError("not a WIF private key")
        n = n * 58 + B58.index(char)
    raw = n.to_bytes(37, "big") if n < 1 << 296 else b""
    if not raw or raw[0] != 0x80 or hashlib.sha256(hashlib.sha256(raw[:33]).digest()).digest()[:4] != raw[33:]:
        raise ValueError("not a WIF private key")
    x, y = _public_point(raw[1:33])
    point = bytes([2 + (y & 1)]) + x.to_bytes(32, "big")
    return "EOS" + b58encode(point + ripemd160(point)[:4])


def well_known(address):
    return WELL_KNOWN.get(address) or WELL_KNOWN.get(address.lower())

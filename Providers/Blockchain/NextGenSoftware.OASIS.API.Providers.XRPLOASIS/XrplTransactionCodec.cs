extern alias BouncyCastleCryptography;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using BouncyCastleCryptography::Org.BouncyCastle.Crypto.Digests;
using BouncyCastleCryptography::Org.BouncyCastle.Crypto.Parameters;
using BouncyCastleCryptography::Org.BouncyCastle.Crypto.Signers;

namespace NextGenSoftware.OASIS.API.Providers.XRPLOASIS;

/// <summary>
/// Canonical XRPL binary encoding and Ed25519 signing for the transactions OASIS submits: the storage
/// <c>AccountSet</c> memo, payments, and the escrows behind token locks. Field order follows the XRPL canonical (type code, field code) rule.
/// </summary>
internal sealed class XrplEd25519Signer
{
    private const string RippleAlphabet = "rpshnaf39wBUDNEGHJKLM4PQRST7VWXYZ2bcdeCg65jkm8oFqi1tuvAxyz";
    private static readonly byte[] SigningPrefix = { 0x53, 0x54, 0x58, 0x00 };     // "STX\0"
    private static readonly byte[] TransactionIdPrefix = { 0x54, 0x58, 0x4E, 0x00 }; // "TXN\0"

    private readonly Ed25519PrivateKeyParameters _privateKey;

    public XrplEd25519Signer(string privateKeyHex)
    {
        var raw = Convert.FromHexString(privateKeyHex ?? throw new ArgumentNullException(nameof(privateKeyHex)));
        if (raw.Length != 32)
            throw new ArgumentException("An XRPL Ed25519 private key is exactly 32 bytes (64 hex characters).", nameof(privateKeyHex));
        _privateKey = new Ed25519PrivateKeyParameters(raw, 0);
        CryptographicOperations.ZeroMemory(raw);
        // XRPL marks Ed25519 public keys with a 0xED prefix byte.
        SigningPublicKey = new byte[] { 0xED }.Concat(_privateKey.GeneratePublicKey().GetEncoded()).ToArray();
        AccountId = ComputeAccountId(SigningPublicKey);
        Address = EncodeAddress(AccountId);
    }

    public byte[] SigningPublicKey { get; }
    public byte[] AccountId { get; }
    public string Address { get; }

    /// <summary>Signs an AccountSet that carries one memo and returns the hex blob and its transaction hash.</summary>
    public (string Blob, string Hash) SignAccountSetWithMemo(uint sequence, uint lastLedgerSequence, ulong feeDrops,
        byte[] memoType, byte[] memoData)
    {
        var unsigned = Serialize(sequence, lastLedgerSequence, feeDrops, memoType, memoData, signature: null);
        var signer = new Ed25519Signer();
        signer.Init(true, _privateKey);
        var message = SigningPrefix.Concat(unsigned).ToArray();
        signer.BlockUpdate(message, 0, message.Length);
        var signature = signer.GenerateSignature();
        var signed = Serialize(sequence, lastLedgerSequence, feeDrops, memoType, memoData, signature);
        var hash = SHA512.HashData(TransactionIdPrefix.Concat(signed).ToArray()).AsSpan(0, 32).ToArray();
        return (Convert.ToHexString(signed), Convert.ToHexString(hash));
    }

    /// <summary>Signs a native XRP Payment, with an optional memo.</summary>
    public (string Blob, string Hash) SignPayment(uint sequence, uint lastLedgerSequence, ulong feeDrops,
        string destination, ulong amountDrops, byte[] memoData)
    {
        var destinationId = DecodeAddress(destination);
        byte[] Build(byte[] signature) => Serialize(sequence, lastLedgerSequence, feeDrops,
            memoData == null ? null : Encoding.UTF8.GetBytes("text/plain"), memoData, signature, destinationId, amountDrops);
        return Sign(Build);
    }

    /// <summary>A Payment of an issued token: issuing it when sent by the issuer, redeeming it when sent to the issuer.</summary>
    public (string Blob, string Hash) SignTokenPayment(uint sequence, uint lastLedgerSequence, ulong feeDrops,
        string destination, decimal value, string currency, string issuer) =>
        SignFields(0, sequence, lastLedgerSequence, feeDrops,
            (6, 1, IssuedAmount(value, currency, issuer)),
            (8, 3, Prefixed(DecodeAddress(destination))));

    /// <summary>Escrows XRP from the signer back to itself, releasable only with the preimage of the condition.</summary>
    public (string Blob, string Hash) SignEscrowCreate(uint sequence, uint lastLedgerSequence, ulong feeDrops, ulong drops, byte[] condition) =>
        SignFields(1, sequence, lastLedgerSequence, feeDrops,
            // The ledger requires an expiry or a start time. The last second of the ledger clock (year 2136) means
            // the lock never lapses and can still be released at once.
            (2, 36, UInt32Bytes(uint.MaxValue)),
            (6, 1, UInt64Bytes(0x4000000000000000UL | drops)),
            (7, 17, Prefixed(condition)),
            (8, 3, Prefixed(AccountId)));

    public (string Blob, string Hash) SignEscrowFinish(uint sequence, uint lastLedgerSequence, ulong feeDrops,
        string owner, uint offerSequence, byte[] condition, byte[] fulfillment) =>
        SignFields(2, sequence, lastLedgerSequence, feeDrops,
            (2, 25, UInt32Bytes(offerSequence)),
            (7, 16, Prefixed(fulfillment)),
            (7, 17, Prefixed(condition)),
            (8, 2, Prefixed(DecodeAddress(owner))));

    /// <summary>
    /// The PREIMAGE-SHA-256 crypto-condition and its fulfillment for one lock. The preimage is derived from this key, so
    /// only the holder of the storage key can release a lock and nothing secret has to be stored.
    /// </summary>
    public (byte[] Condition, byte[] Fulfillment) LockCondition(Guid lockId)
    {
        var preimage = HMACSHA256.HashData(_privateKey.GetEncoded(),
            Encoding.UTF8.GetBytes("oasis-xrpl-lock/v1:" + lockId.ToString("N")));
        var fulfillment = new byte[] { 0xA0, 0x22, 0x80, 0x20 }.Concat(preimage).ToArray();
        var condition = new byte[] { 0xA0, 0x25, 0x80, 0x20 }.Concat(SHA256.HashData(preimage))
            .Concat(new byte[] { 0x81, 0x01, 0x20 }).ToArray();
        return (condition, fulfillment);
    }

    /// <summary>Serialises the common fields plus the given ones in canonical (type code, field code) order and signs them.</summary>
    private (string Blob, string Hash) SignFields(ushort transactionType, uint sequence, uint lastLedgerSequence, ulong feeDrops,
        params (int Type, int Field, byte[] Value)[] specific)
    {
        byte[] Build(byte[] signature)
        {
            var fields = new List<(int Type, int Field, byte[] Value)>(specific)
            {
                (1, 2, new[] { (byte)(transactionType >> 8), (byte)transactionType }),
                (2, 2, UInt32Bytes(0)),
                (2, 4, UInt32Bytes(sequence)),
                (2, 27, UInt32Bytes(lastLedgerSequence)),
                (6, 8, UInt64Bytes(0x4000000000000000UL | feeDrops)),
                (7, 3, Prefixed(SigningPublicKey)),
                (8, 1, Prefixed(AccountId))
            };
            if (signature != null) fields.Add((7, 4, Prefixed(signature)));
            using var stream = new MemoryStream();
            foreach (var (type, field, value) in fields.OrderBy(f => f.Type).ThenBy(f => f.Field))
            {
                if (field < 16) stream.WriteByte((byte)((type << 4) | field));
                else { stream.WriteByte((byte)(type << 4)); stream.WriteByte((byte)field); }
                stream.Write(value);
            }
            return stream.ToArray();
        }
        return Sign(Build);
    }

    private static byte[] Prefixed(byte[] value)
    {
        using var stream = new MemoryStream();
        WriteVariableLength(stream, value);
        return stream.ToArray();
    }

    private static byte[] UInt32Bytes(uint value) { using var s = new MemoryStream(); WriteUInt32(s, value); return s.ToArray(); }
    private static byte[] UInt64Bytes(ulong value) { using var s = new MemoryStream(); WriteUInt64(s, value); return s.ToArray(); }

    /// <summary>The 48-byte issued amount: normalised mantissa and exponent, 160-bit currency, issuer account.</summary>
    internal static byte[] IssuedAmount(decimal value, string currency, string issuer)
    {
        if (value <= 0) throw new ArgumentException("The token amount must be positive.", nameof(value));
        if (currency == null || currency.Length != 3 || currency == "XRP" || currency.Any(c => c < '!' || c > '~'))
            throw new ArgumentException("An XRPL token symbol is a three-character code other than XRP.", nameof(currency));
        var exponent = 0;
        while (value < 1_000_000_000_000_000m) { value *= 10; exponent--; }
        while (value >= 10_000_000_000_000_000m) { value /= 10; exponent++; }
        if (value != decimal.Truncate(value) || exponent < -96 || exponent > 80)
            throw new ArgumentException("XRPL token amounts hold at most 16 significant digits.", nameof(value));
        var code = new byte[20];
        Encoding.ASCII.GetBytes(currency, 0, 3, code, 12);
        var amount = 0xC000000000000000UL | ((ulong)(exponent + 97) << 54) | (ulong)value;
        return UInt64Bytes(amount).Concat(code).Concat(DecodeAddress(issuer)).ToArray();
    }

    private (string Blob, string Hash) Sign(Func<byte[], byte[]> serialize)
    {
        var signer = new Ed25519Signer();
        signer.Init(true, _privateKey);
        var message = SigningPrefix.Concat(serialize(null)).ToArray();
        signer.BlockUpdate(message, 0, message.Length);
        var signed = serialize(signer.GenerateSignature());
        var hash = SHA512.HashData(TransactionIdPrefix.Concat(signed).ToArray()).AsSpan(0, 32).ToArray();
        return (Convert.ToHexString(signed), Convert.ToHexString(hash));
    }

    private byte[] Serialize(uint sequence, uint lastLedgerSequence, ulong feeDrops, byte[] memoType, byte[] memoData, byte[] signature,
        byte[] destinationId = null, ulong amountDrops = 0)
    {
        using var stream = new MemoryStream();
        // UInt16 (1): TransactionType = Payment (0) or AccountSet (3)
        stream.WriteByte(0x12); WriteUInt16(stream, (ushort)(destinationId == null ? 3 : 0));
        // UInt32 (2): Flags (2), Sequence (4), LastLedgerSequence (27)
        stream.WriteByte(0x22); WriteUInt32(stream, 0);
        stream.WriteByte(0x24); WriteUInt32(stream, sequence);
        stream.WriteByte(0x20); stream.WriteByte(27); WriteUInt32(stream, lastLedgerSequence);
        // Amount (6): Amount (1) precedes Fee (8); native XRP drops with the positive bit set
        if (destinationId != null) { stream.WriteByte(0x61); WriteUInt64(stream, 0x4000000000000000UL | amountDrops); }
        stream.WriteByte(0x68); WriteUInt64(stream, 0x4000000000000000UL | feeDrops);
        // Blob (7): SigningPubKey (3), TxnSignature (4, excluded while signing)
        stream.WriteByte(0x73); WriteVariableLength(stream, SigningPublicKey);
        if (signature != null) { stream.WriteByte(0x74); WriteVariableLength(stream, signature); }
        // AccountID (8): Account (1)
        stream.WriteByte(0x81); WriteVariableLength(stream, AccountId);
        // AccountID (8): Destination (3)
        if (destinationId != null) { stream.WriteByte(0x83); WriteVariableLength(stream, destinationId); }
        if (memoData == null) return stream.ToArray();
        // STArray (15): Memos (9) -> STObject Memo (10) -> Blob MemoType (12), MemoData (13)
        stream.WriteByte(0xF9);
        stream.WriteByte(0xEA);
        stream.WriteByte(0x7C); WriteVariableLength(stream, memoType);
        stream.WriteByte(0x7D); WriteVariableLength(stream, memoData);
        stream.WriteByte(0xE1); // end of Memo object
        stream.WriteByte(0xF1); // end of Memos array
        return stream.ToArray();
    }

    private static void WriteUInt16(Stream s, ushort v) { s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }
    private static void WriteUInt32(Stream s, uint v) { for (var shift = 24; shift >= 0; shift -= 8) s.WriteByte((byte)(v >> shift)); }
    private static void WriteUInt64(Stream s, ulong v) { for (var shift = 56; shift >= 0; shift -= 8) s.WriteByte((byte)(v >> shift)); }

    private static void WriteVariableLength(Stream s, byte[] value)
    {
        var length = value.Length;
        if (length <= 192) s.WriteByte((byte)length);
        else if (length <= 12480)
        {
            length -= 193;
            s.WriteByte((byte)(193 + (length >> 8)));
            s.WriteByte((byte)(length & 0xFF));
        }
        else throw new InvalidDataException("XRPL variable-length field exceeds the two-byte length encoding.");
        s.Write(value, 0, value.Length);
    }

    internal static byte[] ComputeAccountId(byte[] publicKey)
    {
        var sha = SHA256.HashData(publicKey);
        var ripemd = new RipeMD160Digest();
        ripemd.BlockUpdate(sha, 0, sha.Length);
        var id = new byte[20];
        ripemd.DoFinal(id, 0);
        return id;
    }

    // Ed25519 family seeds ("sEd...") are 16 random bytes behind this version prefix; the private key is their SHA-512Half.
    private static readonly byte[] Ed25519SeedPrefix = { 0x01, 0xE1, 0x4B };

    internal static string NewSeed() => EncodeChecked(Ed25519SeedPrefix.Concat(RandomNumberGenerator.GetBytes(16)).ToArray());

    internal static string PrivateKeyFromSeed(string seed)
    {
        var payload = DecodeChecked(seed);
        if (payload.Length != 19 || !payload.AsSpan(0, 3).SequenceEqual(Ed25519SeedPrefix))
            throw new ArgumentException("Expected an XRPL Ed25519 family seed (sEd...).", nameof(seed));
        return Convert.ToHexString(SHA512.HashData(payload.AsSpan(3).ToArray()).AsSpan(0, 32));
    }

    internal static string EncodeAddress(byte[] accountId) => EncodeChecked(new byte[] { 0x00 }.Concat(accountId).ToArray());

    internal static byte[] DecodeAddress(string address)
    {
        var payload = DecodeChecked(address);
        if (payload.Length != 21 || payload[0] != 0x00) throw new ArgumentException("Not an XRPL classic address.", nameof(address));
        return payload.AsSpan(1).ToArray();
    }

    private static byte[] DecodeChecked(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("An XRPL base58 value is required.", nameof(text));
        var value = BigInteger.Zero;
        foreach (var c in text)
        {
            var digit = RippleAlphabet.IndexOf(c);
            if (digit < 0) throw new ArgumentException("Invalid XRPL base58 character.", nameof(text));
            value = value * 58 + digit;
        }
        var zeros = text.TakeWhile(c => c == RippleAlphabet[0]).Count();
        var data = new byte[zeros].Concat(value.IsZero ? Array.Empty<byte>() : value.ToByteArray(isUnsigned: true, isBigEndian: true)).ToArray();
        if (data.Length < 5) throw new ArgumentException("XRPL base58 value is too short.", nameof(text));
        var payload = data.AsSpan(0, data.Length - 4).ToArray();
        if (!SHA256.HashData(SHA256.HashData(payload)).AsSpan(0, 4).SequenceEqual(data.AsSpan(data.Length - 4)))
            throw new ArgumentException("XRPL base58 checksum mismatch.", nameof(text));
        return payload;
    }

    private static string EncodeChecked(byte[] payload)
    {
        var checksum = SHA256.HashData(SHA256.HashData(payload)).AsSpan(0, 4).ToArray();
        var data = payload.Concat(checksum).ToArray();
        var value = new BigInteger(data, isUnsigned: true, isBigEndian: true);
        var text = new StringBuilder();
        while (value > 0) { value = BigInteger.DivRem(value, 58, out var digit); text.Insert(0, RippleAlphabet[(int)digit]); }
        foreach (var b in data) { if (b != 0) break; text.Insert(0, RippleAlphabet[0]); }
        return text.ToString();
    }
}

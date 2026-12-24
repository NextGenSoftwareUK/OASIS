using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Solnet.Rpc.Models;
using Solnet.Wallet;

namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.Infrastructure.Compression;

/// <summary>
/// The parts of Metaplex Bubblegum v2 this provider needs, built from the program's IDL
/// (github.com/metaplex-foundation/mpl-bubblegum, idls/bubblegum.json) and held byte for byte to the official SDK by
/// the unit tests (Scripts/Solana/cnft/generate-fixtures.mjs).
/// </summary>
public static class BubblegumV2
{
    public static readonly PublicKey ProgramId = new("BGUMAp9Gq7iTEuizy4pqaxsTyUCBK68MDfK752saRPUY");
    public static readonly PublicKey CompressionProgramId = new("mcmt6YrQEMKw8Mw43FmpRLmf7BqRnFMKmAcbxE3xkAW");
    public static readonly PublicKey NoopProgramId = new("mnoopTCrg4p8ry25e4bcWA9XZjbNjMTfgYVGGEdRsf3");
    public static readonly PublicKey MplCoreProgramId = new("CoREENxT6tW1HoK8ypY1SxRMZTcVPm7R94rH4PZNhX7d");
    public static readonly PublicKey MplCoreCpiSigner = new("CbNY3JiXdXNE9tPNEk1aRZVEkWdj2v7kfJLNQwZZgpXk");
    private static readonly PublicKey SystemProgramId = new("11111111111111111111111111111111");

    private static readonly byte[] MintV2Discriminator = { 120, 121, 23, 146, 173, 110, 199, 205 };

    public static PublicKey TreeConfigAddress(PublicKey merkleTree)
    {
        if (!PublicKey.TryFindProgramAddress(new[] { merkleTree.KeyBytes }, ProgramId, out var address, out _))
            throw new InvalidOperationException("No tree config address exists for this Merkle tree.");
        return address;
    }

    public static PublicKey AssetId(PublicKey merkleTree, ulong leafIndex)
    {
        var index = new byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(index, leafIndex);
        if (!PublicKey.TryFindProgramAddress(new[] { Encoding.UTF8.GetBytes("asset"), merkleTree.KeyBytes, index }, ProgramId, out var address, out _))
            throw new InvalidOperationException("No asset address exists for this leaf.");
        return address;
    }

    /// <summary>mintV2 into an MPL-Core collection. The payer is also tree delegate, collection authority and the
    /// verified creator; the leaf is owned by the recipient, so no transfer follows.</summary>
    public static TransactionInstruction MintV2(PublicKey merkleTree, PublicKey payer, PublicKey recipient,
        PublicKey coreCollection, string name, string symbol, string uri, ushort sellerFeeBasisPoints, bool isMutable)
    {
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data);
        writer.Write(MintV2Discriminator);
        WriteString(writer, name);
        WriteString(writer, symbol);
        WriteString(writer, uri);
        writer.Write(sellerFeeBasisPoints);
        writer.Write(false);            // primarySaleHappened
        writer.Write(isMutable);
        writer.Write((byte)1);          // tokenStandard: Some
        writer.Write((byte)0);          // NonFungible
        writer.Write(1);                // one creator
        writer.Write(payer.KeyBytes);
        writer.Write(true);             // verified
        writer.Write((byte)100);        // share
        writer.Write((byte)1);          // collection: Some
        writer.Write(coreCollection.KeyBytes);
        writer.Write((byte)0);          // assetData: None
        writer.Write((byte)0);          // assetDataSchema: None
        writer.Flush();

        return new TransactionInstruction
        {
            ProgramId = ProgramId.KeyBytes,
            Data = data.ToArray(),
            Keys = new List<AccountMeta>
            {
                AccountMeta.Writable(TreeConfigAddress(merkleTree), false),
                AccountMeta.Writable(payer, true),
                AccountMeta.ReadOnly(ProgramId, false),          // tree delegate: the payer (absent)
                AccountMeta.ReadOnly(payer, true),               // collection authority
                AccountMeta.ReadOnly(recipient, false),          // leaf owner
                AccountMeta.ReadOnly(ProgramId, false),          // leaf delegate: the owner (absent)
                AccountMeta.Writable(merkleTree, false),
                AccountMeta.Writable(coreCollection, false),
                AccountMeta.ReadOnly(MplCoreCpiSigner, false),
                AccountMeta.ReadOnly(NoopProgramId, false),
                AccountMeta.ReadOnly(CompressionProgramId, false),
                AccountMeta.ReadOnly(MplCoreProgramId, false),
                AccountMeta.ReadOnly(SystemProgramId, false)
            }
        };
    }

    /// <summary>ComputeBudget SetComputeUnitLimit (Solnet 6.1.0 has no builder for it).</summary>
    public static TransactionInstruction ComputeUnitLimit(uint units) => ComputeBudget(2, BitConverter.GetBytes(units));

    /// <summary>ComputeBudget SetComputeUnitPrice, in micro-lamports per compute unit.</summary>
    public static TransactionInstruction ComputeUnitPrice(ulong microLamports) => ComputeBudget(3, BitConverter.GetBytes(microLamports));

    private static TransactionInstruction ComputeBudget(byte instruction, byte[] value) => new()
    {
        ProgramId = new PublicKey("ComputeBudget111111111111111111111111111111").KeyBytes,
        Keys = new List<AccountMeta>(),
        Data = new[] { instruction }.Concat(value).ToArray()
    };

    /// <summary>The leaf index of a LeafSchemaEvent (V2) logged through the noop program, or null when the bytes are
    /// not the event of an asset in this tree. 8 header bytes, then variant, id, owner, delegate and nonce.</summary>
    public static (PublicKey AssetId, ulong LeafIndex)? ReadLeafEvent(byte[] data, PublicKey merkleTree)
    {
        const int idOffset = 9, nonceOffset = idOffset + 3 * 32;
        if (data == null || data.Length < nonceOffset + 8 || data[8] != 1) return null;
        var id = new PublicKey(data.AsSpan(idOffset, 32).ToArray());
        var index = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(nonceOffset, 8));
        return AssetId(merkleTree, index).Key == id.Key ? (id, index) : null;
    }

    /// <summary>Mint count and capacity from a TreeConfig account: discriminator, creator, delegate, capacity, minted.</summary>
    public static (ulong Capacity, ulong Minted) ReadTreeConfig(byte[] account)
    {
        const int capacityOffset = 8 + 32 + 32;
        if (account == null || account.Length < capacityOffset + 16)
            throw new InvalidOperationException("The account is not a Bubblegum tree config.");
        return (BinaryPrimitives.ReadUInt64LittleEndian(account.AsSpan(capacityOffset, 8)),
            BinaryPrimitives.ReadUInt64LittleEndian(account.AsSpan(capacityOffset + 8, 8)));
    }

    private static void WriteString(BinaryWriter writer, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }
}

using Ipfs;

namespace IpfsCore.TestHarness;

/// <summary>Addresses a file on disk, writes the CID beside it in binary form and verifies the file from that CID.</summary>
public static class AddressedContentRoundTrip
{
    public static string Run(string directory)
    {
        var content = Path.Combine(directory, "content.bin");
        var address = Path.Combine(directory, "content.cid");
        var bytes = new byte[1 << 20];
        new Random(7).NextBytes(bytes);
        File.WriteAllBytes(content, bytes);

        Cid written;
        using (var source = File.OpenRead(content))
            written = new Cid { Version = 1, ContentType = "raw", Encoding = "base32", Hash = MultiHash.ComputeHash(source) };
        using (var target = File.Create(address))
            written.Write(target);

        Cid read;
        using (var source = File.OpenRead(address))
            read = Cid.Read(source);
        Require(read.Hash == written.Hash && read.ContentType == "raw" && read.Version == 1, "The CID read back differs.");
        using (var source = File.OpenRead(content))
            Require(read.Hash.Matches(source), "The file does not match its own address.");

        bytes[12345] ^= 1;
        Require(!read.Hash.Matches(bytes), "A changed file still matched the address.");
        return "a 1 MiB file was addressed, its CID stored and read back, and a one-bit change was detected";
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}

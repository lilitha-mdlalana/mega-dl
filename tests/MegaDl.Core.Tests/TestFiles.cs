using System.Security.Cryptography;
using MegaDl.Core.Api;
using MegaDl.Core.Crypto;
using MegaDl.Core.Transfers;

namespace MegaDl.Core.Tests;

/// <summary>Builds a random file encrypted the way MEGA serves it, with a matching FileKey.</summary>
internal static class TestFiles
{
    public static (byte[] Plaintext, byte[] Ciphertext, FileKey Key) MakeEncrypted(int size)
    {
        byte[] aesKey = RandomNumberGenerator.GetBytes(16);
        byte[] nonce = RandomNumberGenerator.GetBytes(8);
        byte[] plaintext = RandomNumberGenerator.GetBytes(size);

        byte[] ciphertext = (byte[])plaintext.Clone();
        using (var ctr = new AesCtr(aesKey, nonce)) ctr.Transform(ciphertext, ciphertext, 0);

        byte[] metaMac;
        using (var mac = new MegaMac(aesKey, nonce))
        {
            foreach (Chunk c in ChunkLayout.For(plaintext.Length))
                mac.AppendChunkMac(c.Id, mac.ComputeChunkMac(plaintext.AsSpan((int)c.Offset, (int)c.Size)));
            metaMac = mac.Finish();
        }

        return (plaintext, ciphertext, FileKey.FromBytes(PackRawKey(aesKey, nonce, metaMac)));
    }

    /// <summary>The byte range a chunk URL ("{base}/{start}-{end}" or "{base}/{start}") asks for.</summary>
    public static byte[] Slice(byte[] ciphertext, Uri uri)
    {
        string[] parts = uri.Segments[^1].Split('-');
        long start = long.Parse(parts[0]);
        long endInclusive = parts.Length > 1 ? long.Parse(parts[1]) : ciphertext.Length - 1;
        return ciphertext.AsSpan((int)start, (int)(endInclusive - start + 1)).ToArray();
    }

    /// <summary>
    /// Inverts FileKey's unpacking (see FileKey.cs): given the real AES key/nonce/metaMac,
    /// produces the 32-byte raw key that FileKey.FromBytes would decode back to them.
    /// </summary>
    private static byte[] PackRawKey(byte[] aesKey, byte[] nonce, byte[] metaMac)
    {
        uint[] k = A32.FromBytes(aesKey);
        uint[] n = A32.FromBytes(nonce);
        uint[] m = A32.FromBytes(metaMac);
        return A32.ToBytes([k[0] ^ n[0], k[1] ^ n[1], k[2] ^ m[0], k[3] ^ m[1], n[0], n[1], m[0], m[1]]);
    }
}

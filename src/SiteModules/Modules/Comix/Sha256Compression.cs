using System.Buffers.Binary;
using System.Numerics;

namespace NicheImageRipper.SiteModules.Modules.Comix;

/// <summary>
///     SHA-256 that can start from any state instead of the standard initial one. Comix hands out HMAC-SHA256 keys as
///     the inner and outer states left after hashing the padded key block, which
///     <see cref="System.Security.Cryptography.HMACSHA256"/> can't take.
/// </summary>
public static class Sha256Compression
{
    public const int BlockSize = 64;

    /// <summary>The standard SHA-256 initial state.</summary>
    public static IReadOnlyList<uint> InitialState { get; } =
    [
        0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a, 0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19
    ];

    private static readonly uint[] K =
    [
        0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5,
        0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3, 0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174,
        0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da,
        0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7, 0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967,
        0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85,
        0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070,
        0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3,
        0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208, 0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2
    ];

    /// <summary>
    ///     Finishes a SHA-256 hash of <paramref name="message"/>, starting from <paramref name="state"/>.
    /// </summary>
    /// <param name="state">The state to start from (8 words).</param>
    /// <param name="message">The rest of the message.</param>
    /// <param name="processedBytes">
    ///     Bytes already hashed into <paramref name="state"/>, counted in the length padding. 64 for an HMAC key state.
    /// </param>
    /// <returns>The 32-byte digest.</returns>
    public static byte[] Hash(IReadOnlyList<uint> state, ReadOnlySpan<byte> message, int processedBytes = 0)
    {
        var blocks = (message.Length + 8) / BlockSize + 1;
        var padded = new byte[blocks * BlockSize];
        message.CopyTo(padded);
        padded[message.Length] = 0x80;
        BinaryPrimitives.WriteUInt64BigEndian(padded.AsSpan(padded.Length - 8),
            (ulong)(message.Length + processedBytes) * 8);

        var h = state.ToArray();
        for (var offset = 0; offset < padded.Length; offset += BlockSize)
        {
            ProcessBlock(h, padded.AsSpan(offset, BlockSize));
        }

        var digest = new byte[32];
        for (var i = 0; i < 8; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(digest.AsSpan(i * 4), h[i]);
        }

        return digest;
    }

    /// <summary>Runs one 64-byte block through the compression function, updating <paramref name="h"/>.</summary>
    public static void ProcessBlock(Span<uint> h, ReadOnlySpan<byte> block)
    {
        Span<uint> w = stackalloc uint[64];
        for (var i = 0; i < 16; i++)
        {
            w[i] = BinaryPrimitives.ReadUInt32BigEndian(block[(i * 4)..]);
        }

        for (var i = 16; i < 64; i++)
        {
            var s0 = BitOperations.RotateRight(w[i - 15], 7) ^ BitOperations.RotateRight(w[i - 15], 18) ^
                     (w[i - 15] >> 3);
            var s1 = BitOperations.RotateRight(w[i - 2], 17) ^ BitOperations.RotateRight(w[i - 2], 19) ^
                     (w[i - 2] >> 10);
            w[i] = w[i - 16] + s0 + w[i - 7] + s1;
        }

        var (a, b, c, d, e, f, g, hh) = (h[0], h[1], h[2], h[3], h[4], h[5], h[6], h[7]);
        for (var i = 0; i < 64; i++)
        {
            var s1 = BitOperations.RotateRight(e, 6) ^ BitOperations.RotateRight(e, 11) ^
                     BitOperations.RotateRight(e, 25);
            var t1 = hh + s1 + ((e & f) ^ (~e & g)) + K[i] + w[i];
            var s0 = BitOperations.RotateRight(a, 2) ^ BitOperations.RotateRight(a, 13) ^
                     BitOperations.RotateRight(a, 22);
            var t2 = s0 + ((a & b) ^ (a & c) ^ (b & c));
            hh = g;
            g = f;
            f = e;
            e = d + t1;
            d = c;
            c = b;
            b = a;
            a = t1 + t2;
        }

        h[0] += a;
        h[1] += b;
        h[2] += c;
        h[3] += d;
        h[4] += e;
        h[5] += f;
        h[6] += g;
        h[7] += hh;
    }
}

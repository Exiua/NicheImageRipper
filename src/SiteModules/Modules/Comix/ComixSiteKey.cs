using System.Buffers.Binary;
using System.Buffers.Text;
using System.IO.Compression;
using System.Text;

namespace NicheImageRipper.SiteModules.Modules.Comix;

/// <summary>
///     Comix's API key, read out of the site's <c>secure</c> module. The 1088 bytes of key material are the
///     HMAC-SHA256 inner and outer states (already past the key block) used to sign request URLs, then a 1024-byte XOR
///     mask used to encrypt response bodies.
/// </summary>
public sealed class ComixSiteKey
{
    public const int MaterialLength = 64 + MaskSize;
    private const int MaskSize = 1024;
    private const int SignatureLength = 12;
    private const string ApiPrefix = "/api/v1";
    private const string SignedPrefix = "z|";

    public string Id { get; }

    private readonly uint[] _inner;
    private readonly uint[] _outer;
    private readonly byte[] _mask;

    private ComixSiteKey(string id, uint[] inner, uint[] outer, byte[] mask)
    {
        Id = id;
        _inner = inner;
        _outer = outer;
        _mask = mask;
    }

    public static ComixSiteKey FromMaterial(string id, byte[] material)
    {
        if (material.Length != MaterialLength)
        {
            throw new ArgumentException($"Key material must be {MaterialLength} bytes, got {material.Length}",
                nameof(material));
        }

        return new ComixSiteKey(id, Words(0), Words(32), material[64..]);

        uint[] Words(int from) => Enumerable.Range(0, 8)
                                            .Select(i => BinaryPrimitives.ReadUInt32BigEndian(
                                                material.AsSpan(from + i * 4)))
                                            .ToArray();
    }

    /// <summary>
    ///     The value of the <c>_</c> query parameter for a request: the key id, then the first 12 bytes of the
    ///     HMAC of <c>z|</c> and the canonical path and query, base64url.
    /// </summary>
    /// <param name="path">The request path, e.g. <c>/api/v1/manga/abc</c>.</param>
    /// <param name="query">The query parameters, unencoded, in request order.</param>
    public string Sign(string path, IReadOnlyList<KeyValuePair<string, string>> query)
    {
        var message = Encoding.UTF8.GetBytes(SignedPrefix + Canonicalize(path, query));
        var inner = Sha256Compression.Hash(_inner, message, Sha256Compression.BlockSize);
        var digest = Sha256Compression.Hash(_outer, inner, Sha256Compression.BlockSize);
        return $"{Id}~{Base64Url.EncodeToString(digest.AsSpan(0, SignatureLength))}";
    }

    /// <summary>
    ///     Decrypts an encrypted response body (<c>x-enc: 3</c>). The first two bytes give where in the mask to
    ///     start; the rest is XORed with the mask from there, wrapping around, giving raw deflate data.
    /// </summary>
    public string Decrypt(byte[] data)
    {
        if (data.Length < 2)
        {
            throw new FormatException("Encrypted response is too short");
        }

        var rotation = ((data[0] << 8) | data[1]) % MaskSize;
        var deflated = new byte[data.Length - 2];
        for (var i = 0; i < deflated.Length; i++)
        {
            deflated[i] = (byte)(data[i + 2] ^ _mask[(rotation + i) % MaskSize]);
        }

        using var inflater = new DeflateStream(new MemoryStream(deflated), CompressionMode.Decompress);
        using var reader = new StreamReader(inflater, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>
    ///     The string the site signs: the path without <c>/api/v1</c>, then the query sorted by parameter name. Array
    ///     parameters (<c>x[]</c>) are numbered in request order (<c>x[0]</c>, <c>x[1]</c>, ...).
    /// </summary>
    public static string Canonicalize(string path, IReadOnlyList<KeyValuePair<string, string>> query)
    {
        path = path.StartsWith(ApiPrefix, StringComparison.Ordinal) ? path[ApiPrefix.Length..] : path;
        var arrayIndexes = new Dictionary<string, int>();
        var parameters = query
                         .Where(p => p.Key != "_")
                         .Select(p =>
                         {
                             var bracket = p.Key.IndexOf('[');
                             var name = bracket < 0 ? p.Key : p.Key[..bracket];
                             if (p.Key.EndsWith("[]", StringComparison.Ordinal))
                             {
                                 var index = arrayIndexes.GetValueOrDefault(name);
                                 arrayIndexes[name] = index + 1;
                                 return (Name: name, Nested: "", Index: index, Text: $"{name}[{index}]={p.Value}");
                             }

                             return (Name: name, Nested: p.Key[name.Length..], Index: 0, Text: $"{p.Key}={p.Value}");
                         })
                         .ToList()
                         .OrderBy(p => p.Name, StringComparer.Ordinal)
                         .ThenBy(p => p.Nested, StringComparer.Ordinal)
                         .ThenBy(p => p.Index)
                         .Select(p => p.Text)
                         .ToList();
        return parameters.Count == 0 ? path : $"{path}?{string.Join('&', parameters)}";
    }
}

using System.Collections.Concurrent;

namespace WapdaBill.Services;

/// <summary>
/// AB-24: image dimensions without an image library. Parses PNG, JPEG,
/// WebP and GIF headers (magic bytes, not the file extension) so views
/// can emit width/height and avoid layout shift, and admin uploads can
/// reject spoofed files and decompression bombs.
/// </summary>
public static class ImageInfo
{
    /// <summary>Set once in Program.cs from the host environment.</summary>
    public static string? WebRootPath { get; set; }

    private static readonly ConcurrentDictionary<string, (int Width, int Height)?> Cache = new();

    /// <summary>width/height attribute text for a site-local image URL,
    /// or empty when unknown (external URL, missing file, bad header).</summary>
    public static string SizeAttributes(string? url)
    {
        var size = Size(url);
        return size is null ? "" : $"width=\"{size.Value.Width}\" height=\"{size.Value.Height}\"";
    }

    public static (int Width, int Height)? Size(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || WebRootPath is null)
        {
            return null;
        }

        var path = url.Split('?')[0];
        if (!path.StartsWith('/') || path.Contains("..", StringComparison.Ordinal))
        {
            return null;
        }

        return Cache.GetOrAdd(path, p =>
        {
            try
            {
                var file = Path.Combine(WebRootPath, p.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(file)) return null;
                using var stream = File.OpenRead(file);
                var header = new byte[64 * 1024];
                var read = stream.Read(header, 0, header.Length);
                return Parse(header.AsSpan(0, read));
            }
            catch
            {
                return null;
            }
        });
    }

    /// <summary>Dimensions from raw image bytes, or null when the bytes
    /// are not a PNG/JPEG/WebP/GIF image.</summary>
    public static (int Width, int Height)? Parse(ReadOnlySpan<byte> b)
    {
        // PNG: 8-byte signature, IHDR width/height big-endian at 16/20.
        if (b.Length >= 24 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47)
        {
            return (ReadBe32(b, 16), ReadBe32(b, 20));
        }

        // GIF: logical screen size little-endian at 6/8.
        if (b.Length >= 10 && b[0] == (byte)'G' && b[1] == (byte)'I' && b[2] == (byte)'F')
        {
            return (b[6] | (b[7] << 8), b[8] | (b[9] << 8));
        }

        // WebP: RIFF....WEBP, then VP8 / VP8L / VP8X chunk.
        if (b.Length >= 30
            && b[0] == (byte)'R' && b[1] == (byte)'I' && b[2] == (byte)'F' && b[3] == (byte)'F'
            && b[8] == (byte)'W' && b[9] == (byte)'E' && b[10] == (byte)'B' && b[11] == (byte)'P')
        {
            var chunk = System.Text.Encoding.ASCII.GetString(b.Slice(12, 4));
            if (chunk == "VP8X")
            {
                var w = 1 + (b[24] | (b[25] << 8) | (b[26] << 16));
                var h = 1 + (b[27] | (b[28] << 8) | (b[29] << 16));
                return (w, h);
            }

            if (chunk == "VP8L" && b.Length >= 25)
            {
                var bits = b[21] | (b[22] << 8) | (b[23] << 16) | (b[24] << 24);
                return (1 + (bits & 0x3FFF), 1 + ((bits >> 14) & 0x3FFF));
            }

            if (chunk == "VP8 " && b.Length >= 30)
            {
                var w = (b[26] | (b[27] << 8)) & 0x3FFF;
                var h = (b[28] | (b[29] << 8)) & 0x3FFF;
                return (w, h);
            }

            return null;
        }

        // JPEG: walk segments to a Start-Of-Frame marker.
        if (b.Length >= 4 && b[0] == 0xFF && b[1] == 0xD8)
        {
            var i = 2;
            while (i + 9 < b.Length)
            {
                if (b[i] != 0xFF) return null;
                var marker = b[i + 1];
                if (marker is 0xC0 or 0xC1 or 0xC2)
                {
                    var h = (b[i + 5] << 8) | b[i + 6];
                    var w = (b[i + 7] << 8) | b[i + 8];
                    return (w, h);
                }

                var length = (b[i + 2] << 8) | b[i + 3];
                if (length < 2) return null;
                i += 2 + length;
            }
        }

        return null;
    }

    /// <summary>Removes JPEG APP1 (EXIF/XMP) segments so uploaded photos
    /// do not carry camera/location metadata. Other formats unchanged.</summary>
    public static byte[] StripJpegMetadata(byte[] bytes)
    {
        if (bytes.Length < 4 || bytes[0] != 0xFF || bytes[1] != 0xD8)
        {
            return bytes;
        }

        using var output = new MemoryStream(bytes.Length);
        output.Write(bytes, 0, 2);
        var i = 2;
        while (i + 4 <= bytes.Length)
        {
            if (bytes[i] != 0xFF)
            {
                output.Write(bytes, i, bytes.Length - i);
                break;
            }

            var marker = bytes[i + 1];
            if (marker == 0xDA) // start of scan: copy the rest verbatim
            {
                output.Write(bytes, i, bytes.Length - i);
                break;
            }

            var length = (bytes[i + 2] << 8) | bytes[i + 3];
            if (length < 2 || i + 2 + length > bytes.Length)
            {
                output.Write(bytes, i, bytes.Length - i);
                break;
            }

            if (marker != 0xE1) // keep everything except APP1
            {
                output.Write(bytes, i, 2 + length);
            }

            i += 2 + length;
        }

        return output.ToArray();
    }

    private static int ReadBe32(ReadOnlySpan<byte> b, int offset) =>
        (b[offset] << 24) | (b[offset + 1] << 16) | (b[offset + 2] << 8) | b[offset + 3];
}

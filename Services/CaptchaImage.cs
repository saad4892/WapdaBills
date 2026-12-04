using System.IO.Compression;

namespace WapdaBill.Services;

/// <summary>
/// Minimal grayscale image handling for CAPTCHA solving, with no third-party
/// dependencies: a small PNG reader/writer (8-bit, non-interlaced) plus the
/// threshold / connected-component / crop / resize steps the solver needs.
/// PITC serves 200x60 RGBA PNGs; anything else decodes to null and the caller
/// falls back to feeding the raw bytes to tesseract.
/// </summary>
internal sealed class CaptchaImage
{
    public int Width { get; }
    public int Height { get; }
    /// <summary>Row-major grayscale pixels, 0 = black, 255 = white.</summary>
    public byte[] Gray { get; }

    public CaptchaImage(int width, int height, byte[] gray)
    {
        Width = width;
        Height = height;
        Gray = gray;
    }

    public byte this[int x, int y] => Gray[y * Width + x];

    public static CaptchaImage? DecodePng(byte[] bytes)
    {
        try
        {
            return DecodePngCore(bytes);
        }
        catch
        {
            return null;
        }
    }

    private static CaptchaImage? DecodePngCore(byte[] bytes)
    {
        if (bytes.Length < 8
            || bytes[0] != 0x89 || bytes[1] != 0x50 || bytes[2] != 0x4E || bytes[3] != 0x47
            || bytes[4] != 0x0D || bytes[5] != 0x0A || bytes[6] != 0x1A || bytes[7] != 0x0A)
        {
            return null;
        }

        var pos = 8;
        var width = 0;
        var height = 0;
        var bitDepth = 0;
        var colorType = 0;
        var interlace = 0;
        byte[]? palette = null;
        var idat = new List<byte>();

        while (pos + 8 <= bytes.Length)
        {
            var length = ReadInt32BigEndian(bytes, pos);
            var type = ReadAscii(bytes, pos + 4, 4);
            pos += 8;
            if (length < 0 || pos + length + 4 > bytes.Length)
            {
                return null;
            }

            switch (type)
            {
                case "IHDR":
                    width = ReadInt32BigEndian(bytes, pos);
                    height = ReadInt32BigEndian(bytes, pos + 4);
                    bitDepth = bytes[pos + 8];
                    colorType = bytes[pos + 9];
                    interlace = bytes[pos + 12];
                    break;
                case "PLTE":
                    palette = bytes.AsSpan(pos, length).ToArray();
                    break;
                case "IDAT":
                    idat.AddRange(bytes.AsSpan(pos, length).ToArray());
                    break;
                case "IEND":
                    pos = bytes.Length;
                    break;
            }

            pos += length + 4;
        }

        if (width <= 0 || height <= 0 || bitDepth != 8 || interlace != 0 || idat.Count == 0)
        {
            return null;
        }

        var bytesPerPixel = colorType switch
        {
            0 => 1,
            2 => 3,
            3 => 1,
            4 => 2,
            6 => 4,
            _ => 0
        };
        if (bytesPerPixel == 0 || (colorType == 3 && palette is null))
        {
            return null;
        }

        byte[] raw;
        using (var input = new MemoryStream(idat.ToArray()))
        using (var zlib = new ZLibStream(input, CompressionMode.Decompress))
        using (var output = new MemoryStream())
        {
            zlib.CopyTo(output);
            raw = output.ToArray();
        }

        var stride = width * bytesPerPixel;
        if (raw.Length < (stride + 1) * height)
        {
            return null;
        }

        var gray = new byte[width * height];
        var previous = new byte[stride];
        for (var y = 0; y < height; y++)
        {
            var rowStart = y * (stride + 1);
            var filter = raw[rowStart];
            var row = new byte[stride];
            Array.Copy(raw, rowStart + 1, row, 0, stride);
            Unfilter(row, previous, filter, bytesPerPixel);
            Array.Copy(row, previous, stride);

            for (var x = 0; x < width; x++)
            {
                var px = x * bytesPerPixel;
                gray[y * width + x] = colorType switch
                {
                    0 => row[px],
                    2 => (byte)((row[px] * 299 + row[px + 1] * 587 + row[px + 2] * 114) / 1000),
                    3 => PaletteGray(palette!, row[px]),
                    4 => row[px],
                    6 => (byte)((row[px] * 299 + row[px + 1] * 587 + row[px + 2] * 114) / 1000),
                    _ => (byte)255
                };
            }
        }

        return new CaptchaImage(width, height, gray);
    }

    private static byte PaletteGray(byte[] palette, int index)
    {
        var px = index * 3;
        if (px + 2 >= palette.Length)
        {
            return 255;
        }

        return (byte)((palette[px] * 299 + palette[px + 1] * 587 + palette[px + 2] * 114) / 1000);
    }

    private static void Unfilter(byte[] row, byte[] previous, int filter, int bpp)
    {
        switch (filter)
        {
            case 0:
                break;
            case 1:
                for (var i = bpp; i < row.Length; i++)
                {
                    row[i] = (byte)(row[i] + row[i - bpp]);
                }

                break;
            case 2:
                for (var i = 0; i < row.Length; i++)
                {
                    row[i] = (byte)(row[i] + previous[i]);
                }

                break;
            case 3:
                for (var i = 0; i < row.Length; i++)
                {
                    var left = i >= bpp ? row[i - bpp] : 0;
                    row[i] = (byte)(row[i] + (left + previous[i]) / 2);
                }

                break;
            case 4:
                for (var i = 0; i < row.Length; i++)
                {
                    var left = i >= bpp ? row[i - bpp] : 0;
                    var up = previous[i];
                    var upLeft = i >= bpp ? previous[i - bpp] : 0;
                    row[i] = (byte)(row[i] + Paeth(left, up, upLeft));
                }

                break;
            default:
                throw new InvalidDataException($"Unsupported PNG filter {filter}.");
        }
    }

    private static int Paeth(int left, int up, int upLeft)
    {
        var p = left + up - upLeft;
        var pa = Math.Abs(p - left);
        var pb = Math.Abs(p - up);
        var pc = Math.Abs(p - upLeft);
        if (pa <= pb && pa <= pc)
        {
            return left;
        }

        return pb <= pc ? up : upLeft;
    }

    /// <summary>Encodes the image as an 8-bit grayscale PNG (no filtering).</summary>
    public byte[] EncodePng()
    {
        using var output = new MemoryStream();
        output.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });

        var ihdr = new byte[13];
        WriteInt32BigEndian(ihdr, 0, Width);
        WriteInt32BigEndian(ihdr, 4, Height);
        ihdr[8] = 8; // bit depth
        ihdr[9] = 0; // color type 0 = grayscale
        WriteChunk(output, "IHDR", ihdr);

        using var raw = new MemoryStream();
        for (var y = 0; y < Height; y++)
        {
            raw.WriteByte(0); // filter: None
            raw.Write(Gray, y * Width, Width);
        }

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            raw.Position = 0;
            raw.CopyTo(zlib);
        }

        WriteChunk(output, "IDAT", compressed.ToArray());
        WriteChunk(output, "IEND", Array.Empty<byte>());
        return output.ToArray();
    }

    private static void WriteChunk(Stream output, string type, byte[] data)
    {
        var length = new byte[4];
        WriteInt32BigEndian(length, 0, data.Length);
        output.Write(length);
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        output.Write(typeBytes);
        output.Write(data);
        var crc = new byte[4];
        WriteInt32BigEndian(crc, 0, (int)Crc32(typeBytes, data));
        output.Write(crc);
    }

    private static readonly uint[] CrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }

    private static uint Crc32(byte[] type, byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in type)
        {
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        foreach (var b in data)
        {
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFFu;
    }

    private static int ReadInt32BigEndian(byte[] bytes, int offset) =>
        (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];

    private static void WriteInt32BigEndian(byte[] bytes, int offset, int value)
    {
        bytes[offset] = (byte)(value >> 24);
        bytes[offset + 1] = (byte)(value >> 16);
        bytes[offset + 2] = (byte)(value >> 8);
        bytes[offset + 3] = (byte)value;
    }

    private static string ReadAscii(byte[] bytes, int offset, int length) =>
        System.Text.Encoding.ASCII.GetString(bytes, offset, length);

    /// <summary>Binary image: true where the pixel is darker than the threshold.</summary>
    public bool[,] Threshold(byte threshold)
    {
        var result = new bool[Height, Width];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                result[y, x] = Gray[y * Width + x] < threshold;
            }
        }

        return result;
    }

    public CaptchaImage Crop(int x0, int y0, int width, int height)
    {
        x0 = Math.Clamp(x0, 0, Width);
        y0 = Math.Clamp(y0, 0, Height);
        width = Math.Clamp(width, 1, Width - x0);
        height = Math.Clamp(height, 1, Height - y0);
        var pixels = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            Array.Copy(Gray, (y0 + y) * Width + x0, pixels, y * width, width);
        }

        return new CaptchaImage(width, height, pixels);
    }

    /// <summary>Scales the image with bilinear interpolation.</summary>
    public CaptchaImage ResizeBilinear(int newWidth, int newHeight)
    {
        var pixels = new byte[newWidth * newHeight];
        var xRatio = (double)Width / newWidth;
        var yRatio = (double)Height / newHeight;
        for (var y = 0; y < newHeight; y++)
        {
            var srcY = (y + 0.5) * yRatio - 0.5;
            var y0 = Math.Clamp((int)Math.Floor(srcY), 0, Height - 1);
            var y1 = Math.Clamp(y0 + 1, 0, Height - 1);
            var yFrac = Math.Clamp(srcY - y0, 0, 1);
            for (var x = 0; x < newWidth; x++)
            {
                var srcX = (x + 0.5) * xRatio - 0.5;
                var x0 = Math.Clamp((int)Math.Floor(srcX), 0, Width - 1);
                var x1 = Math.Clamp(x0 + 1, 0, Width - 1);
                var xFrac = Math.Clamp(srcX - x0, 0, 1);
                var top = this[x0, y0] * (1 - xFrac) + this[x1, y0] * xFrac;
                var bottom = this[x0, y1] * (1 - xFrac) + this[x1, y1] * xFrac;
                pixels[y * newWidth + x] = (byte)Math.Round(top * (1 - yFrac) + bottom * yFrac);
            }
        }

        return new CaptchaImage(newWidth, newHeight, pixels);
    }

    /// <summary>Binarizes in place: pixels below the threshold become 0, the rest 255.</summary>
    public CaptchaImage Binarize(byte threshold)
    {
        var pixels = new byte[Gray.Length];
        for (var i = 0; i < Gray.Length; i++)
        {
            pixels[i] = Gray[i] < threshold ? (byte)0 : (byte)255;
        }

        return new CaptchaImage(Width, Height, pixels);
    }

    public sealed record Component(int MinX, int MinY, int MaxX, int MaxY, int Area)
    {
        public int Width => MaxX - MinX + 1;
        public int Height => MaxY - MinY + 1;
    }

    /// <summary>8-connected components of the foreground pixels.</summary>
    public static List<Component> FindComponents(bool[,] foreground)
    {
        var height = foreground.GetLength(0);
        var width = foreground.GetLength(1);
        var seen = new bool[height, width];
        var result = new List<Component>();

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (!foreground[y, x] || seen[y, x])
                {
                    continue;
                }

                var queue = new Queue<(int X, int Y)>();
                queue.Enqueue((x, y));
                seen[y, x] = true;
                var minX = x;
                var maxX = x;
                var minY = y;
                var maxY = y;
                var area = 0;

                while (queue.Count > 0)
                {
                    var (cx, cy) = queue.Dequeue();
                    area++;
                    minX = Math.Min(minX, cx);
                    maxX = Math.Max(maxX, cx);
                    minY = Math.Min(minY, cy);
                    maxY = Math.Max(maxY, cy);

                    for (var dy = -1; dy <= 1; dy++)
                    {
                        for (var dx = -1; dx <= 1; dx++)
                        {
                            var nx = cx + dx;
                            var ny = cy + dy;
                            if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                            {
                                continue;
                            }

                            if (foreground[ny, nx] && !seen[ny, nx])
                            {
                                seen[ny, nx] = true;
                                queue.Enqueue((nx, ny));
                            }
                        }
                    }
                }

                result.Add(new Component(minX, minY, maxX, maxY, area));
            }
        }

        return result;
    }

    /// <summary>
    /// Merges components that are fragments of one character: their boxes are
    /// within <paramref name="xGap"/> horizontally and <paramref name="yGap"/>
    /// vertically of each other. Real characters sit ~10px apart, so a small
    /// gap only joins pieces split by a crossing line.
    /// </summary>
    public static List<Component> MergeComponents(List<Component> components, int xGap = 3, int yGap = 3)
    {
        var sorted = components.OrderBy(c => c.MinX).ToList();
        var merged = new List<Component>();

        foreach (var component in sorted)
        {
            var placed = false;
            for (var i = 0; i < merged.Count; i++)
            {
                var m = merged[i];
                var xNear = component.MinX <= m.MaxX + xGap && m.MinX <= component.MaxX + xGap;
                var yNear = component.MinY <= m.MaxY + yGap && m.MinY <= component.MaxY + yGap;
                if (xNear && yNear)
                {
                    merged[i] = new Component(
                        Math.Min(m.MinX, component.MinX),
                        Math.Min(m.MinY, component.MinY),
                        Math.Max(m.MaxX, component.MaxX),
                        Math.Max(m.MaxY, component.MaxY),
                        m.Area + component.Area);
                    placed = true;
                    break;
                }
            }

            if (!placed)
            {
                merged.Add(component);
            }
        }

        return merged.OrderBy(c => c.MinX).ToList();
    }
}

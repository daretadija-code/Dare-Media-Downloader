using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DareMediaDownloader.Services;

/// <summary>
/// Compact, zero-dependency QR Code generator (Byte mode, ECC Level L, Versions 1–8)
/// producing a crisp WPF BitmapSource for scanning URLs with a mobile device.
/// </summary>
public static class QrCodeGeneratorService
{
    // Total codewords & ECC codewords per block for ECC Level L, Versions 1..8 (single block for v1-v5, 2 blocks for v6-v8)
    private static readonly (int Version, int Size, int DataCodewords, int EcPerBlock, int Blocks, int[] Align)[] Specs =
    [
        (1, 21, 19, 7, 1, []),
        (2, 25, 34, 10, 1, [6, 18]),
        (3, 29, 55, 15, 1, [6, 22]),
        (4, 33, 80, 20, 1, [6, 26]),
        (5, 37, 108, 26, 1, [6, 30]),
        (6, 41, 136, 18, 2, [6, 34]),
        (7, 45, 156, 20, 2, [6, 22, 38]),
        (8, 49, 194, 24, 2, [6, 24, 42])
    ];

    public static BitmapSource GenerateBitmap(string text, int pixelsPerModule = 8)
    {
        var matrix = Encode(text);
        int n = matrix.GetLength(0);
        int quiet = 4;
        int totalModules = n + quiet * 2;
        int imgSize = totalModules * pixelsPerModule;
        int stride = imgSize * 4;
        var pixels = new byte[imgSize * stride];

        // Fill white
        Array.Fill(pixels, (byte)255);

        for (int r = 0; r < n; r++)
        {
            for (int c = 0; c < n; c++)
            {
                if (!matrix[r, c]) continue;
                int y0 = (r + quiet) * pixelsPerModule;
                int x0 = (c + quiet) * pixelsPerModule;
                for (int dy = 0; dy < pixelsPerModule; dy++)
                {
                    int rowOff = (y0 + dy) * stride;
                    for (int dx = 0; dx < pixelsPerModule; dx++)
                    {
                        int off = rowOff + (x0 + dx) * 4;
                        pixels[off] = 0;
                        pixels[off + 1] = 0;
                        pixels[off + 2] = 0;
                        pixels[off + 3] = 255;
                    }
                }
            }
        }

        var bmp = BitmapSource.Create(imgSize, imgSize, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        bmp.Freeze();
        return bmp;
    }

    public static bool[,] Encode(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text ?? string.Empty);
        if (bytes.Length > 190) bytes = bytes[..190];

        var spec = Specs.First(s => bytes.Length + 2 <= s.DataCodewords);
        int size = spec.Size;

        // Build data bit stream: 0100 (byte mode), 8-bit length, payload, terminator, pad
        var bits = new List<bool>();
        AppendBits(bits, 0b0100, 4);
        AppendBits(bits, bytes.Length, 8);
        foreach (var b in bytes) AppendBits(bits, b, 8);

        int maxBits = spec.DataCodewords * 8;
        int term = Math.Min(4, maxBits - bits.Count);
        AppendBits(bits, 0, term);
        while (bits.Count % 8 != 0) bits.Add(false);

        int padIdx = 0;
        byte[] padBytes = [0xEC, 0x11];
        while (bits.Count < maxBits)
        {
            AppendBits(bits, padBytes[padIdx++ & 1], 8);
        }

        var dataBytes = new byte[spec.DataCodewords];
        for (int i = 0; i < dataBytes.Length; i++)
        {
            int v = 0;
            for (int b = 0; b < 8; b++) v = (v << 1) | (bits[i * 8 + b] ? 1 : 0);
            dataBytes[i] = (byte)v;
        }

        // Split into blocks & compute Reed-Solomon ECC
        int blocks = spec.Blocks;
        int dataPerBlock = spec.DataCodewords / blocks;
        var dataBlocks = new List<byte[]>();
        var ecBlocks = new List<byte[]>();
        for (int b = 0; b < blocks; b++)
        {
            var chunk = new byte[dataPerBlock];
            Array.Copy(dataBytes, b * dataPerBlock, chunk, 0, dataPerBlock);
            dataBlocks.Add(chunk);
            ecBlocks.Add(ComputeReedSolomon(chunk, spec.EcPerBlock));
        }

        var finalCodewords = new List<byte>();
        for (int i = 0; i < dataPerBlock; i++)
            for (int b = 0; b < blocks; b++)
                finalCodewords.Add(dataBlocks[b][i]);
        for (int i = 0; i < spec.EcPerBlock; i++)
            for (int b = 0; b < blocks; b++)
                finalCodewords.Add(ecBlocks[b][i]);

        // Matrix placement
        var modules = new bool[size, size];
        var isFunction = new bool[size, size];

        DrawFinder(modules, isFunction, 0, 0);
        DrawFinder(modules, isFunction, size - 7, 0);
        DrawFinder(modules, isFunction, 0, size - 7);

        // Timing patterns
        for (int i = 8; i < size - 8; i++)
        {
            SetFunc(modules, isFunction, 6, i, i % 2 == 0);
            SetFunc(modules, isFunction, i, 6, i % 2 == 0);
        }

        // Alignment patterns
        foreach (int r in spec.Align)
        {
            foreach (int c in spec.Align)
            {
                if (isFunction[r, c]) continue;
                DrawAlignment(modules, isFunction, r, c);
            }
        }

        // Reserve format info & dark module
        for (int i = 0; i < 9; i++)
        {
            if (i != 6) { isFunction[8, i] = true; isFunction[i, 8] = true; }
        }
        for (int i = size - 8; i < size; i++)
        {
            isFunction[8, i] = true;
            isFunction[i, 8] = true;
        }
        SetFunc(modules, isFunction, size - 8, 8, true);

        // Reserve version info for v >= 7
        if (spec.Version >= 7)
        {
            int verBits = ComputeVersionInfo(spec.Version);
            for (int i = 0; i < 18; i++)
            {
                bool bit = ((verBits >> i) & 1) != 0;
                int a = size - 11 + (i % 3);
                int b = i / 3;
                SetFunc(modules, isFunction, a, b, bit);
                SetFunc(modules, isFunction, b, a, bit);
            }
        }

        // Place data bits (mask 0: (r + c) % 2 == 0)
        int bitIndex = 0;
        int totalBits = finalCodewords.Count * 8;
        bool upward = true;
        for (int right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (int vert = 0; vert < size; vert++)
            {
                int r = upward ? (size - 1 - vert) : vert;
                for (int dx = 0; dx < 2; dx++)
                {
                    int c = right - dx;
                    if (isFunction[r, c]) continue;
                    bool dark = false;
                    if (bitIndex < totalBits)
                    {
                        dark = ((finalCodewords[bitIndex >> 3] >> (7 - (bitIndex & 7))) & 1) != 0;
                        bitIndex++;
                    }
                    if ((r + c) % 2 == 0) dark = !dark;
                    modules[r, c] = dark;
                }
            }
            upward = !upward;
        }

        // Write format info for ECC Level L (01) and Mask 0 (000) -> 0b01000 -> encoded 0x77C4
        const int formatBits = 0x77C4;
        for (int i = 0; i <= 5; i++) modules[8, i] = ((formatBits >> (14 - i)) & 1) != 0;
        modules[8, 7] = ((formatBits >> 8) & 1) != 0;
        modules[8, 8] = ((formatBits >> 7) & 1) != 0;
        modules[7, 8] = ((formatBits >> 6) & 1) != 0;
        for (int i = 9; i < 15; i++) modules[14 - i, 8] = ((formatBits >> (14 - i)) & 1) != 0;

        for (int i = 0; i < 8; i++) modules[size - 1 - i, 8] = ((formatBits >> (14 - i)) & 1) != 0;
        for (int i = 8; i < 15; i++) modules[8, size - 15 + i] = ((formatBits >> (14 - i)) & 1) != 0;

        return modules;
    }

    private static void AppendBits(List<bool> bits, int val, int count)
    {
        for (int i = count - 1; i >= 0; i--) bits.Add(((val >> i) & 1) != 0);
    }

    private static void SetFunc(bool[,] m, bool[,] f, int r, int c, bool dark)
    {
        m[r, c] = dark;
        f[r, c] = true;
    }

    private static void DrawFinder(bool[,] m, bool[,] f, int row, int col)
    {
        int size = m.GetLength(0);
        for (int dr = -1; dr <= 7; dr++)
        {
            for (int dc = -1; dc <= 7; dc++)
            {
                int r = row + dr, c = col + dc;
                if (r < 0 || c < 0 || r >= size || c >= size) continue;
                bool dark = dr >= 0 && dr <= 6 && dc >= 0 && dc <= 6 &&
                            (dr is 0 or 6 || dc is 0 or 6 || (dr is >= 2 and <= 4 && dc is >= 2 and <= 4));
                SetFunc(m, f, r, c, dark);
            }
        }
    }

    private static void DrawAlignment(bool[,] m, bool[,] f, int cr, int cc)
    {
        for (int dr = -2; dr <= 2; dr++)
            for (int dc = -2; dc <= 2; dc++)
                SetFunc(m, f, cr + dr, cc + dc, Math.Max(Math.Abs(dr), Math.Abs(dc)) != 1);
    }

    private static int ComputeVersionInfo(int version)
    {
        int rem = version;
        for (int i = 0; i < 12; i++) rem = (rem << 1) ^ (((rem >> 11) & 1) * 0x1F25);
        return (version << 12) | rem;
    }

    private static byte[] ComputeReedSolomon(byte[] data, int ecCount)
    {
        var gen = new byte[ecCount];
        gen[ecCount - 1] = 1;
        int root = 1;
        for (int i = 0; i < ecCount; i++)
        {
            for (int j = 0; j < ecCount; j++)
            {
                gen[j] = (byte)GfMul(gen[j], root);
                if (j + 1 < ecCount) gen[j] ^= gen[j + 1];
            }
            root = GfMul(root, 2);
        }

        var rem = new byte[ecCount];
        foreach (var b in data)
        {
            int factor = b ^ rem[0];
            Array.Copy(rem, 1, rem, 0, ecCount - 1);
            rem[ecCount - 1] = 0;
            for (int j = 0; j < ecCount; j++)
                rem[j] ^= (byte)GfMul(gen[j], factor);
        }
        return rem;
    }

    private static int GfMul(int x, int y)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ (((z >> 7) & 1) * 0x11D);
            if (((y >> i) & 1) != 0) z ^= x;
        }
        return z;
    }
}

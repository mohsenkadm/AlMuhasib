using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

static float Luminance(Color c) => (0.299f * c.R) + (0.587f * c.G) + (0.114f * c.B);

static bool IsBlueCheck(Color c)
{
    var lum = Luminance(c);
    return c.B >= 95 && c.B > c.R + 18 && c.B >= c.G - 5 && lum is >= 30 and <= 210;
}

/// <summary>Dark navy app-icon plate (not the blue check, not soft metal shade).</summary>
static bool IsNavyPlate(Color c)
{
    if (c.A < 12 || IsBlueCheck(c))
        return false;

    var lum = Luminance(c);
    if (lum > 105)
        return false;

    // Soft shadow under the white C — keep (slightly lifted RGB vs pure navy).
    if (lum >= 55 && c.R >= 55 && c.G >= 55 && Math.Abs(c.R - c.G) < 25 && c.B - c.R < 35)
        return false;

    return c.R <= 95 && c.G <= 110 && c.B <= 140;
}

static bool IsLightCanvas(Color c)
{
    if (c.A < 12)
        return false;
    var lum = Luminance(c);
    // Flat near-white page around the squircle only.
    return lum >= 215 && Math.Abs(c.R - c.G) <= 14 && Math.Abs(c.G - c.B) <= 14;
}

static Bitmap RemoveBackground(Bitmap source)
{
    var width = source.Width;
    var height = source.Height;
    var result = new Bitmap(width, height, PixelFormat.Format32bppArgb);

    using (var g = Graphics.FromImage(result))
        g.DrawImage(source, 0, 0, width, height);

    var data = result.LockBits(
        new Rectangle(0, 0, width, height),
        ImageLockMode.ReadWrite,
        PixelFormat.Format32bppArgb);

    try
    {
        var stride = data.Stride;
        var bytes = Math.Abs(stride) * height;
        var buffer = new byte[bytes];
        Marshal.Copy(data.Scan0, buffer, 0, bytes);

        Color Get(int x, int y)
        {
            var i = (y * stride) + (x * 4);
            return Color.FromArgb(buffer[i + 3], buffer[i + 2], buffer[i + 1], buffer[i]);
        }

        void Clear(int x, int y)
        {
            var i = (y * stride) + (x * 4);
            buffer[i] = 0;
            buffer[i + 1] = 0;
            buffer[i + 2] = 0;
            buffer[i + 3] = 0;
        }

        // Pass 1: remove outer light canvas FIRST while the navy plate still
        // shields the white emblem from the flood.
        var visited = new bool[width * height];
        var queue = new Queue<(int X, int Y)>(width * 8);

        void TryEnqueueLight(int x, int y)
        {
            if ((uint)x >= (uint)width || (uint)y >= (uint)height)
                return;
            var idx = (y * width) + x;
            if (visited[idx])
                return;
            if (!IsLightCanvas(Get(x, y)))
                return;
            visited[idx] = true;
            queue.Enqueue((x, y));
        }

        for (var x = 0; x < width; x++)
        {
            TryEnqueueLight(x, 0);
            TryEnqueueLight(x, height - 1);
        }

        for (var y = 0; y < height; y++)
        {
            TryEnqueueLight(0, y);
            TryEnqueueLight(width - 1, y);
        }

        while (queue.Count > 0)
        {
            var (x, y) = queue.Dequeue();
            Clear(x, y);
            TryEnqueueLight(x - 1, y);
            TryEnqueueLight(x + 1, y);
            TryEnqueueLight(x, y - 1);
            TryEnqueueLight(x, y + 1);
        }

        // Pass 2: punch out the navy squircle plate (color key).
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (IsNavyPlate(Get(x, y)))
                    Clear(x, y);
            }
        }

        // Pass 3: keep only the largest opaque connected component (the emblem).
        KeepLargestOpaqueComponent(buffer, stride, width, height);

        Marshal.Copy(buffer, 0, data.Scan0, bytes);
    }
    finally
    {
        result.UnlockBits(data);
    }

    return CropToOpaqueBounds(result);
}

static void KeepLargestOpaqueComponent(byte[] buffer, int stride, int width, int height)
{
    static Color Get(byte[] buf, int strideLocal, int x, int y)
    {
        var i = (y * strideLocal) + (x * 4);
        return Color.FromArgb(buf[i + 3], buf[i + 2], buf[i + 1], buf[i]);
    }

    static void Clear(byte[] buf, int strideLocal, int x, int y)
    {
        var i = (y * strideLocal) + (x * 4);
        buf[i] = 0;
        buf[i + 1] = 0;
        buf[i + 2] = 0;
        buf[i + 3] = 0;
    }

    var labels = new int[width * height];
    var sizes = new List<int> { 0 }; // 1-based labels
    var queue = new Queue<(int X, int Y)>();

    for (var y = 0; y < height; y++)
    {
        for (var x = 0; x < width; x++)
        {
            var idx = (y * width) + x;
            if (labels[idx] != 0)
                continue;
            if (Get(buffer, stride, x, y).A < 16)
                continue;

            var label = sizes.Count;
            sizes.Add(0);
            queue.Enqueue((x, y));
            labels[idx] = label;

            while (queue.Count > 0)
            {
                var (cx, cy) = queue.Dequeue();
                sizes[label]++;
                for (var dy = -1; dy <= 1; dy++)
                {
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0)
                            continue;
                        var nx = cx + dx;
                        var ny = cy + dy;
                        if ((uint)nx >= (uint)width || (uint)ny >= (uint)height)
                            continue;
                        var nidx = (ny * width) + nx;
                        if (labels[nidx] != 0)
                            continue;
                        if (Get(buffer, stride, nx, ny).A < 16)
                            continue;
                        labels[nidx] = label;
                        queue.Enqueue((nx, ny));
                    }
                }
            }
        }
    }

    if (sizes.Count <= 1)
        return;

    // Keep the main C plus detached checkmark / square (all sizable components).
    var minKeep = Math.Max(400, (width * height) / 500);
    var keepLabels = new HashSet<int>();
    for (var i = 1; i < sizes.Count; i++)
    {
        if (sizes[i] >= minKeep)
            keepLabels.Add(i);
    }

    if (keepLabels.Count == 0)
    {
        var bestLabel = 1;
        for (var i = 2; i < sizes.Count; i++)
        {
            if (sizes[i] > sizes[bestLabel])
                bestLabel = i;
        }
        keepLabels.Add(bestLabel);
    }

    for (var y = 0; y < height; y++)
    {
        for (var x = 0; x < width; x++)
        {
            var label = labels[(y * width) + x];
            if (label != 0 && !keepLabels.Contains(label))
                Clear(buffer, stride, x, y);
        }
    }
}

static Bitmap CropToOpaqueBounds(Bitmap source, int padding = 12)
{
    var minX = source.Width;
    var minY = source.Height;
    var maxX = -1;
    var maxY = -1;

    for (var y = 0; y < source.Height; y++)
    {
        for (var x = 0; x < source.Width; x++)
        {
            if (source.GetPixel(x, y).A < 16)
                continue;
            if (x < minX) minX = x;
            if (y < minY) minY = y;
            if (x > maxX) maxX = x;
            if (y > maxY) maxY = y;
        }
    }

    if (maxX < minX || maxY < minY)
        return source;

    minX = Math.Max(0, minX - padding);
    minY = Math.Max(0, minY - padding);
    maxX = Math.Min(source.Width - 1, maxX + padding);
    maxY = Math.Min(source.Height - 1, maxY + padding);

    var w = maxX - minX + 1;
    var h = maxY - minY + 1;
    var cropped = new Bitmap(w, h, PixelFormat.Format32bppArgb);
    using var g = Graphics.FromImage(cropped);
    g.Clear(Color.Transparent);
    g.DrawImage(source, new Rectangle(0, 0, w, h), new Rectangle(minX, minY, w, h), GraphicsUnit.Pixel);
    source.Dispose();
    return cropped;
}

static Bitmap ResizeSquare(Bitmap source, int size)
{
    var result = new Bitmap(size, size, PixelFormat.Format32bppArgb);
    using var g = Graphics.FromImage(result);
    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
    g.Clear(Color.Transparent);

    var scale = Math.Min((float)size / source.Width, (float)size / source.Height);
    var w = source.Width * scale;
    var h = source.Height * scale;
    var x = (size - w) / 2f;
    var y = (size - h) / 2f;
    g.DrawImage(source, x, y, w, h);
    return result;
}

static void SaveIco(string path, IEnumerable<Bitmap> sizes)
{
    using var fs = File.Create(path);
    using var writer = new BinaryWriter(fs);

    writer.Write((ushort)0);
    writer.Write((ushort)1);
    var images = sizes.ToList();
    writer.Write((ushort)images.Count);

    var offset = 6 + 16 * images.Count;
    var pngDataList = new List<byte[]>();

    foreach (var bmp in images)
    {
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        var data = ms.ToArray();
        pngDataList.Add(data);

        writer.Write((byte)bmp.Width);
        writer.Write((byte)bmp.Height);
        writer.Write((byte)0);
        writer.Write((byte)0);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write((uint)data.Length);
        writer.Write((uint)offset);
        offset += data.Length;
    }

    foreach (var data in pngDataList)
        writer.Write(data);
}

static void SaveWizardBmp(string path, int width, int height, Color top, Color bottom, Bitmap? logo = null)
{
    using var bmp = new Bitmap(width, height);
    using var g = Graphics.FromImage(bmp);
    using var brush = new System.Drawing.Drawing2D.LinearGradientBrush(
        new Rectangle(0, 0, width, height), top, bottom, 90f);
    g.FillRectangle(brush, 0, 0, width, height);

    if (logo is not null)
    {
        var max = Math.Min(width, height) - 8;
        using var scaled = ResizeSquare(logo, max);
        g.DrawImage(scaled, (width - max) / 2, (height - max) / 2);
    }

    bmp.Save(path, ImageFormat.Bmp);
}

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: PrepareLogo <source.png> <outputDir>");
    return 1;
}

var sourcePath = Path.GetFullPath(args[0]);
var outputDir = Path.GetFullPath(args[1]);
Directory.CreateDirectory(outputDir);

using var original = new Bitmap(sourcePath);

// Full app icon (with plate) for window/taskbar.
var iconPath = Path.Combine(outputDir, "qayd-icon.png");
original.Save(iconPath, ImageFormat.Png);

// Transparent mark for Login / Splash / in-app brand.
using var mark = RemoveBackground(original);
var markPath = Path.Combine(outputDir, "qayd-mark.png");
mark.Save(markPath, ImageFormat.Png);

var icoSizes = new[] { 16, 32, 48, 256 }
    .Select(s => ResizeSquare(original, s))
    .ToList();
try
{
    SaveIco(Path.Combine(outputDir, "qayd-icon.ico"), icoSizes);
}
finally
{
    foreach (var bmp in icoSizes) bmp.Dispose();
}

var installerAssets = Path.Combine(outputDir, "..", "..", "..", "..", "installer", "assets");
if (Directory.Exists(Path.GetDirectoryName(installerAssets)!))
{
    Directory.CreateDirectory(installerAssets);
    File.Copy(Path.Combine(outputDir, "qayd-icon.ico"), Path.Combine(installerAssets, "qayd-icon.ico"), true);
    SaveWizardBmp(Path.Combine(installerAssets, "wizard-large.bmp"), 164, 314,
        Color.FromArgb(15, 32, 68), Color.FromArgb(30, 64, 120), mark);
    SaveWizardBmp(Path.Combine(installerAssets, "wizard-small.bmp"), 55, 58,
        Color.FromArgb(20, 40, 80), Color.FromArgb(35, 70, 130), ResizeSquare(mark, 40));
}

Console.WriteLine($"Logo assets written to {outputDir}");
return 0;

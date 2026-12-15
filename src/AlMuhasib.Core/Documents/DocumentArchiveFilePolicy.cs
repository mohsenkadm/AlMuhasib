namespace AlMuhasib.Core.Documents;

/// <summary>
/// يتحقق من اسم الملف وامتداده وتوقيعه وحجمه قبل النسخ إلى المجلد المشترك.
/// </summary>
public static class DocumentArchiveFilePolicy
{
    public const int DefaultMaxMb = 25;
    public const int MinMaxMb = 1;
    public const int AbsoluteMaxMb = 100;

    public static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".tif", ".tiff", ".gif"
    };

    public static string SanitizeFileName(string? fileName)
    {
        var name = Path.GetFileName(fileName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name) || name is "." or "..")
            throw new InvalidOperationException("اسم الملف غير صالح");

        if (name.Contains('\0') || name.Contains("..", StringComparison.Ordinal))
            throw new InvalidOperationException("اسم الملف غير صالح");

        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidOperationException("اسم الملف يحتوي رموزاً غير مسموحة");

        return name;
    }

    public static string RequireAllowedExtension(string fileName)
    {
        var ext = Path.GetExtension(SanitizeFileName(fileName)).ToLowerInvariant();
        if (!AllowedExtensions.Contains(ext))
            throw new InvalidOperationException("صيغة الملف غير مدعومة. الصيغ المسموحة: PDF و JPG و PNG و WEBP و BMP و TIFF و GIF");

        return ext;
    }

    public static void ValidateSize(long bytes, int maxMb)
    {
        if (bytes <= 0)
            throw new InvalidOperationException("الملف فارغ");

        var limitMb = Math.Clamp(maxMb, MinMaxMb, AbsoluteMaxMb);
        var maxBytes = limitMb * 1024L * 1024L;
        if (bytes > maxBytes)
            throw new InvalidOperationException($"حجم الملف يتجاوز الحد المسموح ({limitMb} م.ب)");
    }

    public static void ValidateSignature(string extension, ReadOnlySpan<byte> header)
    {
        var ext = extension.ToLowerInvariant();
        var ok = ext switch
        {
            ".pdf" => StartsWithAscii(header, "%PDF"),
            ".jpg" or ".jpeg" => header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".png" => header.Length >= 8
                      && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
                      && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A,
            ".gif" => StartsWithAscii(header, "GIF8"),
            ".bmp" => StartsWithAscii(header, "BM"),
            ".webp" => header.Length >= 12
                       && StartsWithAscii(header, "RIFF")
                       && header[8] == (byte)'W' && header[9] == (byte)'E' && header[10] == (byte)'B' && header[11] == (byte)'P',
            ".tif" or ".tiff" => header.Length >= 4
                                 && ((header[0] == (byte)'I' && header[1] == (byte)'I' && header[2] == 0x2A && header[3] == 0x00)
                                     || (header[0] == (byte)'M' && header[1] == (byte)'M' && header[2] == 0x00 && header[3] == 0x2A)),
            _ => false
        };

        if (!ok)
            throw new InvalidOperationException("محتوى الملف لا يطابق الصيغة. تم رفض الملف لحماية النظام.");
    }

    public static bool IsImageExtension(string extension) =>
        extension.ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp" or ".bmp" or ".gif" or ".tif" or ".tiff";

    public static bool IsPdfExtension(string extension) =>
        extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase);

    public static string ContentTypeFor(string extension) => extension.ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf",
        ".png" => "image/png",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".bmp" => "image/bmp",
        ".tif" or ".tiff" => "image/tiff",
        _ => "image/jpeg"
    };

    public static bool IsJpeg(ReadOnlySpan<byte> header) =>
        header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF;

    private static bool StartsWithAscii(ReadOnlySpan<byte> header, string ascii)
    {
        if (header.Length < ascii.Length)
            return false;

        for (var i = 0; i < ascii.Length; i++)
        {
            if (header[i] != (byte)ascii[i])
                return false;
        }

        return true;
    }
}

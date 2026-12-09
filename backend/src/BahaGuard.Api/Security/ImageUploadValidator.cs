namespace BahaGuard.Api.Security;

/// <summary>
/// Validates uploaded photo streams by inspecting file header magic bytes rather than trusting
/// client-supplied file extensions or Content-Type headers alone.
/// Supports JPEG (FF D8 FF), PNG (89 50 4E 47 0D 0A 1A 0A), and WEBP (RIFF....WEBP).
/// </summary>
public static class ImageUploadValidator
{
    public static bool HasValidImageSignature(Stream stream)
    {
        if (stream == null || !stream.CanRead)
        {
            return false;
        }

        long originalPosition = stream.CanSeek ? stream.Position : 0;
        try
        {
            Span<byte> header = stackalloc byte[12];
            int bytesRead = stream.Read(header);
            if (bytesRead < 3)
            {
                return false;
            }

            // JPEG: FF D8 FF
            if (header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
            {
                return true;
            }

            // PNG: 89 50 4E 47 0D 0A 1A 0A
            if (bytesRead >= 8 &&
                header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
                header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
            {
                return true;
            }

            // WEBP: RIFF....WEBP
            if (bytesRead >= 12 &&
                header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46 &&
                header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50)
            {
                return true;
            }

            return false;
        }
        finally
        {
            if (stream.CanSeek)
            {
                stream.Position = originalPosition;
            }
        }
    }
}

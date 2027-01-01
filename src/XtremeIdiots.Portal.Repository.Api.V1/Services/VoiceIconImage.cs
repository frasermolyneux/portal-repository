using System.Buffers.Binary;

namespace XtremeIdiots.Portal.Repository.Api.V1.Services;

/// <summary>Checks server-supplied icon bytes from their headers without decoding image data.</summary>
internal static class VoiceIconImage
{
    public const int MaxBytes = 65_536;
    public const int MaxDimension = 128;

    public static bool TryValidate(long iconId, byte[]? content, out string contentType)
    {
        contentType = "";
        if (content is null || content.Length is 0 or > MaxBytes || Crc32(content) != iconId)
        {
            return false;
        }

        var data = content.AsSpan();
        int width, height;
        if (data.Length >= 24 && data.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) &&
            data[12..16].SequenceEqual("IHDR"u8))
        {
            contentType = "image/png";
            width = BinaryPrimitives.ReadInt32BigEndian(data[16..]);
            height = BinaryPrimitives.ReadInt32BigEndian(data[20..]);
        }
        else if (data.Length >= 10 && (data.StartsWith("GIF87a"u8) || data.StartsWith("GIF89a"u8)))
        {
            contentType = "image/gif";
            width = BinaryPrimitives.ReadUInt16LittleEndian(data[6..]);
            height = BinaryPrimitives.ReadUInt16LittleEndian(data[8..]);
        }
        else if (data.Length >= 4 && data[0] == 0xFF && data[1] == 0xD8 && TryReadJpegSize(data, out width, out height))
        {
            contentType = "image/jpeg";
        }
        else
        {
            return false;
        }

        return width is > 0 and <= MaxDimension && height is > 0 and <= MaxDimension;
    }

    private static bool TryReadJpegSize(ReadOnlySpan<byte> data, out int width, out int height)
    {
        width = height = 0;
        var offset = 2;
        while (offset + 4 <= data.Length && data[offset] == 0xFF)
        {
            var marker = data[offset + 1];
            if (marker == 0xFF)
            {
                offset++;
                continue;
            }
            var length = BinaryPrimitives.ReadUInt16BigEndian(data[(offset + 2)..]);
            // Start-of-frame markers, excluding the Huffman, reserved and arithmetic-coding tables.
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                if (offset + 9 > data.Length)
                {
                    return false;
                }
                height = BinaryPrimitives.ReadUInt16BigEndian(data[(offset + 5)..]);
                width = BinaryPrimitives.ReadUInt16BigEndian(data[(offset + 7)..]);
                return true;
            }
            if (length < 2)
            {
                return false;
            }
            offset += 2 + length;
        }
        return false;
    }

    internal static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = uint.MaxValue;
        foreach (var value in data)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc >> 1) ^ (0xEDB88320u & (0u - (crc & 1)));
            }
        }
        return ~crc;
    }
}

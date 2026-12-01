/* Bookmarkarr is licensed under the GNU AGPL v3 or later. */
using System.Buffers.Binary;

namespace Bookmarkarr.Infrastructure.Images.Validation;

/// <summary>Reads dimensions for supported cover formats without decoding untrusted pixels.</summary>
internal static class ImageHeaderDimensions
{
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];

    public static ImageDimensions? Identify(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 24 && bytes.StartsWith(PngSignature) && bytes.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            return Dimensions(BinaryPrimitives.ReadInt32BigEndian(bytes[16..]), BinaryPrimitives.ReadInt32BigEndian(bytes[20..]));
        }

        if (bytes.Length >= 10 && (bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8)))
        {
            return Dimensions(BinaryPrimitives.ReadUInt16LittleEndian(bytes[6..]), BinaryPrimitives.ReadUInt16LittleEndian(bytes[8..]));
        }

        if (bytes.Length >= 12 && bytes.StartsWith("RIFF"u8) && bytes.Slice(8, 4).SequenceEqual("WEBP"u8))
        {
            return ReadWebP(bytes);
        }

        return bytes.Length >= 2 && bytes[0] == 0xff && bytes[1] == 0xd8 ? ReadJpeg(bytes[2..]) : null;
    }

    private static ImageDimensions? ReadJpeg(ReadOnlySpan<byte> bytes)
    {
        var offset = 0;
        while (offset < bytes.Length && bytes[offset++] == 0xff)
        {
            while (offset < bytes.Length && bytes[offset] == 0xff)
            {
                offset++;
            }
            if (offset >= bytes.Length)
            {
                return null;
            }

            var marker = bytes[offset++];
            if (marker is 0xd9 or 0xda || offset + 2 > bytes.Length)
            {
                return null;
            }
            if (marker is 0x01 or >= 0xd0 and <= 0xd7)
            {
                continue;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(bytes[offset..]);
            if (length < 2 || length > bytes.Length - offset)
            {
                return null;
            }
            if (length >= 7 && marker is >= 0xc0 and <= 0xcf and not (0xc4 or 0xc8 or 0xcc))
            {
                return Dimensions(BinaryPrimitives.ReadUInt16BigEndian(bytes[(offset + 5)..]),
                    BinaryPrimitives.ReadUInt16BigEndian(bytes[(offset + 3)..]));
            }
            offset += length;
        }
        return null;
    }

    private static ImageDimensions? ReadWebP(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 30 && bytes.Slice(12, 4).SequenceEqual("VP8X"u8))
        {
            return Dimensions(1 + Read24(bytes[24..]), 1 + Read24(bytes[27..]));
        }
        if (bytes.Length >= 25 && bytes.Slice(12, 4).SequenceEqual("VP8L"u8) && bytes[20] == 0x2f)
        {
            var packed = BinaryPrimitives.ReadUInt32LittleEndian(bytes[21..]);
            return Dimensions(1 + (int)(packed & 0x3fff), 1 + (int)((packed >> 14) & 0x3fff));
        }
        if (bytes.Length >= 30 && bytes.Slice(12, 4).SequenceEqual("VP8 "u8) &&
            bytes[23] == 0x9d && bytes[24] == 0x01 && bytes[25] == 0x2a)
        {
            return Dimensions(BinaryPrimitives.ReadUInt16LittleEndian(bytes[26..]) & 0x3fff,
                BinaryPrimitives.ReadUInt16LittleEndian(bytes[28..]) & 0x3fff);
        }
        return null;
    }

    private static int Read24(ReadOnlySpan<byte> bytes) => bytes[0] | bytes[1] << 8 | bytes[2] << 16;

    private static ImageDimensions? Dimensions(int width, int height) =>
        width > 0 && height > 0 ? new ImageDimensions(width, height) : null;
}

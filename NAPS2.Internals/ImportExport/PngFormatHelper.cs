using System.Buffers.Binary;

namespace NAPS2.ImportExport;

public static class PngFormatHelper
{
    // PNG format doc: https://www.w3.org/TR/png/

    // Signature (8), then the IHDR chunk which is always first: length (4), "IHDR" (4), width (4), height (4)
    private const int HEADER_LENGTH = 24;

    public static PngHeader? ReadHeader(Stream stream)
    {
        var buf = new byte[HEADER_LENGTH];
        int length = 0;
        int read;
        while (length < buf.Length && (read = stream.Read(buf, length, buf.Length - length)) > 0)
        {
            length += read;
        }
        if (length < HEADER_LENGTH ||
            !buf.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) ||
            !buf.AsSpan(12, 4).SequenceEqual("IHDR"u8))
        {
            return null;
        }
        return new PngHeader(
            BinaryPrimitives.ReadInt32BigEndian(buf.AsSpan(16)),
            BinaryPrimitives.ReadInt32BigEndian(buf.AsSpan(20)));
    }

    public record PngHeader(int Width, int Height);
}

namespace NAPS2.Images.Bitwise;

/// <summary>
/// Copies the area between four corners of the source image to the whole of the destination image, which straightens
/// that area into a rectangle.
///
/// Each destination pixel is looked up in the source, as a mix of the four nearest source pixels. Where the source has
/// more detail than the destination, several lookups are averaged so that thin lines aren't broken up. Anything outside
/// of the source image is white.
/// </summary>
internal class PerspectiveImageOp : BinaryBitwiseImageOp
{
    // The most lookups per destination pixel in each direction
    private const int MAX_SAMPLES = 8;

    private readonly Quad _corners;
    private QuadMapping _mapping;
    private int _samplesX;
    private int _samplesY;

    /// <param name="corners">The corners of the area on the source image.</param>
    public PerspectiveImageOp(Quad corners)
    {
        _corners = corners;
    }

    protected override LockMode SrcLockMode => LockMode.ReadOnly;

    protected override LockMode DstLockMode => LockMode.WriteOnly;

    protected override int GetPartitionSize(BitwiseImageData src, BitwiseImageData dst) => dst.h;

    protected override void ValidateCore(BitwiseImageData src, BitwiseImageData dst)
    {
        if (src.bytesPerPixel == 0 || dst.bytesPerPixel == 0)
        {
            throw new ArgumentException(
                "Can't perform this op on a black & white image; copy it to RGB(A) first.");
        }
        if (src.bytesPerPixel != dst.bytesPerPixel || src.hasAlpha != dst.hasAlpha ||
            src.premultipliedAlpha != dst.premultipliedAlpha)
        {
            throw new ArgumentException("Source and destination pixel formats must match");
        }
        if (src.invertY || dst.invertY)
        {
            throw new ArgumentException("InvertY is not supported");
        }
    }

    protected override void StartCore(BitwiseImageData src, BitwiseImageData dst)
    {
        _mapping = _corners.GetMapping();
        _samplesX = GetSampleCount(Math.Max(_corners.TopLength, _corners.BottomLength) / dst.w);
        _samplesY = GetSampleCount(Math.Max(_corners.LeftLength, _corners.RightLength) / dst.h);
    }

    /// <summary>
    /// Gets the number of lookups needed for a destination pixel that covers the given number of source pixels.
    /// </summary>
    private static int GetSampleCount(double density)
    {
        // The negated comparison also handles NaN
        if (!(density > 1))
        {
            return 1;
        }
        return (int) Math.Min(Math.Ceiling(density - 0.05), MAX_SAMPLES);
    }

    protected override unsafe void PerformCore(BitwiseImageData src, BitwiseImageData dst, int partStart, int partEnd)
    {
        var m = _mapping;
        int samplesX = _samplesX, samplesY = _samplesY;
        double sampleWeight = 1.0 / (samplesX * samplesY);
        int srcW = src.w, srcH = src.h;
        int srcBytes = src.bytesPerPixel, dstBytes = dst.bytesPerPixel;
        bool color = srcBytes != 1;
        bool alpha = src.hasAlpha;
        // With straight (not premultiplied) alpha, each pixel's color counts in proportion to its alpha, or the
        // (arbitrary) color of transparent pixels would bleed into their neighbors
        bool straightAlpha = alpha && !src.premultipliedAlpha;
        // Grayscale only has the one channel, which we treat as red
        int srcR = color ? src.rOff : 0, srcG = src.gOff, srcB = src.bOff, srcA = src.aOff;
        int dstR = color ? dst.rOff : 0, dstG = dst.gOff, dstB = dst.bOff, dstA = dst.aOff;

        for (int y = partStart; y < partEnd; y++)
        {
            var dstRow = dst.ptr + dst.stride * y;
            for (int x = 0; x < dst.w; x++)
            {
                double r = 0, g = 0, b = 0, a = 0;
                for (int sampleY = 0; sampleY < samplesY; sampleY++)
                {
                    double v = (y + (sampleY + 0.5) / samplesY) / dst.h;
                    for (int sampleX = 0; sampleX < samplesX; sampleX++)
                    {
                        double u = (x + (sampleX + 0.5) / samplesX) / dst.w;
                        double w = m.G * u + m.H * v + 1;
                        double srcX = (m.A * u + m.B * v + m.C) / w;
                        double srcY = (m.D * u + m.E * v + m.F) / w;
                        // The negated comparison also handles NaN (from corners that don't make sense)
                        if (!(w > 0 && srcX >= 0 && srcY >= 0 && srcX <= srcW && srcY <= srcH))
                        {
                            r += 255;
                            g += 255;
                            b += 255;
                            a += 255;
                            continue;
                        }

                        // The four nearest pixels, and how much each of them counts. The middle of a pixel is at
                        // 0.5, so at the edge of the image the outermost pixels count in full.
                        double left = Math.Floor(srcX - 0.5), top = Math.Floor(srcY - 0.5);
                        double weightX = srcX - 0.5 - left, weightY = srcY - 0.5 - top;
                        int x0 = Math.Max((int) left, 0), x1 = Math.Min((int) left + 1, srcW - 1);
                        int y0 = Math.Max((int) top, 0), y1 = Math.Min((int) top + 1, srcH - 1);
                        var row0 = src.ptr + src.stride * y0;
                        var row1 = src.ptr + src.stride * y1;
                        var p00 = row0 + x0 * srcBytes;
                        var p10 = row0 + x1 * srcBytes;
                        var p01 = row1 + x0 * srcBytes;
                        var p11 = row1 + x1 * srcBytes;
                        double w00 = (1 - weightX) * (1 - weightY);
                        double w10 = weightX * (1 - weightY);
                        double w01 = (1 - weightX) * weightY;
                        double w11 = weightX * weightY;

                        if (straightAlpha)
                        {
                            w00 *= *(p00 + srcA) / 255.0;
                            w10 *= *(p10 + srcA) / 255.0;
                            w01 *= *(p01 + srcA) / 255.0;
                            w11 *= *(p11 + srcA) / 255.0;
                            a += (w00 + w10 + w01 + w11) * 255;
                        }
                        else if (alpha)
                        {
                            a += w00 * *(p00 + srcA) + w10 * *(p10 + srcA) + w01 * *(p01 + srcA) + w11 * *(p11 + srcA);
                        }
                        r += w00 * *(p00 + srcR) + w10 * *(p10 + srcR) + w01 * *(p01 + srcR) + w11 * *(p11 + srcR);
                        if (color)
                        {
                            g += w00 * *(p00 + srcG) + w10 * *(p10 + srcG) + w01 * *(p01 + srcG) + w11 * *(p11 + srcG);
                            b += w00 * *(p00 + srcB) + w10 * *(p10 + srcB) + w01 * *(p01 + srcB) + w11 * *(p11 + srcB);
                        }
                    }
                }

                // With straight alpha the colors were added up in proportion to their alpha, so that's divided out
                double colorWeight = !straightAlpha ? sampleWeight : a > 0 ? 255 / a : 0;
                var dstPixel = dstRow + x * dstBytes;
                *(dstPixel + dstR) = ToByte(r * colorWeight);
                if (color)
                {
                    *(dstPixel + dstG) = ToByte(g * colorWeight);
                    *(dstPixel + dstB) = ToByte(b * colorWeight);
                }
                if (alpha)
                {
                    *(dstPixel + dstA) = ToByte(a * sampleWeight);
                }
            }
        }
    }

    private static byte ToByte(double value) => (byte) Math.Min(value + 0.5, 255);
}

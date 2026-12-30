namespace NAPS2.Images.Bitwise;

/// <summary>
/// Stretches each color channel to the full 0-255 range. This fixes low contrast and removes color casts, e.g. for faded
/// photos or yellowed paper.
/// </summary>
internal class AutoLevelsOp : UnaryBitwiseImageOp
{
    // The proportion of the darkest and of the brightest values in each channel that we ignore when looking for the
    // range, so that a few outliers (e.g. dust) don't prevent the correction.
    private const double CLIP = 0.005;

    // If any channel has a smaller range than this, we consider the image to be blank (or a single color) and leave it
    // as-is, as stretching would only amplify noise.
    private const int MIN_RANGE = 32;

    /// <summary>
    /// Performs this operation including pre-processing steps.
    /// </summary>
    /// <param name="image"></param>
    public static void PerformFullOp(IMemoryImage image)
    {
        var preOp = new AutoLevelsPreOp();
        preOp.Perform(image);
        new AutoLevelsOp(preOp).Perform(image);
    }

    private readonly bool _valid;
    private readonly byte[] _rTable;
    private readonly byte[] _gTable;
    private readonly byte[] _bTable;

    public AutoLevelsOp(AutoLevelsPreOp preOp)
    {
        var (rMin, rMax) = GetRange(preOp.RCounts);
        var (gMin, gMax) = GetRange(preOp.GCounts);
        var (bMin, bMax) = GetRange(preOp.BCounts);
        _valid = rMax - rMin >= MIN_RANGE && gMax - gMin >= MIN_RANGE && bMax - bMin >= MIN_RANGE;
        _rTable = BuildLookupTable(rMin, rMax);
        _gTable = BuildLookupTable(gMin, gMax);
        _bTable = BuildLookupTable(bMin, bMax);
    }

    private static (int min, int max) GetRange(long[] counts)
    {
        var clipCount = counts.Sum() * CLIP;
        int min = 0, max = 255;
        for (long cumul = counts[min]; min < 255 && cumul <= clipCount; cumul += counts[min])
        {
            min++;
        }
        for (long cumul = counts[max]; max > 0 && cumul <= clipCount; cumul += counts[max])
        {
            max--;
        }
        return (min, max);
    }

    private static byte[] BuildLookupTable(int min, int max)
    {
        var table = new byte[256];
        for (int i = 0; i < 256; i++)
        {
            table[i] = (byte) (i <= min ? 0 : i >= max ? 255 : (i - min) * 255 / (max - min));
        }
        return table;
    }

    protected override unsafe void PerformCore(BitwiseImageData data, int partStart, int partEnd)
    {
        if (!_valid) return;
        bool gray = data.bytesPerPixel == 1;
        for (int i = partStart; i < partEnd; i++)
        {
            var row = data.ptr + data.stride * i;
            for (int j = 0; j < data.w; j++)
            {
                var pixel = row + j * data.bytesPerPixel;
                if (gray)
                {
                    *pixel = _rTable[*pixel];
                }
                else
                {
                    *(pixel + data.rOff) = _rTable[*(pixel + data.rOff)];
                    *(pixel + data.gOff) = _gTable[*(pixel + data.gOff)];
                    *(pixel + data.bOff) = _bTable[*(pixel + data.bOff)];
                }
            }
        }
    }
}

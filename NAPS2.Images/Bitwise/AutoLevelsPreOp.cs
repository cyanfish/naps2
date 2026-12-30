namespace NAPS2.Images.Bitwise;

/// <summary>
/// Performs pre-processing for the AutoLevelsOp.
/// </summary>
internal class AutoLevelsPreOp : UnaryBitwiseImageOp
{
    public long[] RCounts { get; } = new long[256];
    public long[] GCounts { get; } = new long[256];
    public long[] BCounts { get; } = new long[256];

    protected override LockMode LockMode => LockMode.ReadOnly;

    protected override unsafe void PerformCore(BitwiseImageData data, int partStart, int partEnd)
    {
        var rCounts = new long[256];
        var gCounts = new long[256];
        var bCounts = new long[256];
        for (int i = partStart; i < partEnd; i++)
        {
            var row = data.ptr + data.stride * i;
            for (int j = 0; j < data.w; j++)
            {
                var pixel = row + j * data.bytesPerPixel;
                rCounts[*(pixel + data.rOff)]++;
                gCounts[*(pixel + data.gOff)]++;
                bCounts[*(pixel + data.bOff)]++;
            }
        }
        lock (this)
        {
            for (int i = 0; i < 256; i++)
            {
                RCounts[i] += rCounts[i];
                GCounts[i] += gCounts[i];
                BCounts[i] += bCounts[i];
            }
        }
    }
}

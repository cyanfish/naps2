using NAPS2.Serialization;
using Xunit;

namespace NAPS2.Sdk.Tests.Images;

public class TransformSerializationTests : ContextualTests
{
    private const double TOLERANCE = 0.0001;

    [Fact]
    public void TransformSerialization()
    {
        var serializer = new XmlSerializer<List<Transform>>();
        var original = new List<Transform>
        {
            new BlackWhiteTransform(1),
            new BrightnessTransform(2),
            new CropTransform(4,5,6,7,8,9),
            new HueTransform(10),
            new RotationTransform(11.1),
            new SaturationTransform(12),
            new ScaleTransform(13.1),
            new SharpenTransform(14),
            new ThumbnailTransform(15),
            new TrueContrastTransform(16),
            new ResolutionTransform(17.5f),
            new FileFormatTransform(ImageFileFormat.Jpeg),
            new PerspectiveTransform(18.5, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29)
        };

        var doc = serializer.SerializeToXDocument(original);
        var copy = serializer.DeserializeFromXDocument(doc);

        Assert.Equal(original.Count, copy.Count);
        Assert.True(copy[0] is BlackWhiteTransform bwt && bwt.Threshold == 1);
        Assert.True(copy[1] is BrightnessTransform bt && bt.Brightness == 2);
        Assert.True(copy[2] is CropTransform crt && crt.Left == 4 && crt.Right == 5 && crt.Top == 6 && crt.Bottom == 7 && crt.OriginalWidth == 8 && crt.OriginalHeight == 9);
        Assert.True(copy[3] is HueTransform ht && ht.HueShift == 10);
        Assert.True(copy[4] is RotationTransform rt && Math.Abs(rt.Angle - 11.1) < TOLERANCE);
        Assert.True(copy[5] is SaturationTransform st && st.Saturation == 12);
        Assert.True(copy[6] is ScaleTransform sct && Math.Abs(sct.ScaleFactor - 13.1) < TOLERANCE);
        Assert.True(copy[7] is SharpenTransform sht && sht.Sharpness == 14);
        Assert.True(copy[8] is ThumbnailTransform tt && tt.Size == 15);
        Assert.True(copy[9] is TrueContrastTransform tct && tct.Contrast == 16);
        Assert.True(copy[10] is ResolutionTransform rst && Math.Abs(rst.Dpi - 17.5) < TOLERANCE);
        Assert.True(copy[11] is FileFormatTransform fft && fft.Format == ImageFileFormat.Jpeg);
        Assert.Equal(original[12], copy[12]);
    }

    [Fact]
    public void KnownTypesIncludesAllTransforms()
    {
        var allTransformTypes = typeof(Transform).Assembly.GetTypes()
            .Where(t => typeof(Transform).IsAssignableFrom(t))
            .ToHashSet();
        Assert.Equal(allTransformTypes, Transform.KnownTypes.ToHashSet());
    }
}
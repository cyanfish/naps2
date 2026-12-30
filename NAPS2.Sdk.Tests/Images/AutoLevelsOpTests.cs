using NAPS2.Images.Bitwise;
using NAPS2.Sdk.Tests.Asserts;
using Xunit;
using static NAPS2.Sdk.Tests.Images.SyntheticImageGenerator;

namespace NAPS2.Sdk.Tests.Images;

public class AutoLevelsOpTests : ContextualTests
{
    private const int W = 100;
    private const int H = 100;

    [Theory]
    [MemberData(nameof(ColorFormats))]
    public void LowContrast(ImagePixelFormat pixelFormat)
    {
        var image = CreatePage(pixelFormat, (200, 200, 200), (60, 60, 60));

        AutoLevelsOp.PerformFullOp(image);

        Assert.Equal(WHITE, GetPixel(image, 0, 0));
        Assert.Equal(BLACK, GetPixel(image, W / 2, H / 2));
    }

    [Theory]
    [InlineData(ImagePixelFormat.ARGB32)]
    [InlineData(ImagePixelFormat.RGB24)]
    public void ColorCast(ImagePixelFormat pixelFormat)
    {
        // Each channel is stretched on its own, so a tint across the whole range is removed
        var image = CreatePage(pixelFormat, (240, 225, 190), (50, 45, 40));

        AutoLevelsOp.PerformFullOp(image);

        Assert.Equal(WHITE, GetPixel(image, 0, 0));
        Assert.Equal(BLACK, GetPixel(image, W / 2, H / 2));
    }

    [Fact]
    public void OutliersAreIgnored()
    {
        // 0.2% each of pure black and pure white (e.g. dust) must not prevent the correction
        var image = CreateSyntheticImage(ImageContext, ImagePixelFormat.RGB24, W, H, (200, 200, 200), x =>
        {
            FillRect(x, W * 3 / 10, 0, W * 7 / 10, H, (60, 60, 60));
            FillRect(x, 0, 0, 5, 4, BLACK);
            FillRect(x, 0, 10, 5, 14, WHITE);
        });

        AutoLevelsOp.PerformFullOp(image);

        Assert.Equal(WHITE, GetPixel(image, 0, H - 1));
        Assert.Equal(BLACK, GetPixel(image, W / 2, H / 2));
    }

    [Theory]
    [MemberData(nameof(ColorFormats))]
    public void FullRange(ImagePixelFormat pixelFormat)
    {
        var image = CreateSyntheticImage(ImageContext, pixelFormat, W, H, WHITE, x =>
        {
            FillRect(x, 0, 0, W / 4, H, BLACK);
            FillRect(x, W / 4, 0, W / 2, H, (100, 100, 100));
        });

        AutoLevelsOp.PerformFullOp(image);

        Assert.Equal((100, 100, 100), GetPixel(image, W / 3, H / 2));
    }

    [Theory]
    [MemberData(nameof(ColorFormats))]
    public void BlankPage(ImagePixelFormat pixelFormat)
    {
        // There's nothing to stretch except for noise, so the image is left unchanged
        var image = CreatePage(pixelFormat, (230, 230, 230), (222, 222, 222));

        AutoLevelsOp.PerformFullOp(image);

        Assert.Equal((230, 230, 230), GetPixel(image, 0, 0));
        Assert.Equal((222, 222, 222), GetPixel(image, W / 2, H / 2));
    }

    [Fact]
    public void CorrectionTransformRestoresFadedPhoto()
    {
        var original = LoadImage(ImageResources.dog);
        var faded = LoadImage(ImageResources.dog);
        AddWarmCast(faded);
        ImageAsserts.NotSimilar(original, faded);

        var corrected = faded.PerformTransform(new CorrectionTransform(CorrectionMode.AutoLevels));

        ImageAsserts.Similar(original, corrected, 15);
    }

    private IMemoryImage CreatePage(ImagePixelFormat pixelFormat, (int, int, int) paper, (int, int, int) text) =>
        CreateSyntheticImage(ImageContext, pixelFormat, W, H, paper,
            image => FillRect(image, W * 3 / 10, 0, W * 7 / 10, H, text));

    private static unsafe void AddWarmCast(IMemoryImage image)
    {
        using var lockState = image.Lock(LockMode.ReadWrite, out var data);
        for (int y = 0; y < data.h; y++)
        {
            for (int x = 0; x < data.w; x++)
            {
                var pixel = data.ptr + data.stride * y + data.bytesPerPixel * x;
                *(pixel + data.rOff) = (byte) (80 + *(pixel + data.rOff) * 140 / 255);
                *(pixel + data.gOff) = (byte) (60 + *(pixel + data.gOff) * 130 / 255);
                *(pixel + data.bOff) = (byte) (40 + *(pixel + data.bOff) * 110 / 255);
            }
        }
    }

    private static unsafe (int, int, int) GetPixel(IMemoryImage image, int x, int y)
    {
        using var lockState = image.Lock(LockMode.ReadOnly, out var data);
        var pixel = data.ptr + data.stride * y + data.bytesPerPixel * x;
        return (*(pixel + data.rOff), *(pixel + data.gOff), *(pixel + data.bOff));
    }

    public static IEnumerable<object[]> ColorFormats =
    [
        new object[] { ImagePixelFormat.ARGB32 },
        new object[] { ImagePixelFormat.RGB24 },
        new object[] { ImagePixelFormat.Gray8 }
    ];
}

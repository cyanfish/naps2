using NAPS2.Images.Bitwise;
using NAPS2.Sdk.Tests.Asserts;
using Xunit;
using static NAPS2.Sdk.Tests.Images.SyntheticImageGenerator;

namespace NAPS2.Sdk.Tests.Images;

public class PerspectiveTransformTests : ContextualTests
{
    [Fact]
    public void Null()
    {
        var original = LoadImage(ImageResources.dog);
        var expected = LoadImage(ImageResources.dog);

        var transformed = original.PerformTransform(new PerspectiveTransform());

        Assert.Same(original, transformed);
        ImageAsserts.Similar(expected, transformed, ImageAsserts.NULL_RMSE_THRESHOLD);
    }

    [Fact]
    public void IsNull()
    {
        Assert.True(new PerspectiveTransform().IsNull);
        Assert.True(new PerspectiveTransform(0, 0, 100, 0, 100, 50, 0, 50, 100, 50, 100, 50).IsNull);
        // Without the original size, we don't know if the corners are those of the whole image
        Assert.False(new PerspectiveTransform(0, 0, 100, 0, 100, 50, 0, 50, 100, 50).IsNull);
        Assert.False(new PerspectiveTransform(0, 0, 100, 0, 100, 50, 0, 50, 200, 100, 100, 50).IsNull);
        Assert.False(new PerspectiveTransform(0, 0, 100, 0, 100, 50, 0, 49, 100, 50, 100, 50).IsNull);
    }

    [Fact]
    public void WholeImage()
    {
        var original = LoadImage(ImageResources.dog);
        var expected = LoadImage(ImageResources.dog);

        var transformed = original.PerformTransform(
            new PerspectiveTransform(0, 0, 788, 0, 788, 525, 0, 525, 788, 525));

        ImageAsserts.Similar(expected, transformed, ImageAsserts.NULL_RMSE_THRESHOLD);
        Assert.Equal(ImageFileFormat.Jpeg, transformed.OriginalFileFormat);
        AssertOwnership(original, transformed);
    }

    [Fact]
    public void RectangleMatchesCrop()
    {
        var original = LoadImage(ImageResources.dog);
        var expected = LoadImage(ImageResources.dog).PerformTransform(new CropTransform(10, 20, 15, 5));

        var transformed = original.PerformTransform(
            new PerspectiveTransform(10, 15, 768, 15, 768, 520, 10, 520, 758, 505));

        ImageAsserts.Similar(expected, transformed, ImageAsserts.NULL_RMSE_THRESHOLD);
        AssertOwnership(original, transformed);
    }

    [Fact]
    public void FirstCornerBecomesTopLeft()
    {
        Rgb red = (255, 0, 0), green = (0, 255, 0), blue = (0, 0, 255);
        var image = CreateSyntheticImage(ImageContext, ImagePixelFormat.RGB24, 100, 60, WHITE, image =>
        {
            FillRect(image, 0, 0, 50, 30, red);
            FillRect(image, 50, 0, 100, 30, green);
            FillRect(image, 50, 30, 100, 60, blue);
        });

        // Starting with the bottom left corner turns the image a quarter clockwise
        var transformed = image.PerformTransform(new PerspectiveTransform(0, 60, 0, 0, 100, 0, 100, 60, 60, 100));

        Assert.Equal(60, transformed.Width);
        Assert.Equal(100, transformed.Height);
        ImageAsserts.PixelColors(transformed, new ImageAsserts.PixelColorData
        {
            { (0, 0), WHITE },
            { (29, 49), WHITE },
            { (30, 0), red },
            { (59, 49), red },
            { (59, 50), green },
            { (30, 99), green },
            { (29, 50), blue },
            { (0, 99), blue }
        });
    }

    [Theory]
    [InlineData(0.5, 0, 0)]
    [InlineData(0, -0.4, 0.1)]
    [InlineData(0.4, 0.3, -0.2)]
    public void StraightensPhoto(double tiltX, double tiltY, double turn)
    {
        var page = LoadImage(ImageResources.dog);
        var camera = new TestCamera(1600, 1200, 0.8);
        var photo = camera.Photograph(page, tiltX, tiltY, turn, GRAY);
        var corners = camera.Project(page.Width, page.Height, tiltX, tiltY, turn);

        var transformed = photo.PerformTransform(
            new PerspectiveTransform(corners, page.Width, page.Height, photo.Width, photo.Height));

        ImageAsserts.Similar(page, transformed);
        AssertOwnership(photo, transformed);
    }

    [Theory]
    [InlineData(0.5, 0, 0)]
    [InlineData(0, -0.4, 0.1)]
    [InlineData(0.4, 0.3, -0.2)]
    public void FromCornersKeepsProportionsAndDetail(double tiltX, double tiltY, double turn)
    {
        var page = LoadImage(ImageResources.dog);
        var camera = new TestCamera(1600, 1200, 0.8);
        var corners = camera.Project(page.Width, page.Height, tiltX, tiltY, turn);

        var transform = PerspectiveTransform.FromCorners(
            corners.TopLeft.X, corners.TopLeft.Y, corners.TopRight.X, corners.TopRight.Y,
            corners.BottomRight.X, corners.BottomRight.Y, corners.BottomLeft.X, corners.BottomLeft.Y,
            1600, 1200);

        Assert.Equal(1600, transform.OriginalWidth);
        Assert.Equal(1200, transform.OriginalHeight);
        Assert.Equal(page.Width / (double) page.Height, transform.Width / (double) transform.Height, 0.01);
        // No side of the page gets fewer pixels than it has in the photo
        Assert.True(transform.Width >= Math.Floor(Math.Max(corners.TopLength, corners.BottomLength)));
        Assert.True(transform.Height >= Math.Floor(Math.Max(corners.LeftLength, corners.RightLength)));
    }

    [Fact]
    public void WithDifferentOriginal()
    {
        var page = LoadImage(ImageResources.dog);
        var camera = new TestCamera(1600, 1200, 0.8);
        var photo = camera.Photograph(page, 0.4, 0.3, -0.2, GRAY);
        var corners = camera.Project(page.Width, page.Height, 0.4, 0.3, -0.2).Scale(2, 2);

        var transformed = photo.PerformTransform(
            new PerspectiveTransform(corners, page.Width * 2, page.Height * 2, photo.Width * 2, photo.Height * 2));

        ImageAsserts.Similar(page, transformed);
    }

    [Fact]
    public void OutsideOfImageIsWhite()
    {
        var image = CreateSyntheticImage(ImageContext, ImagePixelFormat.RGB24, 100, 100, BLACK);

        var transformed = image.PerformTransform(
            new PerspectiveTransform(-50, -50, 150, -50, 150, 150, -50, 150, 200, 200));

        ImageAsserts.PixelColors(transformed, new ImageAsserts.PixelColorData
        {
            { (10, 10), WHITE },
            { (48, 100), WHITE },
            { (100, 151), WHITE },
            { (190, 190), WHITE },
            { (51, 51), BLACK },
            { (100, 100), BLACK },
            { (148, 148), BLACK }
        });
    }

    [Fact]
    public void SmallerResultKeepsThinLines()
    {
        // Alternating dark and light columns, which should become an even gray rather than a pattern that depends on
        // which columns happen to be looked up
        var image = CreateSyntheticImage(ImageContext, ImagePixelFormat.RGB24, 400, 40, 230, image =>
        {
            for (int x = 0; x < 400; x += 2)
            {
                FillRect(image, x, 0, x + 1, 40, 30);
            }
        });

        var transformed = image.PerformTransform(new PerspectiveTransform(0, 0, 400, 0, 400, 40, 0, 40, 100, 10));

        Assert.Equal(100, transformed.Width);
        Assert.Equal(10, transformed.Height);
        using var pixelReader = new RgbPixelReader(transformed);
        for (int x = 0; x < 100; x++)
        {
            Assert.InRange(pixelReader[5, x].r, 128, 132);
        }
    }

    [Theory]
    [MemberData(nameof(EdgeDetectionSyntheticTests.AllFormats), MemberType = typeof(EdgeDetectionSyntheticTests))]
    public void KeepsPixelFormat(ImagePixelFormat pixelFormat)
    {
        // A light and a dark color, which are still different in grayscale and in black & white
        bool blackWhite = pixelFormat == ImagePixelFormat.BW1;
        var image = CreateSyntheticImage(ImageContext, blackWhite ? ImagePixelFormat.RGB24 : pixelFormat, 200, 200,
            (0, 0, 128), image =>
            {
                FillRect(image, 0, 0, 100, 200, (255, 255, 128));
            });
        if (blackWhite)
        {
            image = image.PerformTransform(new BlackWhiteTransform());
        }
        image.SetResolution(300, 300);
        var expectedFormat = image.PixelFormat;
        Rgb light, dark;
        using (var pixelReader = new RgbPixelReader(image))
        {
            light = pixelReader[100, 50];
            dark = pixelReader[100, 150];
        }

        var transformed = image.PerformTransform(
            new PerspectiveTransform(20, 30, 180, 10, 190, 170, 10, 190, 160, 160));

        Assert.Equal(expectedFormat, transformed.PixelFormat);
        Assert.Equal(300, transformed.HorizontalResolution, 2);
        Assert.Equal(300, transformed.VerticalResolution, 2);
        ImageAsserts.PixelColors(transformed, new ImageAsserts.PixelColorData
        {
            { (10, 10), light },
            { (40, 150), light },
            { (120, 10), dark },
            { (150, 150), dark }
        });
        if (blackWhite)
        {
            // The pixels where the colors meet are a mix of both, but the result has to stay black & white
            transformed.LogicalPixelFormat = ImagePixelFormat.Unknown;
            Assert.Equal(ImagePixelFormat.BW1, transformed.UpdateLogicalPixelFormat());
        }
    }

    [Fact]
    public void KeepsTransparency()
    {
        // The left half is transparent red and the right half is solid blue
        var pixels = new byte[200 * 200 * 4];
        for (int i = 0; i < 200 * 200; i++)
        {
            bool left = i % 200 < 100;
            pixels[i * 4] = (byte) (left ? 255 : 0);
            pixels[i * 4 + 2] = (byte) (left ? 0 : 255);
            pixels[i * 4 + 3] = (byte) (left ? 0 : 255);
        }
        var image = ImageContext.Create(200, 200, ImagePixelFormat.ARGB32);
        new CopyBitwiseImageOp().Perform(pixels, new PixelInfo(200, 200, SubPixelType.Rgba), image);

        var transformed = image.PerformTransform(
            new PerspectiveTransform(20, 30, 180, 10, 190, 170, 10, 190, 160, 160));

        Assert.Equal(ImagePixelFormat.ARGB32, transformed.PixelFormat);
        var result = new byte[160 * 160 * 4];
        new CopyBitwiseImageOp().Perform(transformed, result, new PixelInfo(160, 160, SubPixelType.Rgba));
        for (int x = 0; x < 160; x++)
        {
            // Where the halves meet the pixels are partly transparent, but the red of the transparent pixels doesn't
            // mix with the blue
            int i = (80 * 160 + x) * 4;
            var (r, g, b, a) = (result[i], result[i + 1], result[i + 2], result[i + 3]);
            Assert.True(r == 0 && g == 0 && b == (a == 0 ? 0 : 255), $"Unexpected color ({r}, {g}, {b}, {a}) at {x}");
        }
        Assert.Equal(0, result[(80 * 160 + 10) * 4 + 3]);
        Assert.Equal(255, result[(80 * 160 + 150) * 4 + 3]);
    }

    [Fact]
    public void NonsenseCorners()
    {
        var image = CreateSyntheticImage(ImageContext, ImagePixelFormat.RGB24, 100, 100, BLACK);

        var transformed = image.PerformTransform(
            new PerspectiveTransform(50, 50, 50, 50, double.NaN, 50, 50, 50, 20, 30));

        Assert.Equal(20, transformed.Width);
        Assert.Equal(30, transformed.Height);
    }

    private void AssertOwnership(IMemoryImage original, IMemoryImage transformed)
    {
        Assert.False(IsDisposed(transformed));
        transformed.Dispose();
        Assert.True(IsDisposed(original));
    }
}

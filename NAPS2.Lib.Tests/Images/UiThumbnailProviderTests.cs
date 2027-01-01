using NAPS2.Sdk.Tests;
using Xunit;

namespace NAPS2.Lib.Tests.Images;

public class UiThumbnailProviderTests : ContextualTests
{
    [Fact]
    public void ReadSizeFromHeader()
    {
        Assert.Equal((788, 525), ReadSize("a.jpg", ImageResources.dog));
        Assert.Equal((788, 525), ReadSize("b.jpg", ImageResources.dog_progressive));
        Assert.Equal((788, 525), ReadSize("c.jpg", ImageResources.dog_exif));
        Assert.Equal((788, 525), ReadSize("d.png", ImageResources.dog_png));
        Assert.Null(ReadSize("e.bmp", ImageResources.dog_bmp));
    }

    [Fact]
    public void ApplyTransforms()
    {
        Assert.Equal((500, 1000), UiThumbnailProvider.ApplyTransforms(1000, 500, [
            new BrightnessTransform(100),
            new RotationTransform(90)
        ]));
        Assert.Equal((500, 800), UiThumbnailProvider.ApplyTransforms(2000, 1000, [
            new CropTransform(100, 100, 0, 0, 1000, 500),
            new RotationTransform(270),
            new ScaleTransform(0.5)
        ]));
        Assert.Equal((300, 200), UiThumbnailProvider.ApplyTransforms(1000, 500, [
            new RotationTransform(10),
            new ResizeTransform(300, 200)
        ]));
        Assert.Equal((300, 100), UiThumbnailProvider.ApplyTransforms(2000, 1000, [
            new PerspectiveTransform(10, 20, 400, 30, 390, 480, 20, 470, 150, 50, 1000, 500),
            new PerspectiveTransform()
        ]));
    }

    private (int, int)? ReadSize(string fileName, byte[] data)
    {
        var path = Path.Combine(FolderPath, fileName);
        File.WriteAllBytes(path, data);
        return UiThumbnailProvider.ReadSizeFromHeader(path);
    }
}

using NAPS2.Images;
using NAPS2.Ocr;
using NAPS2.Sdk.Tests;
using Xunit;

namespace NAPS2.Lib.Tests.Images;

public class AutoRotateOperationTests : ContextualTests
{
    private readonly UiImageList _imageList = new();

    public AutoRotateOperationTests()
    {
        SetUpOcr();
    }

    [Fact]
    public async Task RotatesAndDeskews()
    {
        var image = await Run(LoadImage(BinaryResources.ocr_test).PerformTransform(new RotationTransform(87)));
        var transform = Assert.IsType<RotationTransform>(Assert.Single(image.TransformState.Transforms));
        Assert.InRange(transform.Angle, 272.7, 273.3);
    }

    [Fact]
    public async Task LeavesPageWithoutClearOrientation()
    {
        var image = await Run(LoadImage(ImageResources.dog));
        Assert.True(image.TransformState.IsEmpty);
    }

    [Fact]
    public async Task CanUndo()
    {
        var image = await Run(LoadImage(BinaryResources.ocr_test).PerformTransform(new RotationTransform(180)));
        Assert.False(image.TransformState.IsEmpty);
        await _imageList.Undo();
        Assert.True(image.TransformState.IsEmpty);
    }

    private async Task<UiImage> Run(IMemoryImage memoryImage)
    {
        var image = new UiImage(ScanningContext.CreateProcessedImage(memoryImage));
        var op = new AutoRotateOperation(ScanningContext);
        var autoRotateParams = new AutoRotateParams { OcrParams = new OcrParams("eng", OcrMode.Fast) };
        Assert.True(op.Start(_imageList, [image], autoRotateParams));
        Assert.True(await op.Success);
        return image;
    }
}

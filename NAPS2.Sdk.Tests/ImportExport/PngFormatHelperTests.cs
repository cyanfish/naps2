using NAPS2.ImportExport;
using Xunit;

namespace NAPS2.Sdk.Tests.ImportExport;

public class PngFormatHelperTests
{
    [Fact]
    public void ReadHeader()
    {
        var header = PngFormatHelper.ReadHeader(new MemoryStream(ImageResources.dog_png));
        Assert.NotNull(header);
        Assert.Equal(788, header.Width);
        Assert.Equal(525, header.Height);
    }

    [Fact]
    public void NotPng()
    {
        Assert.Null(PngFormatHelper.ReadHeader(new MemoryStream(ImageResources.dog)));
    }
}

using System.Collections.Immutable;
using NAPS2.Ocr;
using Xunit;

namespace NAPS2.Sdk.Tests.Ocr;

public class AutoRotatorTests
{
    [Theory]
    [InlineData(200, false, 20, false, 0)]
    [InlineData(200, true, 20, false, 270)]
    [InlineData(20, false, 200, false, 180)]
    [InlineData(20, false, 200, true, 90)]
    // Not clear enough
    [InlineData(200, false, 100, false, null)]
    // Not enough text
    [InlineData(40, false, 0, false, null)]
    [InlineData(0, false, 0, false, null)]
    public void GetRotation(int letters, bool sideways, int flippedLetters, bool flippedSideways, int? expected)
    {
        var rotation = AutoRotator.GetRotation(
            CreateResult(letters, sideways, 90), CreateResult(flippedLetters, flippedSideways, 90));
        Assert.Equal(expected, rotation);
    }

    [Fact]
    public void IgnoresLowConfidence()
    {
        Assert.Null(AutoRotator.GetRotation(CreateResult(200, false, 40), CreateResult(0, false, 90)));
    }

    [Fact]
    public void OcrFailed()
    {
        Assert.Null(AutoRotator.GetRotation(null, CreateResult(200, false, 90)));
        Assert.Null(AutoRotator.GetRotation(CreateResult(200, false, 90), null));
    }

    private static OcrResult CreateResult(int letters, bool sideways, double confidence)
    {
        var bounds = sideways ? (0, 0, 10, 50) : (0, 0, 50, 10);
        var words = Enumerable.Range(0, letters / 5)
            .Select(_ => new OcrResultElement("words", "eng", false, bounds, 0, 10,
                ImmutableList<OcrResultElement>.Empty) { Confidence = confidence })
            .ToImmutableList();
        return new OcrResult((0, 0, 1000, 1000), words, words);
    }
}

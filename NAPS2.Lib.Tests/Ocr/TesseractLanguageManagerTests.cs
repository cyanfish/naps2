using NAPS2.Ocr;
using NAPS2.Sdk.Tests;
using Xunit;

namespace NAPS2.Lib.Tests.Ocr;

public class TesseractLanguageManagerTests : ContextualTests
{
    private readonly string _legacyBasePath;
    private readonly string _newBasePath;

    public TesseractLanguageManagerTests()
    {
        _legacyBasePath = P("tesseract-4.0.0b4");
        _newBasePath = P("tesseract4");
    }

    [Fact]
    public void UsesNewBasePathOnCleanInstall()
    {
        var manager = new TesseractLanguageManager(FolderPath);
        Assert.Equal(_newBasePath, manager.TessdataBasePath);
    }

    [Fact]
    public void UsesExistingNewBasePath()
    {
        Directory.CreateDirectory(_newBasePath);
        var manager = new TesseractLanguageManager(FolderPath);
        Assert.Equal(_newBasePath, manager.TessdataBasePath);
    }

    [Fact]
    public void UsesLegacyBasePathWhenPresent()
    {
        Directory.CreateDirectory(_legacyBasePath);

        var manager = new TesseractLanguageManager(FolderPath);

        Assert.True(Directory.Exists(_legacyBasePath));
        Assert.False(Directory.Exists(_newBasePath));
        Assert.Equal(_legacyBasePath, manager.TessdataBasePath);
    }

    [Theory]
    [InlineData("", null, null)]
    [InlineData("deu", null, "deu")]
    [InlineData("deu,eng", "", "eng")]
    [InlineData("deu,eng", "deu", "deu")]
    [InlineData("deu,eng", "deu+eng", "deu+eng")]
    [InlineData("deu,eng", "fra", "eng")]
    public void AutoRotateLanguage(string installed, string? preferred, string? expected)
    {
        Directory.CreateDirectory(Path.Combine(_newBasePath, "fast"));
        foreach (var code in installed.Split(',').Where(x => x != ""))
        {
            File.WriteAllText(Path.Combine(_newBasePath, "fast", $"{code}.traineddata"), "");
        }
        var manager = new TesseractLanguageManager(FolderPath);
        Assert.Equal(expected, manager.GetAutoRotateParams(preferred, 0).LanguageCode);
    }

    [Fact]
    public void UsesNewBasePathWhenBothPresent()
    {
        Directory.CreateDirectory(_legacyBasePath);
        Directory.CreateDirectory(_newBasePath);

        var manager = new TesseractLanguageManager(FolderPath);

        Assert.True(Directory.Exists(_legacyBasePath));
        Assert.True(Directory.Exists(_newBasePath));
        Assert.Equal(_newBasePath, manager.TessdataBasePath);
    }
}
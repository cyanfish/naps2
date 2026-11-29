using NAPS2.ImportExport;
using NAPS2.Sdk.Tests;
using NSubstitute;
using Xunit;

namespace NAPS2.Lib.Tests.ImportExport;

public class WriteAccessManagerTests : ContextualTests
{
    private readonly ISandboxBackend _backend;
    private readonly ErrorOutput _errorOutput;
    private readonly WriteAccessManager _manager;

    public WriteAccessManagerTests()
    {
        _backend = Substitute.For<ISandboxBackend>();
        _backend.IsEnabled.Returns(true);
        _backend.GetHostPath(Arg.Any<string>()).Returns(x => x.Arg<string>());
        _errorOutput = Substitute.For<ErrorOutput>();
        _manager = new WriteAccessManager(_backend, _errorOutput);
    }

    [Fact]
    public void Disabled()
    {
        _backend.IsEnabled.Returns(false);
        var path = P("$(YYYY)", "scan.pdf");

        Assert.True(_manager.EnsureWriteAccess(path, out var accessPath, WriteAccessContext.RequireDirectory));
        Assert.Equal(path, accessPath);
        _backend.DidNotReceive().HasAccess(Arg.Any<string>(), out Arg.Any<string?>());
    }

    [Fact]
    public void SingleFileWritable()
    {
        var path = P("scan.pdf");

        Assert.True(_manager.EnsureWriteAccess(path, out var accessPath));
        Assert.Equal(path, accessPath);
        _backend.DidNotReceive().HasAccess(Arg.Any<string>(), out Arg.Any<string?>());
    }

    [Fact]
    public void SingleFileNotWritable_UsesDirectory()
    {
        var path = P("missing", "scan.pdf");
        SetHasAccess(P("missing"), P("granted"));

        Assert.True(_manager.EnsureWriteAccess(path, out var accessPath));
        Assert.Equal(P("granted", "scan.pdf"), accessPath);
        _backend.DidNotReceive().PromptForAccess(Arg.Any<string>());
    }

    [Fact]
    public void MultipleFiles_SkipsSingleFileCheck()
    {
        var path = P("scan.pdf");
        SetHasAccess(FolderPath, FolderPath);

        Assert.True(_manager.EnsureWriteAccess(path, out var accessPath, WriteAccessContext.RequireDirectory));
        Assert.Equal(path, accessPath);
        _backend.Received().HasAccess(FolderPath, out Arg.Any<string?>());
    }

    [Fact]
    public void PlaceholderInDirectory_PromptsForParent()
    {
        var path = P("$(YYYY)", "$(MM)", "scan $(nnnn).pdf");
        _backend.PromptForAccess(FolderPath).Returns(true).AndDoes(_ => SetHasAccess(FolderPath, P("granted")));

        Assert.True(_manager.EnsureWriteAccess(path, out var accessPath));
        Assert.Equal(P("granted", "$(YYYY)", "$(MM)", "scan $(nnnn).pdf"), accessPath);
        _backend.Received().PromptForAccess(FolderPath);
    }

    [Fact]
    public void PromptCancelled()
    {
        _backend.PromptForAccess(FolderPath).Returns(false);

        Assert.False(_manager.EnsureWriteAccess(P("scan.pdf"), out _, WriteAccessContext.RequireDirectory));
        _errorOutput.DidNotReceive().DisplayError(Arg.Any<string>());
    }

    [Fact]
    public void NoAccessAfterPrompt()
    {
        _backend.PromptForAccess(FolderPath).Returns(true);

        Assert.False(_manager.EnsureWriteAccess(P("scan.pdf"), out _, WriteAccessContext.RequireDirectory));
        _errorOutput.Received().DisplayError(string.Format(UiStrings.NoAccess, FolderPath));
    }

    [Fact]
    public void SingleFileSandboxPrivate_UsesDirectory()
    {
        var path = P("scan.pdf");
        _backend.IsPrivatePathInSandbox(path).Returns(true);
        SetHasAccess(FolderPath, P("granted"));

        Assert.True(_manager.EnsureWriteAccess(path, out var accessPath));
        Assert.Equal(P("granted", "scan.pdf"), accessPath);
    }

    [Fact]
    public void NoPermissionAfterPrompt()
    {
        _backend.PromptForAccess(FolderPath).Returns(true);
        _backend.IsMappedToSandbox(FolderPath).Returns(true);

        Assert.False(_manager.EnsureWriteAccess(P("scan.pdf"), out _, WriteAccessContext.RequireDirectory));
        _errorOutput.Received().DisplayError(UiStrings.DontHavePermission + Environment.NewLine + FolderPath);
    }

    private void SetHasAccess(string dirPath, string sandboxDirPath)
    {
        _backend.HasAccess(dirPath, out Arg.Any<string?>()).Returns(x =>
        {
            x[1] = sandboxDirPath;
            return true;
        });
    }
}

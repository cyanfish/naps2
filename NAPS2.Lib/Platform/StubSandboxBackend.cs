using System.Diagnostics.CodeAnalysis;

namespace NAPS2.Platform;

public class StubSandboxBackend : ISandboxBackend
{
    public bool IsEnabled => false;

    public bool HasAccess(string dirPath, [NotNullWhen(true)] out string? sandboxDirPath)
    {
        sandboxDirPath = dirPath;
        return true;
    }

    public bool PromptForAccess(string dirPath) => false;
    public bool IsMappedToSandbox(string dirPath) => true;
    public string GetHostPath(string path) => path;
    public bool IsPrivatePathInSandbox(string path) => false;
    public string GetGrantAccessCommand(string hostPath) => throw new NotSupportedException();
}

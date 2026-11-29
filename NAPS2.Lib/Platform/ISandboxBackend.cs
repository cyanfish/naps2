using System.Diagnostics.CodeAnalysis;

namespace NAPS2.Platform;

/// <summary>
/// Platform-specific checks and prompts for access to a sandbox (i.e. Flatpak), used by
/// <see cref="ImportExport.WriteAccessManager"/>.
/// </summary>
public interface ISandboxBackend
{
    bool IsEnabled { get; }

    bool HasAccess(string dirPath, [NotNullWhen(true)] out string? sandboxDirPath);

    bool PromptForAccess(string dirPath);

    bool IsMappedToSandbox(string dirPath);

    string GetHostPath(string path);
}
using System.Diagnostics.CodeAnalysis;

namespace NAPS2.Platform;

/// <summary>
/// Platform-specific checks and prompts for access to a sandbox (i.e. Flatpak), used by
/// <see cref="ImportExport.WriteAccessManager"/>.
/// </summary>
public interface ISandboxBackend
{
    bool IsEnabled { get; }

    /// <summary>
    /// Checks if the user has provided the sandbox access to the given directory, and if so, the path needed to access
    /// that directory from within the sandbox. 
    /// </summary>
    bool HasAccess(string dirPath, [NotNullWhen(true)] out string? sandboxDirPath);

    /// <summary>
    /// Prompts the user to grant access to the given directory.
    /// </summary>
    bool PromptForAccess(string dirPath);

    /// <summary>
    /// Checks if the given directory is mounted somewhere in the sandbox, even if the user doesn't have normal
    /// filesystem permissions for it. 
    /// </summary>
    bool IsMappedToSandbox(string dirPath);

    /// <summary>
    /// Converts the given path (which may be a host path or a sandbox path) to a host path.
    /// </summary>
    string GetHostPath(string path);

    /// <summary>
    /// Checks if the given path is a sandbox-only path that would never be visible to the host. For example, if the
    /// user tries to write to "/home/user" without mapping the home directory, to the sandbox that would otherwise
    /// appear the same as if the home directory was mapped to the host, but writes would get lost in the sandbox. This
    /// check catches that case.
    /// </summary>
    bool IsPrivatePathInSandbox(string path);

    /// <summary>
    /// Gets a command that the user can run to grant access to the given path.
    /// </summary>
    string GetGrantAccessCommand(string hostPath);
}
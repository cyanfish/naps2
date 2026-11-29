using System.Diagnostics.CodeAnalysis;

namespace NAPS2.ImportExport;

/// <summary>
/// Makes sure NAPS2 can write to a save path before saving, prompting the user to grant access if needed (e.g. in a
/// Flatpak sandbox).
/// </summary>
public class WriteAccessManager(ISandboxBackend backend, ErrorOutput errorOutput)
{
    /// <summary>
    /// Ensures write access for saving to the given path, which may contain placeholders. Returns false if access
    /// wasn't granted (in which case the user has already cancelled or been shown an error). The path to save to is
    /// returned in accessPath, which may differ from the user-readable input if the path must be accessed through a
    /// sandbox.
    /// </summary>
    public bool EnsureWriteAccess(string path, [NotNullWhen(true)] out string? accessPath,
        WriteAccessContext context = WriteAccessContext.Default)
    {
        accessPath = null;
        if (!backend.IsEnabled)
        {
            accessPath = path;
            return true;
        }

        var fullPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path));
        bool hasPlaceholders = fullPath.Contains("$(");
        if (context == WriteAccessContext.Default && !hasPlaceholders &&
            PlatformCompat.System.IsFileWriteable(fullPath) && !backend.IsPrivatePathInSandbox(fullPath))
        {
            accessPath = path;
            return true;
        }

        // Find the first parent directory outside of any placeholders
        var dir = Path.GetDirectoryName(fullPath)!;
        while (dir.Contains("$("))
        {
            dir = Path.GetDirectoryName(dir)!;
        }

        if (!backend.HasAccess(dir, out var dirSandboxPath))
        {
            if (!Invoker.Current.InvokeGet(() => backend.PromptForAccess(dir)))
            {
                return false;
            }
            if (!backend.HasAccess(dir, out dirSandboxPath))
            {
                var hostPath = backend.GetHostPath(dir);
                errorOutput.DisplayError(backend.IsMappedToSandbox(dir)
                    ? UiStrings.DontHavePermission + Environment.NewLine + hostPath
                    : string.Format(UiStrings.NoAccess, hostPath));
                return false;
            }
        }
        accessPath = dirSandboxPath == dir ? path : Path.Combine(dirSandboxPath, Path.GetRelativePath(dir, fullPath));
        return true;
    }
}

public enum WriteAccessContext
{
    /// <summary>
    /// Requires write access to only the file itself, or the directory if the path includes placeholders.
    /// </summary>
    Default,

    /// <summary>
    /// Always require write access to the directory (e.g. in cases where we're saving multiple files).
    /// </summary>
    RequireDirectory
}

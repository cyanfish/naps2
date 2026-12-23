using NAPS2.Serialization;

namespace NAPS2.Config;

/// <summary>
/// A mapping from host path to Flatpak sandbox path. This is only used on older documents portal versions where
/// GetHostPaths isn't available.
/// </summary>
[GeneratePropertyAccessors]
public class SandboxGrant
{
    /// <summary>
    /// The host directory the user wants access to. In some cases (i.e. a save dialog where the portal maps paths)
    /// this can be a portal path for the individual file, which will then be mapped to the portal path for the whole
    /// directory.
    /// </summary>
    public string? HostDirectoryPath { get; set; }

    /// <summary>
    /// The path of the granted portal directory inside the sandbox.
    /// </summary>
    public string? SandboxDirectoryPath { get; set; }
}

using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Eto.Forms;
using NAPS2.Automation;
using NAPS2.EtoForms;
using NAPS2.Lang.ConsoleResources;
using static NAPS2.Platform.Linux.LinuxInterop;

namespace NAPS2.Platform;

/// <summary>
/// Allows interacting with the Flatpak sandbox. Directories outside the sandbox are only accessible after the user
/// selects them in the file chooser portal, which exposes them through the document portal (e.g.
/// "/run/user/1000/doc/1a2b3c4d/Documents"). Saved files chosen in a save dialog are exposed the same way, but only
/// that single file can be written.
/// </summary>
public class FlatpakSandboxBackend : ISandboxBackend
{
    private const string DOCUMENTS_BUS_NAME = "org.freedesktop.portal.Documents";
    private const string DOCUMENTS_OBJECT_PATH = "/org/freedesktop/portal/documents";
    private const int DBUS_TIMEOUT_MS = 5000;

    private readonly string _portalRoot =
        Path.Combine(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") ?? "/run/user/1000", "doc");

    private readonly Lazy<bool> _enabled = new(() => File.Exists("/.flatpak-info"));
    private readonly Lazy<bool> _canGetHostPaths;
    private readonly ErrorOutput _errorOutput;
    private readonly Naps2Config _config;

    public FlatpakSandboxBackend(ErrorOutput errorOutput, Naps2Config config)
    {
        _errorOutput = errorOutput;
        _config = config;
        _canGetHostPaths = new Lazy<bool>(() => GetDocumentsPortalVersion() >= 5);
    }

    public bool IsEnabled => _enabled.Value;

    public bool HasAccess(string dirPath, [NotNullWhen(true)] out string? sandboxDirPath) =>
        TryGetSandboxDirPath(dirPath, requireWriteAccess: true, out sandboxDirPath);

    public bool PromptForAccess(string dirPath)
    {
        var hostDirPath = GetHostPath(dirPath);
        bool isHostPathKnown = !IsInPortalDirectory(hostDirPath);
        if (_errorOutput is ConsoleErrorOutput)
        {
            _errorOutput.DisplayError(string.Format(UiStrings.NoAccess, hostDirPath) + Environment.NewLine +
                                      string.Format(ConsoleResources.GrantAccessCommand,
                                          GetGrantAccessCommand(hostDirPath)));
            return false;
        }
        bool confirmed = MessageDialog.Show(new MessageDialogOptions
        {
            Title = UiStrings.AccessRequired,
            Text = isHostPathKnown
                ? string.Format(UiStrings.PleaseGrantAccess, hostDirPath)
                : UiStrings.PleaseGrantAccessUnknownPath,
            PrimaryText = UiStrings.GrantAccess
        }) == MessageDialogResult.Primary;
        if (!confirmed)
        {
            return false;
        }
        var dialog = new SelectFolderDialog { Title = UiStrings.GrantAccess, Directory = hostDirPath };
        EtoPlatform.Current.ConfigureFileDialog(dialog);
        if (dialog.ShowDialog(null) != DialogResult.Ok)
        {
            return false;
        }
        if (!_canGetHostPaths.Value)
        {
            RecordGrant(dirPath, dialog.Directory, checkName: isHostPathKnown);
        }
        return true;
    }

    public bool IsMappedToSandbox(string dirPath) =>
        TryGetSandboxDirPath(dirPath, requireWriteAccess: false, out _);

    public string GetHostPath(string path) =>
        TryGetHostPath(path, out var hostPath) ? hostPath : path;

    public string GetGrantAccessCommand(string hostPath)
    {
        var appId = Environment.GetEnvironmentVariable("FLATPAK_ID") ?? "com.naps2.Naps2";
        return $"flatpak override --user --filesystem='{hostPath.Replace("'", @"'\''")}' {appId}";
    }

    public bool IsPrivatePathInSandbox(string path)
    {
        if (IsInPortalDirectory(path))
        {
            return false;
        }
        var mountPoint = DriveInfo.GetDrives().Select(x => x.Name)
            .Where(x => path == x || path.StartsWith(x.TrimEnd('/') + "/"))
            .MaxBy(x => x.Length);
        return mountPoint is "/" or "/tmp";
    }

    private bool TryGetSandboxDirPath(string dirPath, bool requireWriteAccess,
        [NotNullWhen(true)] out string? sandboxDirPath)
    {
        sandboxDirPath = null;
        if (!IsPortalDirectory(dirPath) && !IsPrivatePathInSandbox(dirPath) && Directory.Exists(dirPath) &&
            (!requireWriteAccess || CanWrite(dirPath)))
        {
            sandboxDirPath = dirPath;
            return true;
        }
        if (!_canGetHostPaths.Value)
        {
            return TryMapToGrant(dirPath, GetRecordedGrants(), requireWriteAccess, out sandboxDirPath);
        }
        if (!TryGetHostPath(dirPath, out var hostDirPath))
        {
            return false;
        }
        var portalIds = Directory.Exists(_portalRoot)
            ? Directory.GetDirectories(_portalRoot).Select(Path.GetFileName).WhereNotNull().ToArray()
            : [];
        var portalGrants = GetPortalHostPaths(portalIds).Select(x =>
            (x.Value, Path.Combine(_portalRoot, x.Key, Path.GetFileName(x.Value))));
        return TryMapToGrant(hostDirPath, portalGrants, requireWriteAccess, out sandboxDirPath);
    }

    private static bool TryMapToGrant(string dirPath, IEnumerable<(string path, string sandboxPath)> grants,
        bool requireWriteAccess, [NotNullWhen(true)] out string? sandboxDirPath)
    {
        foreach (var (path, sandboxPath) in grants)
        {
            if (TryMapPrefix(dirPath, path, sandboxPath, out sandboxDirPath) && Directory.Exists(sandboxPath) &&
                (!requireWriteAccess || CanWrite(sandboxPath)))
            {
                return true;
            }
        }
        sandboxDirPath = null;
        return false;
    }

    private static bool TryMapPrefix(string path, string fromPrefix, string toPrefix,
        [NotNullWhen(true)] out string? mappedPath)
    {
        mappedPath = path == fromPrefix ? toPrefix
            : path.StartsWith(fromPrefix + "/") ? Path.Combine(toPrefix, Path.GetRelativePath(fromPrefix, path))
            : null;
        return mappedPath != null;
    }

    private IEnumerable<(string requestedPath, string sandboxPath)> GetRecordedGrants() =>
        _config.User.GetOr(c => c.SandboxGrants, ImmutableList<SandboxGrant>.Empty)
            .Reverse()
            .Where(x => x.HostDirectoryPath != null && x.SandboxDirectoryPath != null)
            .Select(x => (x.HostDirectoryPath!, x.SandboxDirectoryPath!));

    private void RecordGrant(string requestedPath, string sandboxPath, bool checkName)
    {
        if (checkName && Path.GetFileName(requestedPath.TrimEnd('/')) != Path.GetFileName(sandboxPath.TrimEnd('/')))
        {
            return;
        }
        var grants = _config.User.GetOr(c => c.SandboxGrants, ImmutableList<SandboxGrant>.Empty)
            .RemoveAll(x => x.HostDirectoryPath == requestedPath)
            .Add(new SandboxGrant { HostDirectoryPath = requestedPath, SandboxDirectoryPath = sandboxPath });
        _config.User.Set(c => c.SandboxGrants, grants);
    }

    private static bool CanWrite(string path) => access(path, W_OK) == 0;

    private bool IsPortalDirectory(string path) => Path.GetDirectoryName(path.TrimEnd('/')) == _portalRoot;

    private bool IsInPortalDirectory(string path) => path == _portalRoot || path.StartsWith(_portalRoot + "/");

    /// <summary>
    /// Maps a portal path to the real path outside the sandbox. Other paths are returned as-is. Returns false
    /// if the path is in the portal but the portal doesn't know its ID.
    /// </summary>
    private bool TryGetHostPath(string path, [NotNullWhen(true)] out string? hostPath)
    {
        hostPath = null;
        var relative = Path.GetRelativePath(_portalRoot, path);
        if (relative == "." || relative.StartsWith(".."))
        {
            hostPath = path;
            return true;
        }
        if (!_canGetHostPaths.Value)
        {
            foreach (var (requestedPath, sandboxPath) in GetRecordedGrants())
            {
                if (!IsInPortalDirectory(requestedPath) && TryMapPrefix(path, sandboxPath, requestedPath, out hostPath))
                {
                    return true;
                }
            }
            return false;
        }
        var parts = relative.Split('/', 2);
        if (!GetPortalHostPaths([parts[0]]).TryGetValue(parts[0], out var hostPortalPath))
        {
            return false;
        }
        // A portal entry looks like "<portal root>/<portal id>/<name>", where name is the host file or directory
        var hostParent = Path.GetDirectoryName(hostPortalPath)!;
        hostPath = parts.Length > 1 ? Path.Combine(hostParent, parts[1]) : hostParent;
        return true;
    }

    private uint GetDocumentsPortalVersion()
    {
        using var propertyInterface = new GLib.Variant(DOCUMENTS_BUS_NAME);
        using var propertyName = new GLib.Variant("version");
        using var args = GLib.Variant.NewTuple([propertyInterface, propertyName]);
        using var reply = CallDocumentsPortal("org.freedesktop.DBus.Properties", "Get", args);
        if (reply == null)
        {
            return 0;
        }
        // The reply is a tuple containing a variant containing the version
        using var boxed = reply.ToArray()[0];
        using var value = boxed.ToArray()[0];
        return (uint) value;
    }

    private Dictionary<string, string> GetPortalHostPaths(string[] portalIds)
    {
        var result = new Dictionary<string, string>();
        if (portalIds.Length == 0)
        {
            return result;
        }
        using var ids = new GLib.Variant(portalIds);
        using var args = GLib.Variant.NewTuple([ids]);
        using var reply = CallDocumentsPortal(DOCUMENTS_BUS_NAME, "GetHostPaths", args);
        if (reply == null)
        {
            return result;
        }
        using var map = reply.ToArray()[0];
        foreach (var entry in map.ToArray())
        {
            var kv = entry.ToArray();
            var portalId = (string) kv[0];
            var hostPortalPath = Marshal.PtrToStringUTF8(g_variant_get_bytestring(kv[1].Handle));
            if (!string.IsNullOrEmpty(hostPortalPath))
            {
                result[portalId] = hostPortalPath;
            }
            kv[0].Dispose();
            kv[1].Dispose();
            entry.Dispose();
        }
        return result;
    }

    private static GLib.Variant? CallDocumentsPortal(string interfaceName, string methodName, GLib.Variant args)
    {
        var conn = g_bus_get_sync(G_BUS_TYPE_SESSION, IntPtr.Zero, out var error);
        if (conn == IntPtr.Zero)
        {
            Log.Error($"Could not connect to the session bus: {new GLib.GException(error).Message}");
            return null;
        }
        var reply = g_dbus_connection_call_sync(conn, DOCUMENTS_BUS_NAME, DOCUMENTS_OBJECT_PATH, interfaceName,
            methodName, args.Handle, IntPtr.Zero, 0, DBUS_TIMEOUT_MS, IntPtr.Zero, out error);
        g_object_unref(conn);
        if (reply == IntPtr.Zero)
        {
            Log.Error($"{methodName} failed: {new GLib.GException(error).Message}");
            return null;
        }
        // GLib.Variant adds its own reference, so release ours
        var variant = new GLib.Variant(reply);
        g_variant_unref(reply);
        return variant;
    }
}

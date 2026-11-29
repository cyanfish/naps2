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

    private readonly string _docRoot =
        Path.Combine(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") ?? "/run/user/1000", "doc");

    private readonly Lazy<bool> _enabled;
    private readonly ErrorOutput _errorOutput;

    public FlatpakSandboxBackend(ErrorOutput errorOutput)
    {
        _errorOutput = errorOutput;
        // Requires the Documents portal v5 (for GetHostPaths), as otherwise we can't tell which directories the
        // document portal entries correspond to.
        _enabled = new Lazy<bool>(() => File.Exists("/.flatpak-info") && GetDocumentsPortalVersion() >= 5);
    }

    public bool IsEnabled => _enabled.Value;

    public bool HasAccess(string dirPath, [NotNullWhen(true)] out string? sandboxDirPath) =>
        TryGetSandboxDirPath(dirPath, requireWriteAccess: true, out sandboxDirPath);

    public bool PromptForAccess(string dirPath)
    {
        var hostDirPath = GetHostPath(dirPath);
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
            Text = string.Format(UiStrings.PleaseGrantAccess, hostDirPath),
            PrimaryText = UiStrings.GrantAccess
        }) == MessageDialogResult.Primary;
        if (!confirmed)
        {
            return false;
        }
        var dialog = new SelectFolderDialog { Title = UiStrings.GrantAccess, Directory = hostDirPath };
        EtoPlatform.Current.ConfigureFileDialog(dialog);
        return dialog.ShowDialog(null) == DialogResult.Ok;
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
        if (path == _docRoot || path.StartsWith(_docRoot + "/"))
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
        if (!IsDocIdDirectory(dirPath) && !IsPrivatePathInSandbox(dirPath) && Directory.Exists(dirPath) &&
            (!requireWriteAccess || CanWrite(dirPath)))
        {
            sandboxDirPath = dirPath;
            return true;
        }
        if (!TryGetHostPath(dirPath, out var hostDirPath))
        {
            return false;
        }
        var docIds = Directory.Exists(_docRoot)
            ? Directory.GetDirectories(_docRoot).Select(Path.GetFileName).WhereNotNull().ToArray()
            : [];
        foreach (var (docId, hostDocPath) in GetDocHostPaths(docIds))
        {
            var sandboxDocPath = Path.Combine(_docRoot, docId, Path.GetFileName(hostDocPath));
            if ((hostDirPath == hostDocPath || hostDirPath.StartsWith(hostDocPath + "/")) &&
                Directory.Exists(sandboxDocPath) && (!requireWriteAccess || CanWrite(sandboxDocPath)))
            {
                sandboxDirPath = hostDirPath == hostDocPath
                    ? sandboxDocPath
                    : Path.Combine(sandboxDocPath, Path.GetRelativePath(hostDocPath, hostDirPath));
                return true;
            }
        }
        return false;
    }

    private static bool CanWrite(string path) => access(path, W_OK) == 0;

    private bool IsDocIdDirectory(string path) => Path.GetDirectoryName(path.TrimEnd('/')) == _docRoot;

    /// <summary>
    /// Maps a document portal path to the real path outside the sandbox. Other paths are returned as-is. Returns false
    /// if the path is in the document portal but the portal doesn't know its document ID.
    /// </summary>
    private bool TryGetHostPath(string path, [NotNullWhen(true)] out string? hostPath)
    {
        hostPath = null;
        var relative = Path.GetRelativePath(_docRoot, path);
        if (relative == "." || relative.StartsWith(".."))
        {
            hostPath = path;
            return true;
        }
        var parts = relative.Split('/', 2);
        if (!GetDocHostPaths([parts[0]]).TryGetValue(parts[0], out var hostDocPath))
        {
            return false;
        }
        // A document portal entry looks like "<doc root>/<doc id>/<name>", where name is the host file or directory
        var hostParent = Path.GetDirectoryName(hostDocPath)!;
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

    private Dictionary<string, string> GetDocHostPaths(string[] docIds)
    {
        var result = new Dictionary<string, string>();
        if (docIds.Length == 0)
        {
            return result;
        }
        using var ids = new GLib.Variant(docIds);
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
            var docId = (string) kv[0];
            var hostDocPath = Marshal.PtrToStringUTF8(g_variant_get_bytestring(kv[1].Handle));
            if (!string.IsNullOrEmpty(hostDocPath))
            {
                result[docId] = hostDocPath;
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

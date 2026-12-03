using System.Text.RegularExpressions;
using Gdk;
using Gtk;
using NAPS2.Images.Gtk;
using static NAPS2.Platform.Linux.LinuxInterop;

namespace NAPS2.Platform;

public class LinuxOpenWith : IOpenWith
{
    private readonly ImageContext _imageContext;

    public LinuxOpenWith(ImageContext imageContext)
    {
        _imageContext = imageContext;
    }

    public IEnumerable<OpenWithEntry> GetEntries(string fileExt)
    {
        string mimeType = fileExt switch
        {
            ".jpg" => "image/jpeg",
            _ => throw new NotSupportedException("Unsupported mime type/extension")
        };
        var desktopFiles = new List<FileInfo>();
        var systemAppDir = new DirectoryInfo("/usr/share/applications");
        var userAppDir = new DirectoryInfo(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".local/share/applications"));
        if (systemAppDir.Exists)
        {
            desktopFiles.AddRange(systemAppDir.EnumerateFiles("*.desktop"));
        }
        if (userAppDir.Exists)
        {
            desktopFiles.AddRange(userAppDir.EnumerateFiles("*.desktop"));
        }
        foreach (var file in desktopFiles)
        {
            var data = ParseDesktopFile(file);
            var mimeTypes = data.Get("MimeType", "").Split(";");
            if (!mimeTypes.Contains(mimeType)) continue;
            yield return new OpenWithEntry(
                file.FullName,
                data.Get("Name") ?? Path.GetFileNameWithoutExtension(file.Name),
                data.Get("Icon") ?? "",
                0);
        }
    }

    private Dictionary<string, string> ParseDesktopFile(FileInfo file)
    {
        var data = new Dictionary<string, string>();
        using var stream = file.OpenText();
        while (stream.ReadLine() is { } line)
        {
            var parts = line.Split("=");
            if (parts.Length == 2)
            {
                data[parts[0]] = parts[1].TrimEnd();
            }
        }
        return data;
    }

    public void OpenWith(string entryId, IEnumerable<string> filePaths)
    {
        var data = ParseDesktopFile(new FileInfo(entryId));
        var exec = data.Get("Exec");
        if (exec == null) throw new InvalidOperationException($"Could not find Exec for {entryId}");
        var parts = exec.Split(" ", 2);
        string exe = parts[0];
        string argsSpec = parts.Length > 1 ? parts[1]: "";
        // https://specifications.freedesktop.org/desktop-entry-spec/latest/exec-variables.html
        var match = Regex.Match(argsSpec, "%[ufUF]");
        string expandedFilePaths = string.Join(" ", filePaths.Select(path => $"\"{path}\""));
        string args = match.Success ? match.Result(expandedFilePaths) : $"{argsSpec} {expandedFilePaths}";
        Process.Start(exe, args);
    }

    public bool UsesSystemPicker => File.Exists("/.flatpak-info");

    public async Task<bool> OpenWithSystemPicker(string filePath)
    {
        using var request = new PortalRequest();
        CallOpenFile(request, filePath);
        var response = await request.Response;
        if (response == PortalResponse.Other)
        {
            Log.Error($"OpenURI portal request failed for {filePath}");
        }
        return response == PortalResponse.Success;
    }

    private static void CallOpenFile(PortalRequest request, string filePath)
    {
        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.ReadWrite);
        using var fdList = new GLib.UnixFDList();
        int fdIndex = fdList.Append((int) stream.SafeFileHandle.DangerousGetHandle());
        using var parentWindow = new GLib.Variant("");
        using var fd = new GLib.Variant(g_variant_new_handle(fdIndex));
        using var handleToken = new GLib.Variant(request.HandleToken);
        using var ask = new GLib.Variant(true);
        using var writable = new GLib.Variant(true);
        using var options = new GLib.Variant(new Dictionary<string, GLib.Variant>
        {
            ["handle_token"] = handleToken,
            ["ask"] = ask,
            ["writable"] = writable
        });
        using var args = GLib.Variant.NewTuple([parentWindow, fd, options]);
        var reply = g_dbus_connection_call_with_unix_fd_list_sync(request.Connection, PortalRequest.BUS_NAME,
            PortalRequest.OBJECT_PATH, "org.freedesktop.portal.OpenURI", "OpenFile", args.Handle, IntPtr.Zero, 0,
            5000, fdList.Handle, IntPtr.Zero, IntPtr.Zero, out var error);
        if (reply == IntPtr.Zero)
        {
            throw new GLib.GException(error);
        }
        g_variant_unref(reply);
    }

    public IMemoryImage? LoadIcon(OpenWithEntry entry)
    {
        try
        {
            if (entry.IconPath.StartsWith("/"))
            {
                return _imageContext.Load(entry.IconPath);
            }
            Pixbuf? resolvedIcon = IconTheme.Default.LookupIcon(entry.IconPath, 64, IconLookupFlags.UseBuiltin)
                ?.LoadIcon();
            if (resolvedIcon != null)
            {
                return new GtkImage(resolvedIcon);
            }
        }
        catch (Exception)
        {
            Log.Debug($"Couldn't load OpenWith icon for {entry.Name}");
        }
        return null;
    }
}
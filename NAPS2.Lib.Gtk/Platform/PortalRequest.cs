using System.Runtime.InteropServices;
using static NAPS2.Platform.Linux.LinuxInterop;

namespace NAPS2.Platform;

/// <summary>
/// An xdg-desktop-portal request. The portal reports the result with a Response signal on a request object whose path
/// is derived from our connection name and HandleToken, so we subscribe to it before making the portal call.
/// </summary>
internal class PortalRequest : IDisposable
{
    public const string BUS_NAME = "org.freedesktop.portal.Desktop";
    public const string OBJECT_PATH = "/org/freedesktop/portal/desktop";

    private readonly TaskCompletionSource<PortalResponse> _response =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly GCHandle _callbackHandle;
    private readonly uint _subscription;

    public PortalRequest()
    {
        Connection = g_bus_get_sync(G_BUS_TYPE_SESSION, IntPtr.Zero, out var error);
        if (Connection == IntPtr.Zero)
        {
            throw new GLib.GException(error);
        }
        var sender = Marshal.PtrToStringUTF8(g_dbus_connection_get_unique_name(Connection))!
            .TrimStart(':').Replace('.', '_');
        var requestPath = $"{OBJECT_PATH}/request/{sender}/{HandleToken}";
        GDBusSignalCallback callback = OnResponse;
        _callbackHandle = GCHandle.Alloc(callback);
        _subscription = g_dbus_connection_signal_subscribe(Connection, BUS_NAME, "org.freedesktop.portal.Request",
            "Response", requestPath, null, 0, callback, IntPtr.Zero, IntPtr.Zero);
    }

    public IntPtr Connection { get; }

    public string HandleToken { get; } = $"naps2_{Guid.NewGuid():N}";

    public Task<PortalResponse> Response => _response.Task;

    private void OnResponse(IntPtr connection, IntPtr senderName, IntPtr objectPath, IntPtr interfaceName,
        IntPtr signalName, IntPtr parameters, IntPtr userData)
    {
        using var response = new GLib.Variant(parameters);
        var values = response.ToArray();
        _response.TrySetResult((PortalResponse) (uint) values[0]);
        foreach (var value in values)
        {
            value.Dispose();
        }
    }

    public void Dispose()
    {
        g_dbus_connection_signal_unsubscribe(Connection, _subscription);
        _callbackHandle.Free();
        g_object_unref(Connection);
    }
}

internal enum PortalResponse
{
    Success = 0,
    Cancelled = 1,
    Other = 2
}

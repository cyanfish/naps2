using System.Runtime.InteropServices;

namespace NAPS2.Platform.Linux;

internal static class LinuxInterop
{
    public const int W_OK = 2;
    public const int G_BUS_TYPE_SESSION = 2;

    [DllImport("libdl.so.2")]
    public static extern IntPtr dlopen(string filename, int flags);

    [DllImport("libdl.so.2")]
    public static extern string dlerror();

    [DllImport("libdl.so.2")]
    public static extern IntPtr dlsym(IntPtr handle, string symbol);

    [DllImport("libc.so.6")]
    public static extern int setenv(string name, string value, int overwrite);

    [DllImport("libc.so.6")]
    public static extern IntPtr newlocale(int categoryMask, string locale, IntPtr baseLocale);

    [DllImport("libc.so.6")]
    public static extern IntPtr nl_langinfo_l(int item, IntPtr locale);

    [DllImport("libc.so.6")]
    public static extern void freelocale(IntPtr locale);

    [DllImport("libc.so.6")]
    public static extern int readlink(string path, byte[] buffer, int bufferSize);
    
    [DllImport("libc.so.6")]
    public static extern int symlink(string targetPath, string linkPath);

    [DllImport("libgtk-3.so.0")]
    public static extern void gtk_native_dialog_set_transient_for(IntPtr dialog, IntPtr parent);

    [DllImport("libc.so.6")]
    public static extern int access(string path, int mode);

    [DllImport("libgio-2.0.so.0")]
    public static extern IntPtr g_bus_get_sync(int busType, IntPtr cancellable, out IntPtr error);

    [DllImport("libgio-2.0.so.0")]
    public static extern IntPtr g_dbus_connection_call_sync(IntPtr connection, string busName, string objectPath,
        string interfaceName, string methodName, IntPtr parameters, IntPtr replyType, int flags, int timeoutMsec,
        IntPtr cancellable, out IntPtr error);

    [DllImport("libgio-2.0.so.0")]
    public static extern IntPtr g_dbus_connection_call_with_unix_fd_list_sync(IntPtr connection, string busName,
        string objectPath, string interfaceName, string methodName, IntPtr parameters, IntPtr replyType, int flags,
        int timeoutMsec, IntPtr fdList, IntPtr outFdList, IntPtr cancellable, out IntPtr error);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void GDBusSignalCallback(IntPtr connection, IntPtr senderName, IntPtr objectPath,
        IntPtr interfaceName, IntPtr signalName, IntPtr parameters, IntPtr userData);

    [DllImport("libgio-2.0.so.0")]
    public static extern uint g_dbus_connection_signal_subscribe(IntPtr connection, string sender,
        string interfaceName, string member, string objectPath, string? arg0, int flags,
        GDBusSignalCallback callback, IntPtr userData, IntPtr userDataFreeFunc);

    [DllImport("libgio-2.0.so.0")]
    public static extern void g_dbus_connection_signal_unsubscribe(IntPtr connection, uint subscriptionId);

    [DllImport("libgio-2.0.so.0")]
    public static extern IntPtr g_dbus_connection_get_unique_name(IntPtr connection);

    [DllImport("libglib-2.0.so.0")]
    public static extern IntPtr g_variant_new_handle(int value);

    [DllImport("libglib-2.0.so.0")]
    public static extern IntPtr g_variant_get_bytestring(IntPtr value);

    [DllImport("libglib-2.0.so.0")]
    public static extern void g_variant_unref(IntPtr value);

    [DllImport("libgobject-2.0.so.0")]
    public static extern void g_object_unref(IntPtr obj);
}
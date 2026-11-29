using System.Runtime.InteropServices;

namespace NAPS2.Platform.Linux;

internal static class LinuxInterop
{
    public const int W_OK = 2;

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
}
using System.Runtime.InteropServices;

namespace NAPS2.Platform.Mac;

internal static class MacInterop
{
    public const int W_OK = 2;

    [DllImport("libSystem.dylib")]
    public static extern IntPtr dlopen(string filename, int flags);

    [DllImport("libSystem.dylib")]
    public static extern string dlerror();

    [DllImport("libSystem.dylib")]
    public static extern IntPtr dlsym(IntPtr handle, string symbol);

    [DllImport("libSystem.dylib")]
    public static extern int setenv(string name, string value, int overwrite);

    [DllImport("libSystem.dylib")]
    public static extern int access(string path, int mode);

    [DllImport("/usr/lib/libicucore.dylib")]
    public static extern void ulocdata_getPaperSize(string localeId, out int height, out int width, ref int status);
}
using System.Runtime.InteropServices;

namespace Domecek.Desktop;

/// <summary>Shows a startup error even when there is no console window (WinExe).</summary>
internal static partial class Fatal
{
    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(IntPtr hWnd, string text, string caption, uint type);

    public static void Show(string message)
    {
        Console.Error.WriteLine(message);
        if (OperatingSystem.IsWindows())
        {
            try { MessageBox(IntPtr.Zero, message, "Domeček", 0x10); } catch { }
        }
    }
}

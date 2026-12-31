using System.Diagnostics;
using System.Runtime.InteropServices;

namespace LoupixDeck.Plugin.ColorDials;

/// <summary>Which program has the keyboard focus.</summary>
internal static partial class Foreground
{
    public static nint Window => OperatingSystem.IsWindows() ? GetForegroundWindow() : 0;

    public static bool Is(string processName) => Belongs(Window, processName);

    public static bool Belongs(nint window, string processName)
    {
        if (window == 0 || GetWindowThreadProcessId(window, out uint id) == 0) return false;
        try
        {
            using var process = Process.GetProcessById((int)id);
            return process.ProcessName.Equals(processName, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return false; }
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint processId);
}

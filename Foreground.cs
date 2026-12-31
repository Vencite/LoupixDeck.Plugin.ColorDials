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

    /// <summary>The main window of a program, or 0 when it is not running.</summary>
    public static nint MainWindowOf(string processName)
    {
        nint window = 0;
        foreach (var process in Process.GetProcessesByName(processName))
            using (process)
            {
                try { if (window == 0) window = process.MainWindowHandle; }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        return window;
    }

    /// <summary>Milliseconds since the mouse or the keyboard was used.</summary>
    public static uint IdleTime
    {
        get
        {
            var info = new LastInput { Size = 8 };
            return OperatingSystem.IsWindows() && GetLastInputInfo(ref info) ? (uint)Environment.TickCount - info.Time : 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput
    {
        public uint Size, Time;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetLastInputInfo(ref LastInput info);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint processId);
}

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

    /// <summary>The id of a running program, or 0.</summary>
    public static uint ProcessOf(string processName)
    {
        uint id = 0;
        foreach (var process in Process.GetProcessesByName(processName))
            using (process) id = (uint)process.Id;
        return id;
    }

    /// <summary>All open windows of a program. Resolve has more than one in dual screen mode or with a floating panel.</summary>
    public static List<nint> WindowsOf(uint process)
    {
        var windows = new List<nint>();
        // The limit is for the case that the order of the windows changes during the walk.
        for (nint window = FindWindowEx(0, 0, null, null); window != 0 && windows.Count < 50; window = FindWindowEx(0, window, null, null))
            if (GetWindowThreadProcessId(window, out uint owner) != 0 && owner == process && IsWindowVisible(window) && !windows.Contains(window)) windows.Add(window);
        return windows;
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

    [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowEx(nint parent, nint after, string? className, string? title);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint processId);
}

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class WindowsPreview
{
    private delegate bool EnumWindowsCallback(IntPtr window, IntPtr state);

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    public static extern bool SetProcessDPIAware();

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr state);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr key, IntPtr flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr window, out WindowRect rect);

    public static IntPtr Find(uint processId, string title)
    {
        IntPtr[] windows = FindAll(processId, title);
        return windows.Length == 0 ? IntPtr.Zero : windows[0];
    }

    public static IntPtr[] FindAll(uint processId, string title)
    {
        var matches = new List<IntPtr>();
        EnumWindows(delegate(IntPtr window, IntPtr state)
        {
            uint owner;
            GetWindowThreadProcessId(window, out owner);
            if (owner != processId || !IsWindowVisible(window))
                return true;

            StringBuilder text = new StringBuilder(256);
            GetWindowText(window, text, text.Capacity);
            if (text.ToString() != title)
                return true;

            matches.Add(window);
            return true;
        }, IntPtr.Zero);
        return matches.ToArray();
    }

    public static bool MatchesBounds(IntPtr window, int left, int top, int right, int bottom)
    {
        WindowRect rect;
        if (!GetWindowRect(window, out rect))
            throw new System.ComponentModel.Win32Exception();
        return rect.Left == left && rect.Top == top && rect.Right == right && rect.Bottom == bottom;
    }

    public static void PressEscape(IntPtr window)
    {
        const uint keyDown = 0x0100;
        const int escape = 0x1B;
        if (!PostMessage(window, keyDown, new IntPtr(escape), new IntPtr(1)))
            throw new System.ComponentModel.Win32Exception();
    }
}

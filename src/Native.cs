using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Fish
{
    internal class Candidate
    {
        internal IntPtr Handle;
        internal uint Pid;
        internal string Path;
    }

    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Point
        {
            public int X, Y;
            public Point(int x, int y) { X = x; Y = y; }
        }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Rect
        {
            public int Left, Top, Right, Bottom;
            internal bool Contains(Point p)
            {
                return p.X >= Left && p.X < Right && p.Y >= Top && p.Y < Bottom;
            }
        }

        internal delegate bool EnumProc(IntPtr hwnd, IntPtr param);
        [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumProc callback, IntPtr data);
        [DllImport("user32.dll")] internal static extern bool GetCursorPos(out Point pt);
        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(Point pt);
        [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool IsWindowEnabled(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
        [DllImport("user32.dll")] internal static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr hwnd, uint flag);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder buf, int max);
        [DllImport("user32.dll", EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] internal static extern bool SetProp(IntPtr hwnd, string name, IntPtr value);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] internal static extern IntPtr GetProp(IntPtr hwnd, string name);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] internal static extern IntPtr RemoveProp(IntPtr hwnd, string name);
        [DllImport("user32.dll")] internal static extern bool ShowWindowAsync(IntPtr hwnd, int cmd);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out Rect value, int size);

        internal static readonly uint Self = (uint)Process.GetCurrentProcess().Id;
        internal static uint Pid(IntPtr h)
        {
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            return pid;
        }

        internal static bool Cloaked(IntPtr h)
        {
            int flag;
            return DwmGetWindowAttribute(h, 14, out flag, 4) == 0 && flag != 0;
        }

        internal static bool Bounds(IntPtr h, out Rect rect)
        {
            // The DWM frame excludes invisible resize borders.
            if (DwmGetWindowAttribute(h, 9, out rect, 16) == 0 &&
                rect.Right > rect.Left && rect.Bottom > rect.Top) return true;
            return GetWindowRect(h, out rect) && rect.Right > rect.Left && rect.Bottom > rect.Top;
        }

        internal static bool MousePressed()
        {
            return GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0 || GetAsyncKeyState(4) < 0;
        }

        internal static string ClassOf(IntPtr hwnd)
        {
            StringBuilder name = new StringBuilder(256);
            GetClassName(hwnd, name, name.Capacity);
            return name.ToString();
        }

        static string ImagePath(uint pid)
        {
            IntPtr process = OpenProcess(0x1000, false, pid);
            if (process == IntPtr.Zero) return null;
            try
            {
                int size = 32768;
                StringBuilder buf = new StringBuilder(size);
                return QueryFullProcessImageName(process, 0, buf, ref size) ? buf.ToString() : null;
            }
            finally { CloseHandle(process); }
        }

        static readonly HashSet<string> Skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ApplicationFrameHost.exe", "StartMenuExperienceHost.exe", "ShellExperienceHost.exe",
            "SearchHost.exe", "SearchApp.exe", "TextInputHost.exe", "LockApp.exe", "dwm.exe",
            "sihost.exe", "RuntimeBroker.exe", "ShellHost.exe", "Widgets.exe", "Winlogon.exe",
            "ctfmon.exe", "csrss.exe", "svchost.exe", "SystemSettings.exe", "consent.exe"
        };

        internal static bool CanSelect(string path)
        {
            return !String.IsNullOrEmpty(path) && !Skip.Contains(Path.GetFileName(path)) &&
                !String.Equals(path, System.Windows.Forms.Application.ExecutablePath, StringComparison.OrdinalIgnoreCase);
        }

        internal static List<Candidate> Scan()
        {
            List<Candidate> windows = new List<Candidate>();
            Dictionary<uint,string> cache = new Dictionary<uint,string>();
            EnumWindows(delegate(IntPtr h, IntPtr unused)
            {
                if (!IsWindowVisible(h) || GetWindow(h, 4) != IntPtr.Zero) return true;
                uint pid = Pid(h);
                if (pid == 0 || pid == Self) return true;
                int ex = GetWindowLong(h, -20);
                if ((ex & (0x80 | 0x08000000)) != 0 || Cloaked(h)) return true;
                string cls = ClassOf(h);
                if (cls == "#32768" || cls == "#32770" || cls == "Progman" || cls == "WorkerW" ||
                    cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" || cls == "Windows.UI.Core.CoreWindow") return true;
                Rect r;
                if (!IsIconic(h) && (!GetWindowRect(h, out r) || r.Right-r.Left < 64 || r.Bottom-r.Top < 48)) return true;
                string path;
                if (!cache.TryGetValue(pid, out path)) cache[pid] = path = ImagePath(pid);
                if (!CanSelect(path)) return true;
                if (String.Equals(Path.GetFileName(path), "explorer.exe", StringComparison.OrdinalIgnoreCase)
                    && cls != "CabinetWClass" && cls != "ExploreWClass") return true;
                windows.Add(new Candidate { Handle=h, Pid=pid, Path=path });
                return true;
            }, IntPtr.Zero);
            return windows;
        }

        internal static bool Reveal(IntPtr h)
        {
            // HWND_TOP, SWP_ASYNCWINDOWPOS | NOOWNERZORDER | SHOWWINDOW | NOACTIVATE | NOMOVE | NOSIZE
            return SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, 0x4053 | 0x200);
        }
    }
}

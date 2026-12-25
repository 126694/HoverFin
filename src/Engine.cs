using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace Fish
{
    internal sealed class WindowState
    {
        internal Candidate App;
        internal Native.Rect Frame;
        internal bool Hidden, Blocked;
        internal long Outside = -1, LastRequest = -10000;
        internal IntPtr H { get { return App.Handle; } }
    }

    internal sealed class Engine
    {
        readonly Dictionary<IntPtr, WindowState> tracked = new Dictionary<IntPtr, WindowState>();
        readonly string tag = "YinShenYu." + Guid.NewGuid().ToString("N");
        readonly Stopwatch clock = Stopwatch.StartNew();
        Process guard;
        internal int Delay = 200;
        internal IEnumerable<WindowState> States { get { return tracked.Values; } }

        // The marker belongs to the actual window and vanishes if its handle is recycled.
        // A separate process can restore tagged windows even after an unexpected exit.
        internal static bool HandleGuard(string[] args)
        {
            int pid;
            Guid id;
            const string prefix = "YinShenYu.";
            if (args.Length != 3 || args[0] != "--guard") return false;
            if (!int.TryParse(args[1], out pid) || !args[2].StartsWith(prefix, StringComparison.Ordinal) ||
                !Guid.TryParseExact(args[2].Substring(prefix.Length), "N", out id)) return true;
            Watch(pid, args[2]);
            return true;
        }

        static void Watch(int pid, string key)
        {
            try { using (Process p = Process.GetProcessById(pid)) p.WaitForExit(); }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            Rescue(key);
        }

        internal static void Rescue(string key)
        {
            Native.EnumWindows(delegate(IntPtr h, IntPtr unused)
            {
                if (Native.GetProp(h, key) != IntPtr.Zero)
                {
                    Native.Reveal(h);
                    Native.RemoveProp(h, key);
                }
                return true;
            }, IntPtr.Zero);
        }

        bool GuardReady()
        {
            try
            {
                if (guard != null && !guard.HasExited) return true;
                guard = Process.Start(new ProcessStartInfo(System.Windows.Forms.Application.ExecutablePath,
                    "--guard " + Native.Self + " " + tag) { UseShellExecute=false, CreateNoWindow=true });
                return guard != null;
            }
            catch (System.ComponentModel.Win32Exception) { return false; }
        }

        internal void Sync(List<Candidate> scanned, HashSet<string> enabled)
        {
            HashSet<IntPtr> seen = new HashSet<IntPtr>();
            foreach (Candidate c in scanned)
            {
                if (!enabled.Contains(c.Path)) continue;
                seen.Add(c.Handle);
                WindowState existing;
                if (!tracked.TryGetValue(c.Handle, out existing) || existing.App.Pid != c.Pid)
                    tracked[c.Handle] = new WindowState { App=c };
            }
            foreach (WindowState s in tracked.Values.ToArray())
            {
                if (Native.Pid(s.H) != s.App.Pid || !enabled.Contains(s.App.Path) ||
                    (!s.Hidden && !seen.Contains(s.H)))
                {
                    Release(s);
                    tracked.Remove(s.H);
                }
            }
        }

        void Release(WindowState s)
        {
            if (s.Hidden && Native.GetProp(s.H, tag) != IntPtr.Zero)
            {
                Native.Reveal(s.H);
                Native.RemoveProp(s.H, tag);
            }
            s.Hidden = false;
            s.Outside = -1;
        }

        internal void RestoreAll()
        {
            foreach (WindowState s in tracked.Values) Release(s);
            tracked.Clear();
            Rescue(tag);
        }

        internal void Tick()
        {
            Native.Point pt;
            if (!Native.GetCursorPos(out pt)) return;
            Step(pt, clock.ElapsedMilliseconds, Native.MousePressed());
        }

        internal void Step(Native.Point pt, long now, bool mouseDown)
        {
            IntPtr hit = Native.WindowFromPoint(pt);
            uint hitPid = Native.Pid(hit);
            IntPtr root = Native.GetAncestor(hit, 3);
            foreach (WindowState s in tracked.Values)
            {
                IntPtr h = s.H;
                if (Native.Pid(h) != s.App.Pid) continue;
                bool visible = Native.IsWindowVisible(h);
                if (s.Hidden)
                {
                    if (Native.GetProp(h, tag) == IntPtr.Zero) { s.Hidden = false; continue; }
                    // Paired asynchronous requests are queued in order on the target UI thread.
                    if (visible && now - s.LastRequest > 350)
                    {
                        Native.RemoveProp(h, tag);
                        s.Hidden = false;
                        s.Outside = -1;
                    }
                    else if (!mouseDown && hitPid != Native.Self && s.Frame.Contains(pt) &&
                             !Native.Cloaked(h) && Native.Reveal(h))
                    {
                        Native.RemoveProp(h, tag);
                        s.Hidden = false;
                        s.LastRequest = now;
                        s.Outside = -1;
                    }
                    continue;
                }

                if (!visible || Native.IsIconic(h) || !Native.IsWindowEnabled(h) ||
                    Native.Cloaked(h) || !Native.Bounds(h, out s.Frame) ||
                    s.Frame.Contains(pt) || mouseDown || (root == h && hit != IntPtr.Zero) ||
                    (hitPid == s.App.Pid && Native.ClassOf(hit) == "#32768"))
                {
                    s.Outside = -1;
                    continue;
                }
                if (s.Outside < 0) s.Outside = now;
                if (now - s.Outside < Delay || now - s.LastRequest < (s.Blocked ? 2500 : 120)) continue;
                s.LastRequest = now;
                if (!GuardReady() || !Native.SetProp(h, tag, new IntPtr(1)))
                {
                    s.Blocked = true;
                    continue;
                }
                if (!Native.ShowWindowAsync(h, 0))
                {
                    Native.RemoveProp(h, tag);
                    s.Blocked = true;
                    continue;
                }
                s.Hidden = true;
                s.Blocked = false;
                s.Outside = -1;
            }
        }
    }
}

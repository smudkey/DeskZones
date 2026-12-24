// Shared by the WPF app, its guardian, and the independent .NET Framework tool.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace DeskZones
{
    internal static class RecoveryCore
    {
        internal const string Marker = "DeskZones.IconOwner.1";
        // An older version may have stopped while it owned the icon list.
        internal const string LegacyMarker = "YugeDesktop.IconOwner.1";
        internal static string LegacyPauseName(int pid) { return @"Local\YugeIcons.Pause." + pid; }
        internal const uint Preserve = 0x1 | 0x2 | 0x4 | 0x10 | 0x200;
        internal static string PauseName(int pid) { return @"Local\DeskZonesIcons.Pause." + pid; }
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, IntPtr name);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle, out uint pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr hwnd, int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern IntPtr GetProp(IntPtr hwnd, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr RemoveProp(IntPtr hwnd, string name);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);

        internal static IntPtr DesktopView()
        {
            uint server, owner;
            var shell = GetShellWindow();
            if (shell == IntPtr.Zero || GetWindowThreadProcessId(shell, out server) == 0) return IntPtr.Zero;
            foreach (var type in new[] { "Progman", "WorkerW" })
            {
                IntPtr top = IntPtr.Zero;
                while ((top = FindWindowEx(IntPtr.Zero, top, type, IntPtr.Zero)) != IntPtr.Zero)
                {
                    var view = FindWindowEx(top, IntPtr.Zero, "SHELLDLL_DefView", IntPtr.Zero);
                    if (view == IntPtr.Zero || !IsWindowVisible(view) || GetWindowThreadProcessId(view, out owner) == 0 || owner != server) continue;
                    var list = FindWindowEx(view, IntPtr.Zero, "SysListView32", IntPtr.Zero);
                    if (list != IntPtr.Zero && GetWindowThreadProcessId(list, out owner) != 0 && owner == server) return view;
                }
            }
            return IntPtr.Zero;
        }
        internal static IntPtr DesktopList()
        {
            var view = DesktopView();
            return view == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(view, IntPtr.Zero, "SysListView32", IntPtr.Zero);
        }
        internal static bool Visible(IntPtr list) { return (GetWindowLongW(list, -16) & 0x10000000) != 0; }
        internal static int Owner(IntPtr list)
        {
            if (list == IntPtr.Zero) return 0;
            var owner = GetProp(list, Marker);
            return (owner == IntPtr.Zero ? GetProp(list, LegacyMarker) : owner).ToInt32();
        }
        internal static bool Owned(IntPtr list, int pid) { return pid > 0 && Owner(list) == pid; }

        // Do not change any unmarked icon list, even when it is hidden.
        internal static bool Restore(IntPtr list, int pid, bool asyncShow)
        {
            if (!Owned(list, pid)) return true;
            if (!Visible(list))
            {
                uint flags = Preserve | 0x40u | (asyncShow ? 0x4000u : 0u);
                if (!SetWindowPos(list, IntPtr.Zero, 0, 0, 0, 0, flags)) return false;
                if (asyncShow) for (int i = 0; i < 10 && !Visible(list); i++) Thread.Sleep(20);
            }
            if (!Visible(list)) return false;
            if (GetProp(list, Marker) == new IntPtr(pid)) RemoveProp(list, Marker);
            if (GetProp(list, LegacyMarker) == new IntPtr(pid)) RemoveProp(list, LegacyMarker);
            return !Owned(list, pid) && Visible(list);
        }

        internal static bool RestoreVerified(Func<IntPtr> find, int pid)
        {
            for (int i = 0; i < 5; i++)
            {
                var list = find();
                if (list != IntPtr.Zero)
                {
                    if (!Owned(list, pid)) return true;
                    if (Restore(list, pid, true)) return true;
                }
                Thread.Sleep(150);
            }
            return false;
        }
        internal static bool Alive(int pid)
        {
            try { using (var p = Process.GetProcessById(pid)) return !p.HasExited; }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
            catch (System.ComponentModel.Win32Exception) { return true; }
        }
        internal static bool RepairStale(Func<IntPtr> find, int self)
        {
            int pid = Owner(find());
            if (pid <= 0 || (pid != self && Alive(pid))) return false;
            // Keep the new session paused even if Explorer is not ready to repaint yet.
            RestoreVerified(find, pid);
            return true;
        }

        internal enum Result { Restored, Nothing, Unavailable, Failed }
        internal static Result Rescue(Func<IntPtr> find)
        {
            IntPtr list = find();
            if (list == IntPtr.Zero) return Result.Unavailable;
            int pid = Owner(list);
            if (pid <= 0) return Result.Nothing;
            var pauseKey = GetProp(list, Marker) == new IntPtr(pid) ? PauseName(pid) : LegacyPauseName(pid);
            try { using (var pause = EventWaitHandle.OpenExisting(pauseKey)) pause.Set(); }
            catch (WaitHandleCannotBeOpenedException) { /* Stale owner or an earlier build. */ }
            return RestoreVerified(find, pid) ? Result.Restored : Result.Failed;
        }
    }
}

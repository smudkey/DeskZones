namespace DeskZones;

// Temporarily change only the visibility of Explorer's icon list. Never toggle
// Explorer's persistent HideIcons setting or rewrite icon positions.
internal sealed class IconLease
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetProp(IntPtr hwnd, string name, IntPtr value);
    const uint ObjectShow=0x8002;
    delegate void WindowEvent(IntPtr hook,uint type,IntPtr hwnd,int objectId,int childId,uint thread,uint time);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,WindowEvent callback,uint pid,uint thread,uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    IntPtr listener;
    WindowEvent? callback;
    internal Action? Revealed;

    // Explorer can show the same list again after a shell refresh. Listen
    // only on that window's thread; periodic reconciliation remains a backup.
    void WatchVisibility()
    {
        if (listener!=0 || Revealed==null) return;
        uint thread=GetWindowThreadProcessId(target,out uint pid);
        if (thread==0 || pid==0) return;
        callback??=(hook,_,window,objectId,childId,_,_)=>{
            if (hook==listener && window==target && objectId==0 && childId==0 && VisibleStyle(window))
                Revealed?.Invoke();
        };
        listener=SetWinEventHook(ObjectShow,ObjectShow,0,callback,pid,thread,0);
    }
    internal static IntPtr DesktopList() => RecoveryCore.DesktopList();
    internal static bool VisibleStyle(IntPtr list) => RecoveryCore.Visible(list);
    internal static bool Owned(IntPtr list, int owner) => RecoveryCore.Owned(list, owner);
    internal static bool Restore(IntPtr list, int owner) => RecoveryCore.Restore(list, owner, false);
    IntPtr target;
    internal bool Hide(IntPtr list)
    {
        if (list == 0 || !ShellLayer.IsWindow(list)) return false;
        if (target != list && !Release()) return false;
        target = list;
        var owner = Environment.ProcessId;
        var prior = RecoveryCore.Owner(list);
        if (prior != 0 && prior != owner)
        {
            // If both processes were stopped, recover the stale lease on next launch.
            try { using var other = Process.GetProcessById((int)prior); if (!other.HasExited) return false; }
            catch (ArgumentException) { }
            if (!Restore(list, (int)prior)) return false;
        }
        // Already hidden by the user: never claim it and never show it on exit.
        if (!VisibleStyle(list)) { WatchVisibility(); return true; }
        if (!SetProp(list, RecoveryCore.Marker, owner)) return false;
        if (RecoveryCore.SetWindowPos(list, 0, 0, 0, 0, 0, RecoveryCore.Preserve | 0x80) && !VisibleStyle(list))
        {
            WatchVisibility();
            return true;
        }
        Restore(list, owner);
        return false;
    }
    internal bool Release()
    {
        if (listener!=0) { UnhookWinEvent(listener); listener=0; }
        if (!Restore(target, Environment.ProcessId)) return false;
        target = 0;
        return true;
    }
}

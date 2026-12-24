namespace DeskZones;

// Heartbeats must come from the WPF dispatcher, never from a worker thread.
sealed class IconRecovery
{
    internal sealed class Signals : IDisposable
    {
        public readonly EventWaitHandle Ready, Beat, Armed, Pause, Conflict;
        public Signals(int pid, string token, bool open)
        {
            EventWaitHandle Signal(string name, bool auto = false) => open ? EventWaitHandle.OpenExisting(name) :
                new EventWaitHandle(false, auto ? EventResetMode.AutoReset : EventResetMode.ManualReset, name);
            string prefix = @"Local\DeskZonesIcons." + token + ".";
            Ready = Signal(prefix + "Ready");
            Beat = Signal(prefix + "Beat", true);
            Armed = Signal(prefix + "Armed");
            Conflict = Signal(prefix + "Conflict");
            Pause = Signal(RecoveryCore.PauseName(pid));
        }
        public void Dispose()
        {
            Ready.Dispose(); Beat.Dispose(); Armed.Dispose(); Conflict.Dispose(); Pause.Dispose();
        }
    }

    Process? helper;
    Signals? signals;
    bool connected;
    internal bool Ready => connected && helper is { HasExited: false };
    internal bool Paused => signals?.Pause.WaitOne(0) == true;
    internal bool Conflict => signals?.Conflict.WaitOne(0) == true;
    internal void Resume() => signals?.Pause.Reset();
    internal void Pulse() => signals?.Beat.Set();
    internal void Arm(bool active)
    {
        if (signals == null || signals.Armed.WaitOne(0) == active) return;
        if (active) signals.Armed.Set(); else signals.Armed.Reset();
        Pulse();
    }
    internal async Task<bool> Start(bool sandbox)
    {
        if (Ready) return true;
        connected = false;
        try
        {
            helper?.Dispose(); helper = null;
            signals?.Dispose(); signals = null;
            string token = Guid.NewGuid().ToString("N");
            var channel = signals = new Signals(Environment.ProcessId, token, false);
            var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
            info.ArgumentList.Add("--icon-recovery");
            info.ArgumentList.Add(Environment.ProcessId.ToString());
            info.ArgumentList.Add(token);
            if (sandbox) info.ArgumentList.Add("--sandbox");
            helper = Process.Start(info);
            connected = helper != null && await Task.Run(() => channel.Ready.WaitOne(8000));
            return Ready;
        }
        catch { return false; }
    }

    internal static void Run(string[] args)
    {
        if (args.Length is not (3 or 4) || !int.TryParse(args[1], out int owner) || !Guid.TryParseExact(args[2], "N", out _)) return;
        try
        {
            using var parent = Process.GetProcessById(owner);
            if (!string.Equals(parent.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) return;
            using var channel = new Signals(owner, args[2], true);
            bool sandbox = args.Length == 4;
            Watch(parent, channel, sandbox ? () => IntPtr.Zero : RecoveryCore.DesktopList, !sandbox);
        }
        catch { /* The main process observes guard failure and releases the icon layer. */ }
    }

    const int RescueId = 0x2912;
    const uint HotKey = 0x0312;
    [StructLayout(LayoutKind.Sequential)]
    struct Message
    {
        internal IntPtr hwnd;
        internal uint msg;
        internal IntPtr key, param;
        internal uint time;
        internal int x, y;
        internal uint extra;
    }
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll")] static extern bool PeekMessageW(out Message msg, IntPtr hwnd, uint min, uint max, uint flags);
    [DllImport("user32.dll")] static extern uint MsgWaitForMultipleObjectsEx(uint count, IntPtr[] handles, uint timeout, uint mask, uint flags);
    [DllImport("kernel32.dll")] static extern bool QueryUnbiasedInterruptTime(out ulong time);
    // Excludes time spent suspended or hibernating.
    static ulong Clock() => QueryUnbiasedInterruptTime(out var ticks) ? ticks / 10000 : (ulong)Environment.TickCount64;

    internal static void Emergency(Signals channel, Func<IntPtr> find, int pid)
    {
        channel.Pause.Set();
        RecoveryCore.RestoreVerified(find, pid);
    }

    internal static void Watch(Process parent, Signals channel, Func<IntPtr> find, bool enableKey)
    {
        const uint Timeout = 15000;
        var handles = new[] { parent.Handle, channel.Beat.SafeWaitHandle.DangerousGetHandle() };
        bool registered = false, attempted = false;
        ulong last = Clock();
        int pid = parent.Id;
        PeekMessageW(out _, IntPtr.Zero, HotKey, HotKey, 0);
        channel.Ready.Set();
        try
        {
            while (true)
            {
                bool armed = channel.Armed.WaitOne(0) && !channel.Pause.WaitOne(0);
                if (!armed && attempted)
                {
                    if (registered) UnregisterHotKey(IntPtr.Zero, RescueId);
                    registered = attempted = false; channel.Conflict.Reset();
                }
                if (armed && enableKey && !attempted)
                {
                    attempted = true;
                    registered = RegisterHotKey(IntPtr.Zero, RescueId, 0x4003, 'R');
                    if (!registered) channel.Conflict.Set();
                }
                ulong elapsed = Clock() - last;
                uint wait = !armed ? uint.MaxValue : elapsed >= Timeout ? 0 : Timeout - (uint)elapsed;
                // Wait on parent exit, a UI heartbeat or WM_HOTKEY. No polling input.
                uint wake = MsgWaitForMultipleObjectsEx(2, handles, wait, 0x0080, 4);
                if (wake == 0)
                {
                    RecoveryCore.RestoreVerified(find, pid);
                    return;
                }
                if (wake == 1) last = Clock();
                else if (wake == 2)
                {
                    while (PeekMessageW(out var message, IntPtr.Zero, HotKey, HotKey, 1))
                        if (registered && message.key == RescueId && channel.Armed.WaitOne(0))
                            Emergency(channel, find, pid);
                }
                else if (wake == 258)
                {
                    if (channel.Armed.WaitOne(0) && Clock() - last >= Timeout)
                        Emergency(channel, find, pid);
                }
                else return;
            }
        }
        finally { if (registered) UnregisterHotKey(IntPtr.Zero, RescueId); }
    }
}

namespace DeskZones;

sealed partial class Desktop
{
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool PostThreadMessageW(uint thread, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetPropW(IntPtr handle, string name, IntPtr value);

    // A real list-view lives on the test UI thread, separate from the simulated
    // organizer. The production watch loop runs on a dedicated responder thread.
    async Task RecoveryChecks()
    {
        var log = Path.Combine(paths.Home, "..", "recovery.txt");
        void Check(bool ok, string message)
        {
            File.AppendAllText(log, (ok ? "PASS " : "FAIL ") + message + Environment.NewLine);
            if (!ok) throw new IOException(message);
        }
        var parent = new WindowInteropHelper(this).Handle;
        var list = CreateWindowExW(0, "SysListView32", "DeskZones recovery sample", 0x50000000, -300, -300, 80, 80, parent, 0, 0, 0);
        Check(list != 0 && list != IconLease.DesktopList() && IconLease.VisibleStyle(list), "isolated sample visible");
        var info = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
        info.ArgumentList.Add("--check-wait");
        using var worker = Process.Start(info)!;
        int pid = worker.Id;
        using var channel = new IconRecovery.Signals(pid, Guid.NewGuid().ToString("N"), false);
        uint thread = 0;
        var watch = Task.Factory.StartNew(() =>
        {
            thread = GetCurrentThreadId();
            IconRecovery.Watch(worker, channel, () => list, true);
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        bool Visible() => IconLease.VisibleStyle(list) && !IconLease.Owned(list, pid);
        void HideSample()
        {
            if (!SetPropW(list, RecoveryCore.Marker, pid) || !RecoveryCore.SetWindowPos(list, 0, 0, 0, 0, 0, RecoveryCore.Preserve | 0x80))
                throw new IOException("Cannot hide sample");
        }
        async Task Until(Func<bool> done, int ms, string name)
        {
            var timer = Stopwatch.StartNew();
            while (!done() && timer.ElapsedMilliseconds < ms) await Task.Delay(50);
            Check(done(), name + " (" + timer.ElapsedMilliseconds + " ms)");
        }
        try
        {
            await Until(() => channel.Ready.WaitOne(0), 3000, "guardian ready");
            bool reserved = RegisterHotKey(IntPtr.Zero, 0x2913, 0x4003, 'R');
            try
            {
                channel.Armed.Set(); channel.Beat.Set();
                await Until(() => channel.Conflict.WaitOne(0), 2000, "shortcut conflict reported without taking another registration");
                channel.Armed.Reset(); channel.Beat.Set();
                await Until(() => !channel.Conflict.WaitOne(0), 2000, "disarm clears shortcut state");
            }
            finally { if (reserved) UnregisterHotKey(IntPtr.Zero, 0x2913); }
            HideSample(); channel.Armed.Set(); channel.Beat.Set();
            Check(!RecoveryCore.RepairStale(() => list, Environment.ProcessId) && !Visible(), "startup leaves live owner's lease intact");
            await Task.Delay(400);
            if (!channel.Conflict.WaitOne(0))
            {
                Check(PostThreadMessageW(thread, 0x0312, 0x2912, 0), "dispatch emergency WM_HOTKEY to test thread only");
                await Until(() => Visible() && channel.Pause.WaitOne(0), 2500, "hotkey restores and pauses");
            }
            else
            {
                File.AppendAllText(log, "SKIP hotkey already registered by another application\n");
                IconRecovery.Emergency(channel, () => list, pid);
            }
            channel.Pause.Reset(); HideSample(); channel.Beat.Set();
            await Task.Delay(2000); channel.Beat.Set();
            await Task.Delay(2000);
            Check(!Visible() && !channel.Pause.WaitOne(0), "healthy heartbeat keeps sample grouped");
            var silence = Stopwatch.StartNew();
            channel.Beat.Set();
            await Until(() => Visible() && channel.Pause.WaitOne(0), 20000, "UI heartbeat loss restores before process exit");
            Check(!worker.HasExited && silence.ElapsedMilliseconds >= 14900, "timeout waits 15 seconds and does not kill owner");
            channel.Pause.Reset(); HideSample(); channel.Beat.Set();
            await Task.Delay(300);
            Check(RecoveryCore.Rescue(() => list) == RecoveryCore.Result.Restored && channel.Pause.WaitOne(0) && Visible(), "independent rescue sets pause and verifies restoration");
            channel.Pause.Reset(); HideSample(); channel.Beat.Set();
            await Task.Delay(250);
            worker.Kill();
            await Until(() => Visible() && watch.IsCompletedSuccessfully, 4000, "killed sample process immediately releases icon list");
            HideSample();
            Check(RecoveryCore.RepairStale(() => list, Environment.ProcessId) && Visible(), "startup repairs orphan left without a guardian");
            RecoveryCore.SetWindowPos(list, 0, 0, 0, 0, 0, RecoveryCore.Preserve | 0x80);
            Check(RecoveryCore.Rescue(() => list) == RecoveryCore.Result.Nothing && !IconLease.VisibleStyle(list), "untagged hidden list stays hidden");
            File.AppendAllText(log, "OK" + Environment.NewLine);
        }
        finally
        {
            if (!worker.HasExited) worker.Kill();
            try { await watch.WaitAsync(TimeSpan.FromSeconds(4)); }
            finally { DestroyWindow(list); }
        }
    }
}

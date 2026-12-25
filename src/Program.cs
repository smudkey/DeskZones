namespace DeskZones;

static class Program
{
    internal static Paths Sample(string root)
    {
        var p = new Paths(Path.Combine(root, "Settings"), Path.Combine(root, "Desktop"), Path.Combine(root, "Shared"));
        Directory.CreateDirectory(p.Desktop); Directory.CreateDirectory(p.Shared);
        return p;
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (args.FirstOrDefault()=="--icon-recovery") { IconRecovery.Run(args); return; }
        if (args is ["--shell-menu",var pid] && int.TryParse(pid,out int parent)) { ShellMenuHost.Serve(parent); return; }
        bool demo = args.Contains("--demo"), shot = false;
        bool atLogin = args is [LoginStartup.Argument];
#if DESKZONES_CHECKS
        if (args is ["--check-wait"]) { Thread.Sleep(45000); return; }
        if (args is ["--self-test"])
        {
            var root = Path.Combine(AppContext.BaseDirectory, "Sandbox-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            SelfTest.Run(root);
            return;
        }
        shot = args.Length == 1 && Desktop.Checks.ContainsKey(args[0]);
        if (shot && args[0]=="--check-startup") atLogin=true;
        if (shot) AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable", true);
#endif
        // Never fall through to the real desktop for unsupported verification switches.
        if (!shot && !atLogin && args.Any(arg => arg is not ("--desktop" or "--demo"))) { Environment.ExitCode = 2; return; }
        var testRoot = Path.Combine(AppContext.BaseDirectory, "Sandbox-" + Guid.NewGuid().ToString("N"));
        try
        {
            if (demo || shot) Directory.CreateDirectory(testRoot);
        }
        catch (Exception e) { MessageBox.Show(e.Message, "无法创建测试空间"); return; }
        // Share the instance lock with pre-DeskZones releases. Two owners
        // must never control the same Explorer desktop or profile at once.
        const string sharedInstance=@"Local\YugeDesktop-01";
        const string showPanel=@"Local\DeskZones-Show";
        using var single = new Mutex(true, sharedInstance + (demo || shot ? testRoot.Split('-').Last() : ""), out bool first);
        if (!first)
        {
            if (atLogin) return;
            if (EventWaitHandle.TryOpenExisting(showPanel, out var ev)) { using (ev) ev.Set(); }
            else MessageBox.Show("旧版本正在运行。请先从系统托盘退出旧版本，再启动 DeskZones。原有布局和归档记录会保留。", "DeskZones 1.4.39");
            return;
        }
        try
        {
            bool repaired=!demo && !shot && RecoveryCore.RepairStale(RecoveryCore.DesktopList,Environment.ProcessId);
#if DESKZONES_CHECKS
            if (args.Contains("--check-stack")) RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
#endif
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var paths = demo || shot ? Sample(testRoot) : Paths.Local();
#if DESKZONES_CHECKS
            if (shot && args[0]=="--check-licenses") Desktop.CheckConsent(paths);
#endif
            if (!shot && !LicenseCenter.Accept(paths.Home)) { app.Shutdown(); return; }
            var win = new Desktop(paths, demo || shot, shot, repaired, atLogin);
            app.MainWindow = win;
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            using var showEv = new EventWaitHandle(false, EventResetMode.AutoReset, demo || shot ? null : showPanel);
            ThreadPool.RegisterWaitForSingleObject(showEv, (_, _) => win.Dispatcher.InvokeAsync(win.Reveal), null, -1, false);
            app.Run(win);
        }
        catch (Exception e)
        {
            if (shot) File.WriteAllText(Path.Combine(testRoot, "error.txt"), e.ToString());
            else MessageBox.Show(e.Message, "DeskZones");
        }
    }
}


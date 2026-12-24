namespace DeskZones;

// Shell providers run arbitrary synchronous work during binding, enumeration
// and submenu drawing. Never load them on the desktop's dispatcher.
static partial class ShellMenuHost
{
    internal record Item(string Path,bool Folder,bool Link,string? SystemId)
    {
        internal Entry Resolve()=>SystemId==null
            ? new Entry(Path,Link ? "分区入口" : "",Folder,DateTime.MinValue)
            : SystemEntry.All.Single(s=>s.Id==SystemId).AsEntry();
    }
    internal record Request(int X,int Y,bool Extended,bool Control,string Title,string[] Actions,Item[] Items)
    {
#if DESKZONES_CHECKS
        public string Probe { get; init; }="";
#endif
    }

    internal static Task<int> Open(FrameworkElement tile,Entry[] files,bool keyboard,
        (string Name,Action Action)[] actions,CancellationToken cancel)
    {
        if (PresentationSource.FromVisual(tile) is not HwndSource source || source.IsDisposed ||
            files.Any(f=>f.ArchiveItem!=null)) return Task.FromResult(ShellFileMenu.Unavailable);
        var point=default(ShellLayer.XY);
        if (keyboard || !ShellLayer.GetCursorPos(out point))
        {
            var p=tile.PointToScreen(new Point(tile.ActualWidth/2,tile.ActualHeight/2));
            point=new() { x=(int)Math.Round(p.X),y=(int)Math.Round(p.Y) };
        }
        var mods=Keyboard.Modifiers;
        var request=new Request(point.x,point.y,!keyboard && mods.HasFlag(ModifierKeys.Shift),
            mods.HasFlag(ModifierKeys.Control),L("DeskZones"),actions.Select(a=>a.Name).ToArray(),
            files.Select(f=>new Item(f.Path,f.Folder,f.IsZoneLink,f.Shortcut?.Id)).ToArray());
#if DESKZONES_CHECKS
        if (ShellFileMenu.Inspect!=null)
            return Task.FromResult(ShellFileMenu.Show(source,files,request,()=>{},()=>true));
        request=request with { Probe=Probe };
#endif
        return Task.Run(()=>Run(request,cancel),cancel);
    }

#if DESKZONES_CHECKS
    internal static string Probe="";
#endif
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
    [DllImport("user32.dll")] static extern UIntPtr SetTimer(IntPtr hwnd,UIntPtr id,uint interval,IntPtr callback);
    [DllImport("user32.dll")] static extern bool KillTimer(IntPtr hwnd,UIntPtr id);
    [DllImport("kernel32.dll")] static extern uint SetErrorMode(uint mode);

    // At most one idle helper. Check out the entire process (including both
    // pipes) so a late reply can never be consumed by a different click.
    static readonly object gate=new();
    static Task<Process?>? idle;
    static bool stopping;
    static long expires;
    const int Lifetime=120000;
    static readonly System.Threading.Timer expiry=new(_=>ReleaseIdle(false));

    static Process? Start()
    {
        var info=new ProcessStartInfo(Environment.ProcessPath!) {
            UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
            RedirectStandardInput=true,RedirectStandardOutput=true,
            StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=Encoding.UTF8
        };
        info.ArgumentList.Add("--shell-menu");
        info.ArgumentList.Add(Environment.ProcessId.ToString());
        try { return Process.Start(info); }
        catch (System.ComponentModel.Win32Exception) { return null; }
    }

    static void Park(Task<Process?> worker)
    {
        idle=worker;
        expires=Environment.TickCount64+Lifetime;
        expiry.Change(Lifetime,Timeout.Infinite);
    }

    internal static void Warm()
    {
        lock (gate)
            if (!stopping && idle==null) Park(Task.Run(Prime));
    }

    static async Task<Process?> Prime()
    {
        var child=Start();
        if (child==null) return null;
        try
        {
            await child.StandardInput.WriteLineAsync("prime");
            if (await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(2))=="primed")
                return child;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or InvalidOperationException) { }
        try { if (!child.HasExited) child.Kill(); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        Close(child);
        return null;
    }

    internal static void Shutdown()=>ReleaseIdle(true);

    static void ReleaseIdle(bool shutdown)
    {
        Task<Process?>? retired;
        lock (gate)
        {
            if (shutdown) stopping=true;
            else if (Environment.TickCount64<expires) return;
            retired=idle;
            idle=null;
        }
        if (retired!=null) _=Task.Run(async ()=>{
            try { Close(await retired); }
            catch (Exception) { /* Preloading is best effort. */ }
        });
    }

    static void Close(Process? process)
    {
        if (process==null) return;
        using (process)
        {
            try { process.StandardInput.Close(); } catch (IOException) { }
            process.StandardOutput.Close();
        }
    }

    static async Task<Process?> Rent()
    {
        Task<Process?>? worker;
        lock (gate)
        {
            if (stopping) return null;
            worker=idle;
            idle=null;
            expiry.Change(Timeout.Infinite,Timeout.Infinite);
        }
        if (worker!=null && await worker is { } child)
        {
            if (!child.HasExited) return child;
            Close(child);
        }
        return Start();
    }

    static async Task<int> Run(Request request,CancellationToken cancel)
    {
#if DESKZONES_CHECKS
        var elapsed=Stopwatch.StartNew();
#endif
        var child=await Rent();
        if (child==null) return ShellFileMenu.Unavailable;
        bool committed=false;
        bool reusable=false;
        try
        {
            cancel.ThrowIfCancellationRequested();
            AllowSetForegroundWindow(child.Id);
            var timeout=TimeSpan.FromMilliseconds(2500);
            await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request)).WaitAsync(timeout,cancel);
            while (true)
            {
                var line=await child.StandardOutput.ReadLineAsync().WaitAsync(timeout,cancel);
#if DESKZONES_CHECKS
                if (request.Probe!="") File.AppendAllText(Path.Combine(AppContext.BaseDirectory,"host-trace.txt"),$"{request.Probe} {elapsed.ElapsedMilliseconds} {line} {child.Id}\n");
#endif
                if (line=="loading" || line=="alive") continue;
                if (line=="invoke")
                {
                    // Hand off only after an explicit selection. Never terminate
                    // an active Shell operation (e.g. a move or a confirmation).
                    cancel.ThrowIfCancellationRequested();
                    committed=true;
                    await child.StandardInput.WriteLineAsync("go");
                    // Shell prompts may stay open indefinitely. Stop listening
                    // on a new click, but leave the selected operation alone.
                    var reply=await child.StandardOutput.ReadLineAsync().WaitAsync(cancel);
                    reusable=int.TryParse(reply,out var status);
                    return reusable ? status : ShellFileMenu.Failed;
                }
                if (int.TryParse(line,out int result))
                {
                    reusable=true;
                    return result;
                }
                return ShellFileMenu.Unavailable;
            }
        }
        catch (IOException) when (committed) { return ShellFileMenu.Failed; }
        finally
        {
            bool parked=false;
            if (reusable && !child.HasExited)
                lock (gate)
                    if (!stopping && idle==null)
                    {
                        Park(Task.FromResult<Process?>(child));
                        parked=true;
                    }
            if (!parked)
            {
                try { if (!reusable && !committed && !child.HasExited) child.Kill(); }
                catch (InvalidOperationException) { }
                finally { Close(child); }
            }
        }
    }

    // Called before the singleton, tray, database and desktop-icon recovery.
    // This process owns a private top-level window, not an Explorer child.
    internal static void Serve(int parentId)
    {
        try
        {
            SetErrorMode(0x0001|0x0002);
            using var parent=Process.GetProcessById(parentId);
            if (!string.Equals(parent.MainModule?.FileName,Environment.ProcessPath,StringComparison.OrdinalIgnoreCase)) return;
            using var input=new StreamReader(Console.OpenStandardInput(),Encoding.UTF8);
            using var output=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)) { AutoFlush=true };
            Forms.Application.OleRequired();
            using var source=new HwndSource(new HwndSourceParameters("DeskZones.Menu") {
                WindowStyle=unchecked((int)0x80000000),ExtendedWindowStyle=0x80,
                Width=1,Height=1
            });
            UIntPtr timer=0;
            var handle=source.Handle;
            IntPtr Pulse(IntPtr hwnd,int message,IntPtr w,IntPtr l,ref bool handled)
            {
                if (message==0x113 && timer!=0 && (UIntPtr)w==timer)
                {
                    handled=true;
                    if (parent.HasExited) Environment.Exit(0);
                    try { output.WriteLine("alive"); }
                    catch (IOException) { Environment.Exit(0); }
                }
                return 0;
            }
            source.AddHook(Pulse);
            void Ready()
            {
                output.WriteLine("alive");
                timer=SetTimer(handle,0x5967,450,0);
                if (timer==0) throw new IOException();
                SetForegroundWindow(handle);
            }
            bool Invoke()
            {
                KillTimer(handle,timer); timer=0;
                output.WriteLine("invoke");
                return input.ReadLine()=="go";
            }
            // Pump STA messages between requests as well as inside the menu.
            // Only the window and loaded providers survive; each selection
            // receives fresh Shell objects, verbs and application actions.
            async void Listen()
            {
                try
                {
                    while (await Task.Run(input.ReadLine) is string json)
                    {
                        if (parent.HasExited) return;
                        if (json=="prime")
                        {
                            ShellFileMenu.Prime(handle);
                            output.WriteLine("primed");
                            continue;
                        }
                        if (JsonSerializer.Deserialize<Request>(json) is not {Items.Length:>0} request) return;
                        output.WriteLine("loading");
                        SetWindowPos(handle,0,request.X,request.Y,1,1,0x14);
                        var files=request.Items.Select(f=>f.Resolve()).ToArray();
#if DESKZONES_CHECKS
                        SetMenuProbe(request);
#endif
                        int result=ShellFileMenu.Show(source,files,request,Ready,Invoke);
                        if (timer!=0) { KillTimer(handle,timer); timer=0; }
                        output.WriteLine(result);
                    }
                }
                catch (Exception) { /* Terminate this helper on provider or pipe failure. */ }
                finally { source.Dispatcher.BeginInvokeShutdown(DispatcherPriority.Send); }
            }
            source.Dispatcher.BeginInvoke(Listen);
            Dispatcher.Run();
        }
        catch (Exception) { /* A closed pipe before handoff reports an unavailable menu. */ }
    }
}

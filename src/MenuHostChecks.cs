namespace DeskZones;

static partial class ShellMenuHost
{
    [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr hwnd,uint msg,IntPtr w,IntPtr l);
    static void SetMenuProbe(Request request)
    {
        ShellFileMenu.Inspect=null;
        switch (request.Probe)
        {
            case "system":
                ShellFileMenu.Inspect=(menu,_,verb)=>Desktop.CheckSystemCommands(menu,verb,request.Items.Single().SystemId!);
                break;
            case "stalled": Thread.Sleep(15000); break;
            case "exit": Environment.Exit(4); break;
            case "track":
                ShellFileMenu.Inspect=(_,owner,_)=>{
                    _=Task.Run(async ()=>{
                        await Task.Delay(3200);
                        PostMessageW(owner,0x1f,0,0);
                    });
                    return null;
                };
                break;
            case "local":
                ShellFileMenu.Inspect=(_,_,_)=>0x7000;
                break;
            case "next":
                ShellFileMenu.Inspect=(_,_,_)=>0x7001;
                break;
        }
    }
}

sealed partial class Desktop
{
    async Task MenuSpeedChecks()
    {
        var root=Path.GetDirectoryName(paths.Home)!;
        if (!demo || !shot || !Path.GetFileName(root).StartsWith("Sandbox-")) throw new IOException("Sandbox only");
        var log=Path.Combine(root,"menu-speed.txt");
        var zone=layout.Zones.First(z=>z.Id=="inbox");
        ShellMenuHost.Probe="local";
        ShellMenuHost.Warm();
        await Task.Delay(1500);
        for(int i=0;i<6;i++)
        {
            var dir=Directory.CreateDirectory(Path.Combine(root,"测试目录 "+i));
            var text=Path.Combine(dir.FullName,"样例 "+i+".txt");
            File.WriteAllText(text,"sample");
            foreach(var info in new FileSystemInfo[]{dir,new FileInfo(text)})
            {
                var item=Entry.FromDisk(info,"映射",true)!;
                var elapsed=Stopwatch.StartNew();
                var result=await ShellMenuHost.Open(zones[zone.Id],[item],true,FileActions(zones[zone.Id],item,zone,true),default);
                File.AppendAllText(log,$"{info.Name} {elapsed.ElapsedMilliseconds}ms result={result}\n");
                if (result!=0) throw new IOException("Unexpected menu result");
            }
        }
        File.AppendAllText(log,"OK\n");
    }

    async Task MenuHostChecks()
    {
        var root=Path.GetDirectoryName(paths.Home)!;
        if (!demo || !shot || !Path.GetFileName(root).StartsWith("Sandbox-")) throw new IOException("Sandbox only");
        var log=Path.Combine(root,"menu-host.txt");
        void Check(bool success,string label)
        {
            File.AppendAllText(log,(success?"PASS ":"FAIL ")+label+Environment.NewLine);
            if (!success) throw new IOException(label);
        }
        var folder=Directory.CreateDirectory(Path.Combine(root,"桌面 文件夹"));
        var item=Entry.FromDisk(folder,"映射",true)!;
        var zone=layout.Zones.First(z=>z.Id=="inbox");
        async Task<int> Open(string probe,CancellationToken cancel=default)
        {
            ShellMenuHost.Probe=probe;
            return await ShellMenuHost.Open(zones[zone.Id],[item],true,[("测试操作",()=>{}),("另一操作",()=>{})],cancel);
        }
        bool IsFallback()=>FluentMenu.Latest!=null && FluentMenu.Latest.TryGetTarget(out var menu) && menu.IsOpen;
        ShellMenuHost.Warm();
        Check(await Open("local")==0,"isolated folder menu returns local command");
        Check(await Open("next")==1,"second request returns its own command");
        var workers=File.ReadLines(Path.Combine(AppContext.BaseDirectory,"host-trace.txt"))
            .Where(s=>s.Contains(" loading ")).TakeLast(2).Select(s=>s.Split(' ')[^1]).ToArray();
        Check(workers.Length==2 && workers[0]==workers[1],"native menu process reused");
        ShellMenuHost.Probe="exit";
        FileMenu(zones[zone.Id],item,zone,true);
        for(int i=0;i<80 && activeMenu!=null;i++) await Task.Delay(75);
        Check(activeMenu==null && !IsFallback(),"helper exit does not show a local menu");
        Embed();await Task.Delay(180);
        Check(Embedded,"desktop attached");
        var watch=Stopwatch.StartNew();
        var normal=Open("track");
        await Task.Delay(250);
        Check(!normal.IsCompleted && watch.ElapsedMilliseconds<1500 && !hold,"dispatcher remains available while menu is open");
        int result=await normal;
        Check(result==ShellFileMenu.Cancelled && watch.ElapsedMilliseconds>=3100,"real folder menu stays open beyond timeout, then cancels");
        using (var stop=new CancellationTokenSource(250))
        {
            bool cancelled=false;
            try { await Open("stalled",stop.Token); } catch (OperationCanceledException) { cancelled=true; }
            Check(cancelled,"stale folder request cancelled");
        }
        watch.Restart();
        ShellMenuHost.Probe="stalled";
        FileMenu(zones[zone.Id],item,zone,true);
        int pulses=0;
        while (activeMenu!=null && watch.ElapsedMilliseconds<8500) { await Task.Delay(75);pulses++; }
        Check(!IsFallback() && !hold && activeMenu==null && pulses>=15 && watch.ElapsedMilliseconds<4700,
            $"hung provider: no local menu, {pulses} UI ticks");
        Check(await Open("local")==0 && !IsFallback(),"next click loads the native menu with no cooldown");
        Check(Embedded && shell!.Valid && folder.Exists,"desktop and folder intact");
        File.AppendAllText(log,"OK"+Environment.NewLine);
    }
}

namespace DeskZones;

sealed partial class Desktop
{
    // Enumerate the actual Shell menu but choose no Windows command.
    internal static uint CheckSystemCommands(IntPtr menu,Func<uint,string> verb,string id)
    {
        int count=MenuCheckNative.GetMenuItemCount(menu);
        var commands=Enumerable.Range(0,count).Select(i=>verb(ShellFileMenu.GetMenuItemID(menu,i)))
            .Where(s=>s!="").ToHashSet();
        var standard=commands.Where(v=>v is "open" or "properties" or "manage" or "empty" or "link");
        File.AppendAllText(Path.Combine(AppContext.BaseDirectory,"system-verbs.txt"),id+" "+string.Join(",",standard)+"\n");
        var sub=MenuCheckNative.GetSubMenu(menu,count-1);
        if (sub==0 || MenuCheckNative.GetMenuItemCount(sub)<2 ||
            commands.Overlaps(["cut","delete","rename"]) || !commands.Contains("open")) return 0;
        if (id=="bin" && !commands.Contains("empty")) return 0;
        if (id=="computer" && !(commands.Contains("manage") && commands.Contains("properties"))) return 0;
        return ShellFileMenu.GetMenuItemID(sub,0);
    }

    void CheckSystemClick(FrameworkElement tile,Action<bool,string> check,string label)
    {
        bool seen=false;
        ShellFileMenu.Inspect=(menu,_,verb)=>{
            var count=MenuCheckNative.GetMenuItemCount(menu);
            var sub=MenuCheckNative.GetSubMenu(menu,count-1);
            var caption=new StringBuilder(160);
            MenuCheckNative.GetMenuStringW(sub,(uint)(MenuCheckNative.GetMenuItemCount(sub)-1),caption,caption.Capacity,0x400);
            seen=caption.ToString()==L("从 DeskZones 移除…") && Enumerable.Range(0,count).Any(i=>verb(ShellFileMenu.GetMenuItemID(menu,i))=="open");
            return 0;
        };
        try
        {
            tile.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Right)
                {RoutedEvent=UIElement.MouseRightButtonUpEvent});
            check(seen && activeMenu==null,label+" uses Shell menu with safe removal in DeskZones submenu");
        }
        finally { ShellFileMenu.Inspect=null; }
    }

    async Task SystemMenuChecks()
    {
        var root=Path.GetDirectoryName(paths.Home)!;
        if (!demo || !shot || !Path.GetFileName(root).StartsWith("Sandbox-")) throw new IOException("Sandbox only");
        var log=Path.Combine(root,"system-menu.txt");
        void Check(bool success,string label)
        {
            File.AppendAllText(log,(success?"PASS ":"FAIL ")+label+Environment.NewLine);
            if (!success) throw new IOException(label);
        }
        ShellMenuHost.Warm();
        ShellMenuHost.Probe="system";
        var zone=layout.Zones.First(z=>z.Id=="inbox");
        var picked=Inbox().Take(2).ToArray();
        selection.UnionWith(picked.Select(f=>f.Key));
        foreach (var item in SystemEntry.All)
        {
            var entry=item.AsEntry();
            var result=await ShellMenuHost.Open(zones[zone.Id],FileSelection(entry),true,SystemActions(item),default);
            Check(result==0,item.Title+" native commands and independent selection: "+result);
        }
        var bin=SystemEntry.All.Single(s=>s.Id=="bin");
        var face=ReturnedFace(new ReturnedIcon("test",bin.AsEntry(),new Rect(0,0,86,76),38));
        board.Children.Add(face);
        await Task.Delay(150);
        CheckSystemClick(face,Check,"restored system icon");
        ShellMenuHost.Probe="track";
        var timer=Stopwatch.StartNew();
        int closed=await ShellMenuHost.Open(face,[bin.AsEntry()],true,SystemActions(bin),default);
        Check(closed==ShellFileMenu.Cancelled && timer.ElapsedMilliseconds>=3100,"Recycle Bin menu shown and cancelled without invocation");
        Check(picked.All(f=>selection.Contains(f.Key)),"file selection untouched");
        File.AppendAllText(log,"OK\n");
    }
}

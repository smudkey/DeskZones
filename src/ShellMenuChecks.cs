namespace DeskZones;

sealed partial class Desktop
{
    static class MenuCheckNative
    {
        [DllImport("user32.dll")] internal static extern int GetMenuItemCount(IntPtr menu);
        [DllImport("user32.dll")] internal static extern IntPtr GetSubMenu(IntPtr menu,int index);
        [DllImport("user32.dll")] internal static extern bool PostMessageW(IntPtr hwnd,uint msg,IntPtr w,IntPtr l);
        [DllImport("user32.dll")] internal static extern IntPtr SendMessageW(IntPtr hwnd,uint msg,IntPtr w,IntPtr l);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern int GetMenuStringW(IntPtr menu,uint index,StringBuilder buffer,int length,uint flags);
    }

    async Task ShellMenuChecks()
    {
        var root=Path.GetDirectoryName(paths.Home)!;
        if (!demo || !shot || !Path.GetFileName(root).StartsWith("Sandbox-")) throw new IOException("Sandbox only");
        var log=Path.Combine(root,"shell-menu.txt");
        void Check(bool success,string label)
        {
            File.AppendAllText(log,(success?"PASS ":"FAIL ")+label+Environment.NewLine);
            if (!success) throw new IOException(label);
        }
        var inbox=layout.Zones.First(z=>z.Id=="inbox");
        string folder=Path.Combine(root,"映射 目录");
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,"测试 文字.txt");
        File.WriteAllText(path,"sample");
        var file=Entry.FromDisk(new FileInfo(path),"映射",true)!;
        var directory=Entry.FromDisk(new DirectoryInfo(folder),"映射",true)!;
        var verbs=new Dictionary<string,uint>();
        string? choose=null;
        bool seen=false,tracking=false;
        uint? Inspect(IntPtr menu,IntPtr owner,Func<uint,string> verb)
        {
            seen=true;
            verbs.Clear();
            int count=MenuCheckNative.GetMenuItemCount(menu);
            var sub=MenuCheckNative.GetSubMenu(menu,count-1);
            Check(sub!=0 && MenuCheckNative.GetMenuItemCount(sub)>=4,"DeskZones submenu appended to Shell menu");
            if (choose=="select-all")
            {
                for(int i=0;i<MenuCheckNative.GetMenuItemCount(sub);i++)
                {
                    var caption=new StringBuilder(160);
                    MenuCheckNative.GetMenuStringW(sub,(uint)i,caption,caption.Capacity,0x400);
                    if (caption.ToString().StartsWith("全选本区")) return ShellFileMenu.GetMenuItemID(sub,i);
                }
                return 0;
            }
            for(int i=0;i<count-1;i++)
            {
                var id=ShellFileMenu.GetMenuItemID(menu,i);
                var name=verb(id);
                if (name!="") verbs[name]=id;
                var child=MenuCheckNative.GetSubMenu(menu,i);
                if (child!=0 && choose=="track")
                {
                    var caption=new StringBuilder(160);
                    MenuCheckNative.GetMenuStringW(menu,(uint)i,caption,caption.Capacity,0x400);
                    if (caption.ToString().Contains("发送到") || caption.ToString().Contains("Send to"))
                    {
                        MenuCheckNative.SendMessageW(owner,0x117,child,i);
                        Check(MenuCheckNative.GetMenuItemCount(child)>0,"Send to submenu populated");
                    }
                }
            }
            if (choose=="track")
            {
                _=Task.Run(async ()=>{
                    await Task.Delay(350);
                    MenuCheckNative.PostMessageW(owner,0x1f,0,0); // WM_CANCELMODE, only our sandbox HWND
                });
                return null;
            }
            return choose!=null ? verbs.GetValueOrDefault(choose) : 0;
        }
        ShellFileMenu.Inspect=Inspect;
        void Show(Entry entry,string? command=null)
        {
            choose=command;seen=false;
            var owner=zones[inbox.Id];
            var source=(HwndSource)PresentationSource.FromVisual(owner)!;
            IntPtr Hook(IntPtr hwnd,int message,IntPtr w,IntPtr l,ref bool handled)
            {
                if (message==0x211) tracking=true; // WM_ENTERMENULOOP
                return 0;
            }
            source.AddHook(Hook);
            try { FileMenu(owner,entry,inbox,true); }
            finally { source.RemoveHook(Hook); }
            Check(seen && !hold,"Shell handler reached and released for "+entry.Name);
        }
        try
        {
            Show(file,"track");
            Check(tracking && verbs.ContainsKey("copy") && verbs.ContainsKey("cut") && verbs.ContainsKey("delete") &&
                verbs.ContainsKey("rename") && verbs.ContainsKey("properties"),"native file menu displayed and cancelled");
            Show(directory);
            Check(verbs.ContainsKey("open") && verbs.ContainsKey("properties"),"native folder commands");
            var link=Path.Combine(root,"样例 快捷方式.lnk");
            SampleShortcut(link,path);
            Show(Entry.FromDisk(new FileInfo(link),"映射",true)!);
            Check(verbs.ContainsKey("open") && verbs.ContainsKey("properties"),"shortcut gets native commands");
            Show(new Entry(path,"分区入口",false,file.Time));
            Check(!verbs.ContainsKey("delete") && verbs.ContainsKey("copy"),"zone reference protects original");
            Embed();await Task.Delay(180);tracking=false;
            Show(file,"track");
            Check(Embedded && tracking,"embedded menu runs on the zone HWND");
            var observe=TestSheet.Observe();
            Show(file,"properties");
            Check((await observe).Contains("测试 文字"),"Shell command opens the right property sheet");
            var multi=Inbox().Take(2).ToArray();
            var tile=Descendants<Border>(zones[inbox.Id]).First(t=>t.Focusable && t.DataContext is Entry);
            choose="select-all";
            tile.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Right)
                {RoutedEvent=UIElement.MouseRightButtonUpEvent});
            Check(selection.Count>=2 && multi.All(f=>selection.Contains(f.Key)),"right click dispatches DeskZones submenu command");
            selection.Clear();
            selection.UnionWith(multi.Select(f=>f.Key));
            Show(multi[0]);
            Check(verbs.ContainsKey("copy") && !verbs.ContainsKey("rename"),"multi-select Shell commands");
            Show(file);
            Check(verbs.ContainsKey("rename"),"mapped item ignores unrelated selection");
            var sample=multi[0];
            var savedGroup=Group(sample);
            var renamed="改名验证"+sample.Ext;
            var target=Path.Combine(paths.Desktop,renamed);
            selection.Clear();
            _=Dispatcher.BeginInvoke(()=>Show(sample,"rename"));
            Sheet? Editor()=>Application.Current.Windows.OfType<Sheet>().FirstOrDefault(w=>w.IsVisible);
            for(int i=0;i<60 && Editor()==null;i++) await Task.Delay(60);
            var editor=Editor() ?? throw new IOException("Missing rename prompt");
            Descendants<TextBox>(editor).Single().Text=renamed;
            Descendants<Button>(editor).Single(b=>b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<60 && !desktop.Any(f=>f.Path==target);i++) await Task.Delay(60);
            Check(File.Exists(target) && !File.Exists(sample.Path) &&
                desktop.Any(f=>f.Path==target && Group(f)==savedGroup),"renamed desktop file stays in original zone");
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            Check(zones[inbox.Id].IsLoaded,"zone ready after the rename refresh");
            FileMenu(zones[inbox.Id],new Entry(path+".missing","分区入口",false,file.Time),inbox);
            await Task.Delay(160);
            Check((FluentMenu.Latest==null || !FluentMenu.Latest.TryGetTarget(out var fallback) || !fallback.IsOpen) &&
                status.Text.Contains("Delete"),"missing reference offers removal shortcut without substituting a menu: "+status.Text);
            Check(File.ReadAllText(path)=="sample","sample unchanged");
        }
        finally { ShellFileMenu.Inspect=null; }
        File.AppendAllText(log,"OK"+Environment.NewLine);
    }
}

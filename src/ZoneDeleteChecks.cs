namespace DeskZones;

sealed partial class Desktop
{
    async Task ZoneDeleteChecks()
    {
        string log = Path.Combine(paths.Home,"..","zone-delete.txt");
        void Check(bool success,string label)
        {
            File.AppendAllText(log,(success?"PASS ":"FAIL ")+label+Environment.NewLine);
            if(!success) throw new IOException(label);
        }
        async Task Wait(Func<bool> done,string name)
        {
            for(int i=0;i<100 && !done();i++) await Task.Delay(50);
            Check(done(),name);
        }
        static string Name(DependencyObject o)=>System.Windows.Automation.AutomationProperties.GetName(o);
        async Task<Sheet> Confirm(Zone z)
        {
            ZoneMenu(z,zones[z.Id]); await Task.Delay(170);
            if(FluentMenu.Latest==null || !FluentMenu.Latest.TryGetTarget(out var menu)) throw new IOException("missing menu");
            var action=menu.Items.OfType<MenuItem>().Last();
            Check(Name(action)=="删除此分区…","zone delete is last, separate from file delete");
            if(z.Name=="项目资料") Capture(menu,"delete-zone-menu"); menu.IsOpen=false;
            _ = Dispatcher.BeginInvoke(()=>action.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)));
            Sheet? Find()=>Application.Current.Windows.OfType<Sheet>().FirstOrDefault(s=>s.IsVisible);
            await Wait(()=>Find()!=null,"confirmation opens");
            await Task.Delay(160);
            return Find()!;
        }
        async Task Choose(Sheet d,string label)
        {
            Descendants<Button>(d).Single(b=>Name(b)==label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(340);
        }
        var real=IconLease.DesktopList();
        bool original=IconLease.VisibleStyle(real);
        var list=CreateWindowExW(0,"SysListView32","DeskZones sample",0x50000000,-300,-300,80,80,new WindowInteropHelper(this).Handle,0,0,0);
        Check(list!=0 && list!=real,"test owns a separate list");
        try
        {
            var shortcut=Path.Combine(paths.Shared,"公共样例.url");
            File.WriteAllText(shortcut,"[InternetShortcut]\nURL=about:blank");
            await Wait(()=>!loading && desktop.Any(e=>e.Path==shortcut),"common desktop shortcut indexed");
            var items=new[]{desktop.First(e=>e.Path==shortcut),desktop.First(e=>e.Folder),Inbox().First(e=>e.Ext==".docx")};
            var mapped=Path.GetFullPath(Path.Combine(paths.Home,"..","Mapped"));
            Directory.CreateDirectory(mapped);
            var child=Path.Combine(mapped,"保留文件.txt");
            File.WriteAllText(child,"untouched");
            var z=new Zone { Name="项目资料", X=180,Y=110,Width=340,Height=245 };
            AddZone(z);
            Place(items.Select(e=>e.Key).ToArray(),z,null);
            AddTabs(z,[mapped]);
            await Wait(()=>!loading && z.Portal && Members(z).Any(e=>e.Path==child),"folder tab in front of grouped items");
            sampleIconList=list;
            var target=DisplayTarget.Choose(DisplayTarget.Screens(),prefs.Monitor);
            shellSpots=new(StringComparer.OrdinalIgnoreCase);
            int i=0;
            foreach(var e in items)
                shellSpots[e.Path]=new IconSpot(target.X+14,target.Y+2+100*i++,77,100);
            Embed(); await Wait(()=>iconsActive,"organizer ready");
            var locked=Area(z);
            z.Locked=true; RemoveZone(z);
            Check(layout.Zones.Contains(z) && Area(z)==locked,"lock prevents deletion");
            z.Locked=false;
            var prompt=await Confirm(z);
            Check(Descendants<TextBlock>(prompt).Any(t=>t.Text.Contains("3 个桌面项目")) &&
                Descendants<TextBlock>(prompt).Any(t=>t.Text.Contains("1 个文件夹映射")),"counts home items even on another tab");
            Capture((FrameworkElement)prompt.Content,"delete-zone-confirm");
            await Choose(prompt,"取消");
            Check(layout.Zones.Contains(z) && items.All(e=>Group(e)==z.Id),"cancel keeps zone and membership");
            await Choose(await Confirm(z),"删除分区");
            Check(!layout.Zones.Contains(z) && items.All(e=>Group(e)==OnDesktop) && items.All(e=>layout.Zones.All(a=>Members(a).All(f=>f.Key!=e.Key))),"no automatic regrouping");
            Check(items.All(e=>e.Folder ? Directory.Exists(e.Path) : File.Exists(e.Path)) && File.ReadAllText(child)=="untouched","original desktop files and mapped file stay put");
            Check(iconsActive && returned.Count==3 && returned.Values.All(r=>shell!.At(r.Host,r.Bounds)),"all three original-position desktop hosts visible");
            Check(items.Select((e,n)=>target.Pixels(returned[e.Key].Bounds).Top==target.Y+2+100*n &&
                target.Pixels(returned[e.Key].Bounds).Left==target.X).All(v=>v),"Windows coordinates preserved");
            CaptureNative("returned-icons");
            var backup=store.Load<Workspace>("prior-workspace")!;
            Check(backup.Panel.Zones.Any(a=>a.Id==z.Id && a.Tabs.Count==1) && items.All(e=>GroupIn(backup.Panel,e)==z.Id),"recoverable pre-delete snapshot");
            await Reload();
            Check(returned.Count==3 && items.All(e=>GroupIn(store.Load<Layout>("layout")!,e)==OnDesktop),"reload and persisted layout retain returned items");
            var inbox=layout.Zones.Single(a=>a.Id=="inbox");
            Place([items[0].Key],inbox,null);
            Check(!returned.ContainsKey(items[0].Key) && Group(items[0])=="inbox","explicit grouping removes independent icon");
            UndoGroup();
            Check(returned.ContainsKey(items[0].Key),"group undo restores desktop position");
            LoadWorkspace(backup);
            await Wait(()=>!loading && Embedded && iconsActive && returned.Count==0 && items.All(e=>Group(e)==z.Id),"restore layout and return to previous grouping");
            var dirs=layout.Zones.Single(a=>a.Id=="dirs");
            i=0;
            foreach(var e in desktop.Where(e=>Group(e)=="dirs"))
                shellSpots[e.Path]=new IconSpot(target.X+14,target.Y+2+100*i++,77,100);
            await Choose(await Confirm(dirs),"删除分区");
            Check(returned.Count==i && i>0 && layout.Zones.All(a=>a.Id!="dirs"),"built-in removal includes implicit default members");
            string newFolder=Path.Combine(paths.Desktop,"新建样例目录");
            shellSpots[newFolder]=new IconSpot(target.X+91,target.Y+2,77,100);
            Directory.CreateDirectory(newFolder);
            await Wait(()=>!loading && returned.ContainsKey(Entry.Identity(newFolder)),"a new item in a removed category stays on the desktop");
            var fav=layout.Zones.Single(a=>a.Id=="fav");
            i=0;
            foreach(var e in desktop.Where(e=>Group(e)=="fav"))
                shellSpots[e.Path]=new IconSpot(target.X+168+77*(i/6),target.Y+2+100*(i++%6),77,100);
            shellSpots["::{645FF040-5081-101B-9F08-00AA002F954E}"]=new IconSpot(target.X+91,target.Y+102,77,100);
            await Choose(await Confirm(fav),"删除分区");
            Check(!HasFavorites && returned.Values.Any(item=>item.File.Shortcut?.Id=="bin") && iconsActive,
                "deleting favorites releases native system entries");
            _=Dispatcher.BeginInvoke(DesktopIconSettings);
            Sheet? FindSheet()=>Application.Current.Windows.OfType<Sheet>().FirstOrDefault(w=>w.IsVisible);
            await Wait(()=>FindSheet()!=null,"system settings remain available after deleting favorites");
            await Task.Delay(170);
            var locations=FindSheet()!;
            Check(Descendants<ComboBox>(locations).Single(c=>Name(c)=="回收站").SelectedIndex==1,"location shows desktop after returning system icons");
            locations.Close(); await Task.Delay(120);
            shellSpots.Clear(); Draw();
            Check(!iconsActive && originalsPaused && IconLease.VisibleStyle(list),"missing coordinates fall back to original Windows icons");
            Check(shell!.Handles.All(h=>!IconLease.VisibleStyle(h)),"missing coordinates never leave a second layer over Explorer");
            StopNative();
            Check(real==IconLease.DesktopList() && original==IconLease.VisibleStyle(real),"personal Explorer visibility unchanged");
            File.AppendAllText(log,"OK"+Environment.NewLine);
        }
        finally { ReleaseIcons(); sampleIconList=0; DestroyWindow(list); }
    }
}

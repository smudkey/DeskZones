namespace DeskZones;

sealed partial class Desktop
{
    async Task LooseChecks()
    {
        string log=Path.Combine(paths.Home,"..","loose.txt");
        void Check(bool success,string label)
        {
            File.AppendAllText(log,(success?"PASS ":"FAIL ")+label+Environment.NewLine);
            if(!success) throw new IOException(label);
        }
        async Task Wait(Func<bool> done,string name)
        {
            for(int i=0;i<120 && !done();i++) await Task.Delay(50);
            Check(done(),name);
        }
        string Name(DependencyObject o)=>System.Windows.Automation.AutomationProperties.GetName(o);
        var real=IconLease.DesktopList();
        bool original=IconLease.VisibleStyle(real);
        sampleIconList=CreateWindowExW(0,"SysListView32","DeskZones sample",0x50000000,-300,-300,80,80,new WindowInteropHelper(this).Handle,0,0,0);
        Check(sampleIconList!=0 && sampleIconList!=real,"separate sample list");
        try
        {
            Embed();
            await Wait(()=>iconsActive,"embedded with recovery guard");
            Check(!prefs.AutoClassifyNew && Inbox().Count>0,"baseline preserved, new item classification off");
            var home = layout.Zones.Single(z=>z.Id=="inbox");
            var existingFile = Inbox().First();
            AddTabs(home,[paths.Desktop]);
            await Wait(()=>!loading && Members(home).Any(f=>f.Mapped && f.Key==existingFile.Key),"mapped desktop tab");
            var item = Members(home).Single(f=>f.Key==existingFile.Key);
            await DropMapped(home,item,new Point(95,180));
            Check(returned.TryGetValue(item.Key,out var icon) && shell!.At(icon.Host,icon.Bounds) &&
                desktop.Count(x=>x.Key==item.Key)==1 && File.Exists(item.Path),"desktop-mapped file returns to desktop without copying");
            UndoGroup();
            ShowTab(home,0);
            Check(Group(existingFile)=="inbox" && !returned.ContainsKey(item.Key),"undo of existing desktop placement");
            string PathFor(string name)=>Path.Combine(paths.Desktop,name);
            var file=PathFor("新建文本文档.txt");
            var folder=PathFor("新建文件夹");
            var link=PathFor("项目.url");
            string Key(string p)=>Entry.Identity(p);
            File.WriteAllText(file,"untouched");
            Directory.CreateDirectory(folder);
            File.WriteAllText(link,"[InternetShortcut]\nURL=about:blank");
            var batch=new[]{Key(file),Key(folder),Key(link)};
            await Wait(()=>!loading && batch.All(returned.ContainsKey),"new document, folder and shortcut stay loose without Explorer coordinates");
            Check(iconsActive && batch.All(k=>shell!.At(returned[k].Host,returned[k].Bounds)),"independent icon windows visible");
            Check(returned.Values.All(r=>layout.Zones.Where(z=>zones.ContainsKey(z.Id)).All(z=>PlacementRules.Clear(r.Bounds,Area(z)))),"new icons avoid zones");
            await Task.Delay(270);
            CaptureNative("loose-items");
            void DropIn(string zone,string[] keys)
            {
                draggedKeys=keys;
                try
                {
                    Check(RouteDrop(zones[zone],new DataObject(GroupDrag,"group"),DragDrop.PreviewDropEvent,DragDropEffects.Move)==DragDropEffects.Move
                        && keys.All(k=>!returned.ContainsKey(k) && layout.Items[k].Group==zone),"manual grouping to "+zone);
                }
                finally { draggedKeys=null; }
            }
            DropIn("inbox",[Key(file)]);
            DropIn("fav",[Key(file)]);
            var renamed=PathFor("项目说明.txt");
            File.Move(file,renamed);
            await Wait(()=>!loading && desktop.Any(e=>e.Path==renamed && Group(e)=="fav"),"rename retains manual placement");
            var pair=new[]{Key(renamed),Key(link)};
            DropIn("inbox",pair);
            var free=EntryPositions(W,H,layout.Zones.Select(Area).Concat(returned.Values.Select(i=>i.Bounds)).ToList(),1).Single();
            var at=new Point(free.X+42,free.Y+28);
            PlaceOnDesktop(pair,new Point(-10,at.Y));
            PlaceOnDesktop(pair,Area(layout.Zones.Single(z=>z.Id=="inbox")).TopLeft);
            Check(pair.All(k=>layout.Items[k].Group=="inbox"),"invalid release or occupied target does not ungroup items");
            PlaceOnDesktop(pair,at);
            Check(pair.All(returned.ContainsKey) && !returned[pair[0]].Bounds.IntersectsWith(returned[pair[1]].Bounds),"multi-item drop to desktop avoids overlap");
            Check(pair.Any(k=>returned[k].Bounds.Contains(at)),"drop point respected");
            UndoGroup();
            Check(pair.All(k=>layout.Items[k].Group=="inbox"),"undo desktop drop");
            PlaceOnDesktop(pair,at);
            var saved=store.Load<Layout>("layout")!;
            Check(pair.All(k=>saved.Items[k].DropAt!=null),"desktop coordinates persisted");
            _=Dispatcher.BeginInvoke(DesktopIconSettings);
            await Wait(()=>currentSettings?.Window.IsVisible==true,"open desktop icon settings");
            var sheet=currentSettings!.Window;
            await Task.Delay(200);
            Capture((FrameworkElement)sheet.Content,"new-item-settings");
            var toggle=Descendants<CheckBox>(sheet).Single(c=>Name(c)=="自动分类新文件");
            Check(toggle.IsChecked==false,"settings default off");
            toggle.IsChecked=true;
            Descendants<Button>(sheet).Single(b=>Name(b)=="应用到桌面").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(200);
            sheet.Close();
            Check(store.Load<Prefs>("prefs")!.AutoClassifyNew && pair.All(returned.ContainsKey) && returned.ContainsKey(Key(folder)),"opt-in saved without regrouping existing items");
            var next=PathFor("自动分组.txt");
            File.WriteAllText(next,"sample");
            await Wait(()=>!loading && Inbox().Any(e=>e.Path==next),"future document automatically grouped");
            Reconnect();
            await Wait(()=>iconsActive && pair.All(k=>returned.ContainsKey(k) && layout.Items[k]==saved.Items[k]),"manual placements survive refresh and reconnect");
            Check(File.ReadAllText(renamed)=="untouched" && File.Exists(link) && Directory.Exists(folder) && archive.History().Count==0,"no disk moves or archival");
            prefs.AutoClassifyNew=false;
            var offline=PathFor("离线新增.txt");
            var snapshot=store.Load<Layout>("layout")!;
            var existing=desktop.Where(e=>e.Source=="个人桌面").ToList();
            layout=snapshot;
            TrackDesktopItems([..existing,new Entry(offline,"个人桌面",false,DateTime.UtcNow)],0);
            Check(layout.Items[Key(offline)].NewItem && pair.All(k=>layout.Items[k]==saved.Items[k]),"persisted baseline distinguishes offline additions from existing items");
            StopNative();
            Check(real==IconLease.DesktopList() && original==IconLease.VisibleStyle(real),"Explorer unchanged");
            File.AppendAllText(log,"OK"+Environment.NewLine);
        }
        finally { ReleaseIcons(); DestroyWindow(sampleIconList); sampleIconList=0; }
    }
}

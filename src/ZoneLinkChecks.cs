namespace DeskZones;

sealed partial class Desktop
{
    async Task ZoneLinkChecks()
    {
        var root=Path.GetDirectoryName(paths.Desktop)!;
        var log=Path.Combine(root,"zone-links.txt");
        void Check(bool success,string label)
        {
            File.AppendAllText(log,(success?"PASS ":"FAIL ")+label+Environment.NewLine);
            if (!success) throw new IOException(label+" "+status.Text);
        }
        Check(demo && shot && Path.GetFileName(root).StartsWith("Sandbox-") && !Guard.Same(paths.Desktop,Paths.Local().Desktop),"only sandbox paths");
        var folder=Directory.CreateDirectory(Path.Combine(root,"素材库")).FullName;
        var photo=Path.Combine(folder,"山湖手记_04.jpg");
        WritePhoto(Wallpaper("lake",740),photo);
        var bytes=File.ReadAllBytes(photo);
        var text=Path.Combine(folder,"参考资料.txt");
        File.WriteAllText(text,"source");
        var directory=Directory.CreateDirectory(Path.Combine(folder,"图册")).FullName;
        var before=Directory.GetFileSystemEntries(paths.Desktop).ToHashSet();
        var a=new Zone {Name="工作",X=50,Y=65,Width=360,Height=204};
        var b=new Zone {Name="常用资料",X=442,Y=65,Width=360,Height=204};
        var source=new Zone {Name="素材库",Root=folder,X=50,Y=300,Width=360,Height=204};
        layout.Zones=[a,b,source];layout.ManualPosition=true;
        fullRefresh=true;
        await Reload(); Draw(); await Task.Delay(250);
        var file=Members(source).Single(f=>f.Path==photo);
        prefs.HoverHeaders=true;
        Fold(a);Fold(b);await Task.Delay(180);
        var (dragData,dragEffects)=DragPayload([file]);
        draggedKeys=[file.Key];mappedDrag=(source,file);
        try
        {
            RouteDrop(zones[a.Id],dragData,DragDrop.PreviewDragEnterEvent,dragEffects);
            await Task.Delay(160);
            RouteDrop(zones[a.Id],dragData,DragDrop.PreviewDragLeaveEvent,dragEffects);
            RouteDrop(zones[b.Id],dragData,DragDrop.PreviewDragEnterEvent,dragEffects);
            for(int i=0;i<20 && b.Closed;i++) await Task.Delay(55);
            await Task.Delay(200);
            Check(a.Closed && !b.Closed && Members(b).Count==0 && Members(source).Contains(file),
                "only last hovered zone opens; source and layout membership unchanged");
            Check(((DockPanel)zones[b.Id].Child).Children[0].Opacity==1,"hover-only title stays visible after expansion");
            Check(RouteDrop(zones[b.Id],dragData,DragDrop.PreviewDropEvent,dragEffects)!=DragDropEffects.None &&
                Members(b).Single().IsZoneLink && File.Exists(photo),"internal drop completes on newly opened zone");
        }
        finally {draggedKeys=null;mappedDrag=null;}
        UndoGroup();prefs.HoverHeaders=false;Fold(a);await Task.Delay(180);
        void Drag(FrameworkElement host,Zone origin,params Entry[] items)
        {
            draggedKeys=items.Select(e=>e.Key).ToArray();
            if (items[0].Mapped) mappedDrag=(origin,items[0]);
            var (data,allowed)=DragPayload(items);
            try
            {
                Check(RouteDrop(host,data,DragDrop.PreviewDragEnterEvent,allowed)!=DragDropEffects.None,
                    "hover accepts group target");
                Check(RouteDrop(host,data,DragDrop.PreviewDropEvent,allowed)!=DragDropEffects.None,
                    "group drop succeeds");
            }
            finally {draggedKeys=null;mappedDrag=null;}
        }
        Drag(zones[a.Id],source,file);
        Check(Members(a).Single().IsZoneLink && Members(source).Contains(file) && !desktop.Any(e=>e.Key==file.Key),
            "mapped file added directly to icon zone; no desktop copy");
        UndoGroup();
        Check(!Members(a).Any() && !layout.Items.ContainsKey(file.Key),"undo first reference clears placement");
        Drag(zones[a.Id],source,file);
        Drag(zones[source.Id],a,Members(a).Single());
        Check(!Members(a).Any() && Members(source).Single(f=>f.Key==file.Key).Mapped &&
            !store.Load<Layout>("layout")!.Items.ContainsKey(file.Key) &&
            Directory.GetFiles(folder,"*.jpg").SequenceEqual([photo]) && File.ReadAllBytes(photo).SequenceEqual(bytes),
            "return reference to original mapped zone without copying, persisted");
        UndoGroup();
        Check(Members(a).Single().IsZoneLink && File.Exists(photo),"undo return restores reference");
        var payload=new DataObject(DataFormats.FileDrop,new[]{photo,text,photo,directory});
        Check(RouteDrop(zones[a.Id],payload,DragDrop.PreviewDropEvent)==DragDropEffects.Link &&
            Members(a).Count==3 && Members(a).All(f=>f.IsZoneLink),"Explorer files and folder grouped once");
        var links=Members(a).Where(f=>!f.Folder).ToArray();
        Drag(zones[b.Id],a,links);
        Check(Members(a).Single().Path==directory && Members(b).Count==2,"multi-selection moves from zone A to B");
        UndoGroup();
        Check(Members(a).Count==3 && Members(b).Count==0,"undo restores both source and target");
        Drag(zones[b.Id],a,links);
        var (batchData,batchEffects)=DragPayload(links);
        draggedKeys=links.Select(f=>f.Key).ToArray();
        try
        {
            var pending=ReadDrop(source,batchData,batchEffects);
            Check(pending!=null && TargetLabel(source,pending).Contains("仅移除入口"),"return hover explains layout-only action");
            source.Sub=directory;
            Check(!AcceptDrop(source,pending!,null) && Members(b).Count==2,"changed destination preserves all references");
            source.Sub="";
            File.Move(text,text+".renamed");
            Check(!AcceptDrop(source,pending!,null) && Members(b).Count==2,"missing original cancels entire batch");
            File.Move(text+".renamed",text);
        }
        finally {draggedKeys=null;}
        Drag(zones[source.Id],b,links);
        Check(Members(b).Count==0 && Members(source).Count==3,"batch return after regrouping");
        UndoGroup();
        Check(Members(b).Count==2 && Members(a).Count==1,"undo restores entire batch");
        Drag(zones[a.Id],b,links);
        var ordinary=desktop.First(e=>e.Source=="个人桌面" && !e.Folder);
        Place([ordinary.Key],a,null);
        Drag(zones[b.Id],a,ordinary,links[0]);
        Check(Members(b).Count==2 && Members(b).Any(f=>f.IsZoneLink) && Group(ordinary)==b.Id,
            "mixed desktop icon and reference moved together");
        SaveNow();
        layout=store.Load<Layout>("layout")!;
        a=layout.Zones[0];b=layout.Zones[1];source=layout.Zones[2];
        Draw();await Task.Delay(200);
        Check(Members(b).Count==2 && Members(a).Count==2 && Candidates().Count(f=>f.Key==file.Key)==1 &&
            Group(Candidates().Single(f=>f.Key==file.Key))==b.Id,"persisted links restore and search without duplicates");
        var link=Members(b).Single(f=>f.IsZoneLink);
        var icon=Descendants<Border>(zones[a.Id]).First(t=>t.Tag is Action && t.DataContext is Entry {Folder:true});
        Check(ReadDrop(a,new DataObject(DataFormats.FileDrop,new[]{photo}),DragDropEffects.Copy,icon)?.Request?.Destination==directory,
            "folder icon still means disk transfer");
        DeleteIcon(link,b);
        Check(File.Exists(photo) && !layout.Items.ContainsKey(link.Key),"remove link leaves original intact");
        AddTabs(b,[folder]);await Task.Delay(240);
        var home=Descendants<Button>(zones[b.Id]).Single(t=>t.Tag is TabHit {Index:0});
        Drag(home,b,Members(b).Single(e=>e.Key==file.Key));
        Check(b.Page==0 && Members(b).Count(e=>e.Key==file.Key && e.IsZoneLink)==1,"mapped tab to same zone icon tab");
        zones[b.Id].UpdateLayout();
        var tab=Descendants<Button>(zones[b.Id]).Single(t=>t.Tag is TabHit {Index:1});
        Drag(tab,b,Members(b).Single(f=>f.IsZoneLink));
        Check(!layout.Items.ContainsKey(file.Key) && Members(source).Any(f=>f.Key==file.Key),"return via inactive folder tab");
        UndoGroup();
        Check(Directory.GetFileSystemEntries(paths.Desktop).ToHashSet().SetEquals(before) &&
            File.ReadAllBytes(photo).SequenceEqual(bytes) && File.ReadAllText(text)=="source" &&
            Directory.Exists(directory) && archive.History().Count==0,"original files, desktop and archive untouched");
        note.Visibility=Visibility.Hidden;await Task.Delay(220);
        Capture(content,"zone-links");
        var inside=Path.Combine(directory,"参考资料.txt");
        File.WriteAllText(inside,"nested");
        Check(RouteDrop(zones[b.Id],new DataObject(DataFormats.FileDrop,new[]{inside}),DragDrop.PreviewDropEvent)==DragDropEffects.Link,
            "group nested item with same name as another reference");
        await Task.Delay(180);
        var originalIcon=Descendants<Border>(zones[a.Id]).Single(t=>t.Tag is Action && t.DataContext is Entry e && e.Path==directory);
        Drag(originalIcon,b,Members(b).Single(f=>f.Path==inside));
        Check(!layout.Items.ContainsKey(Entry.Identity(inside)) && layout.Items.ContainsKey(Entry.Identity(text)) &&
            File.ReadAllText(inside)=="nested" && File.ReadAllText(text)=="source","return via folder icon uses exact parent, not name");
        _=Dispatcher.BeginInvoke(()=>RemoveZone(a));
        for(int i=0;i<80 && !Application.Current.Windows.OfType<Sheet>().Any(w=>w.IsVisible);i++) await Task.Delay(40);
        var dialog=Application.Current.Windows.OfType<Sheet>().Single(w=>w.IsVisible);
        Descendants<Button>(dialog).Single(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="删除分区")
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(240);
        Check(!layout.Zones.Contains(a) && !layout.Items.ContainsKey(Entry.Identity(text)) &&
            File.Exists(text) && Directory.Exists(directory),"deleting zone forgets links without moving originals");
        File.AppendAllText(log,"OK"+Environment.NewLine);
    }
}

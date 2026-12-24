namespace DeskZones;

sealed partial class Desktop
{
    // Test the same Shell drop-target COM contract used by File Explorer, without
    // opening a user's folder or driving their mouse. Only disposable local folders.
    [ComImport,Guid("000214E6-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface SampleFolder
    {
        void ParseDisplayName(); void EnumObjects(); void BindToObject(); void BindToStorage();
        void CompareIDs(); void CreateViewObject(); void GetAttributesOf();
        void GetUIObjectOf(IntPtr owner,uint count,ref IntPtr child,ref Guid iid,IntPtr reserved,[MarshalAs(UnmanagedType.Interface)] out SampleDropTarget target);
    }
    [ComImport,Guid("00000122-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface SampleDropTarget
    {
        void DragEnter(System.Runtime.InteropServices.ComTypes.IDataObject data,uint keys,ShellLayer.XY p,ref uint effects);
        void DragOver(uint keys,ShellLayer.XY p,ref uint effects);
        void DragLeave();
        void Drop(System.Runtime.InteropServices.ComTypes.IDataObject data,uint keys,ShellLayer.XY p,ref uint effects);
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=false)]
    static extern void SHParseDisplayName(string path,IntPtr context,out IntPtr pidl,uint attributes,IntPtr result);
    [DllImport("shell32.dll",PreserveSig=false)]
    static extern void SHBindToParent(IntPtr pidl,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out SampleFolder parent,out IntPtr child);

    async Task DestinationChecks()
    {
        var root=Path.GetDirectoryName(paths.Desktop)!;
        var log=Path.Combine(root,"destinations.txt");
        void Check(bool success,string label)
        {
            File.AppendAllText(log,(success?"PASS ":"FAIL ")+label+Environment.NewLine);
            if (!success) throw new IOException(label+" "+status.Text);
        }
        async Task Wait(Func<bool> done,string name)
        {
            for(int i=0;i<180 && !done();i++) await Task.Delay(45);
            Check(done(),name);
        }
        async Task Confirm(string path,string command,string? picture=null)
        {
            TransferDialog? Current()=>Application.Current.Windows.OfType<TransferDialog>().FirstOrDefault(w=>w.IsVisible);
            await Wait(()=>Current()!=null,"chooser opened");
            var d=Current()!;
            await Task.Delay(280);
            Check(Descendants<TextBlock>(d).Any(t=>Equals(t.ToolTip,path) && t.Text==FolderName(path)),"confirmed destination "+FolderName(path));
            if (picture!=null) Capture((FrameworkElement)d.Content,picture);
            Descendants<Button>(d).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)==command)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Wait(()=>!hold && !d.IsVisible,"completed "+command);
            await Task.Delay(200);
        }
        Check(demo && shot && Path.GetFileName(root).StartsWith("Sandbox-") && !Guard.Same(paths.Desktop,Paths.Local().Desktop),"only sandbox paths");
        string Folder(string name)=>Directory.CreateDirectory(Path.Combine(root,name)).FullName;
        var a=Folder("1.2");var b=Folder("1.3");var c=Folder("1.4");
        var child=Directory.CreateDirectory(Path.Combine(a,"子目录")).FullName;
        var src=Path.Combine(a,"山湖手记_04.jpg");
        WritePhoto(Wallpaper("lake",740),src);
        var bytes=File.ReadAllBytes(src);
        var group=new Zone {Root=a,Name="1.2",Width=390,Height=205};
        AppendFolders(group,[b,c]);
        AddZone(group);
        await Wait(()=>!loading && Members(group).Count==2,"three tabs indexed");
        var file=Members(group).Single(e=>e.Path==src);
        var (data,allowed)=DragPayload([file]);
        Check(data.GetDataPresent(GroupDrag,false) && data.GetData(DataFormats.FileDrop,false) is string[] pathsOut &&
            pathsOut.SequenceEqual([src]) && allowed.HasFlag(DragDropEffects.Copy|DragDropEffects.Move),"private marker plus real Explorer file paths");
        Button Tab(int index)=>Descendants<Button>(zones[group.Id]).Single(t=>t.Tag is TabHit h && h.Index==index);
        Border FolderIcon(Zone z,string path)=>Descendants<Border>(zones[z.Id]).Single(t=>t.Tag is Action && t.DataContext is Entry e && e.Path==path);
        async Task Drop(Zone z,FrameworkElement target,string destination,string? shotName=null)
        {
            draggedKeys=[file.Key];mappedDrag=(group,file);
            try
            {
                var plate=zones[z.Id];
                var pt=target.TranslatePoint(new Point(target.ActualWidth/2,target.ActualHeight/2),plate);
                var actual=DropElement(plate.InputHitTest(pt) as DependencyObject,plate);
                Check(actual==target && ReadDrop(z,data,allowed,actual)?.Request?.Destination==destination,"native hit test resolves "+FolderName(destination));
                RouteDrop(plate,data,DragDrop.PreviewDragEnterEvent,allowed);
                Check(RouteDrop(target,data,DragDrop.PreviewDragOverEvent,allowed)==DragDropEffects.Move &&
                    dropHint?.Contains(FolderName(destination))==true,"drag-over retargets inside same zone");
                if (shotName!=null)
                {
                    await Task.Delay(160);
                    Check(target is Button tab ? tab.BorderThickness.Left==2 && tab.Background==Brushes.Transparent :
                        target is Border tile && tile.BorderBrush==((FrostPlate)plate).CaptionInk && tile.Background==B("00000000"),
                        "hover outlines the specific tab or folder without filling it");
                    var rendered=new Border {Width=plate.ActualWidth,Height=plate.ActualHeight,Background=new VisualBrush(plate)};
                    rendered.Measure(plate.RenderSize); rendered.Arrange(new Rect(plate.RenderSize));
                    Capture(rendered,shotName);
                }
                Check(RouteDrop(target,data,DragDrop.PreviewDropEvent,allowed)==DragDropEffects.Move,"drop accepted");
            }
            finally {draggedKeys=null;mappedDrag=null;}
        }
        await Task.Delay(250);
        await Drop(group,Tab(1),b,"hover-tab");
        await Confirm(b,"复制到文件夹","to-tab");
        Check(group.Page==0 && File.ReadAllBytes(Path.Combine(b,file.Name)).SequenceEqual(bytes) && File.Exists(src),"inactive tab copy preserves visible source");
        await Drop(group,FolderIcon(group,child),child);
        await Confirm(child,"复制到文件夹");
        Check(File.Exists(Path.Combine(child,file.Name)),"folder tile wins over active mapping");
        var dirs=layout.Zones.Single(z=>z.Id=="dirs");
        if (dirs.Closed) Fold(dirs);
        await Task.Delay(200);
        var dir=Members(dirs).First(e=>e.Folder);
        await Drop(dirs,FolderIcon(dirs,dir.Path),dir.Path,"hover-folder");
        await Confirm(dir.Path,"复制到文件夹","to-icon");
        Check(File.ReadAllBytes(Path.Combine(dir.Path,file.Name)).SequenceEqual(bytes),"cross-zone desktop folder receives copy");
        await Drop(group,Tab(2),c);
        await Confirm(c,"移动到文件夹");
        Check(!File.Exists(src) && File.ReadAllBytes(Path.Combine(c,file.Name)).SequenceEqual(bytes),"move from 1.2 to 1.4");
        ShowTab(group,2);
        await Wait(()=>!loading && Members(group).Any(e=>e.Name==file.Name),"moved item available in destination");
        file=Members(group).Single(e=>e.Name==file.Name);
        (data,allowed)=DragPayload([file]);
        await Task.Delay(180);
        await Drop(group,Tab(0),a);
        await Confirm(a,"移动到文件夹");
        Check(!File.Exists(file.Path) && File.ReadAllBytes(src).SequenceEqual(bytes),"move back to 1.2 restores the original file");
        var explorer=Folder("Explorer");
        foreach (bool move in new[]{false,true})
        {
            string path=Path.Combine(c,move ? "move.txt":"copy.txt");
            File.WriteAllText(path,"Windows Shell");
            var sample=Entry.FromDisk(new FileInfo(path),"1.4",true)!;
            var payload=DragPayload([sample]);
            var ole=(System.Runtime.InteropServices.ComTypes.IDataObject)payload.Data;
            var iid=typeof(SampleFolder).GUID;
            SHParseDisplayName(explorer,0,out var pidl,0,0);
            SHBindToParent(pidl,ref iid,out var folder,out var leaf);
            try
            {
                var targetId=typeof(SampleDropTarget).GUID;
                folder.GetUIObjectOf(new WindowInteropHelper(this).Handle,1,ref leaf,ref targetId,0,out var target);
                try
                {
                    uint effect=(uint)payload.Allowed,keys=move ? 4u : 8u;
                    target.DragEnter(ole,keys|1,default,ref effect);
                    Check(effect==(move ? 2 : 1),"Shell accepts "+(move ? "Shift move":"Ctrl copy"));
                    effect=(uint)payload.Allowed;
                    target.Drop(ole,keys,default,ref effect);
                }
                finally {Marshal.ReleaseComObject(target);}
            }
            finally {Marshal.ReleaseComObject(folder); Marshal.FreeCoTaskMem(pidl);}
            string output=Path.Combine(explorer,sample.Name);
            await Wait(()=>File.Exists(output) && File.Exists(path)!=move,"Explorer folder transfer completed");
            Check(File.ReadAllText(output)=="Windows Shell","Explorer payload intact");
        }
        File.AppendAllText(log,"OK"+Environment.NewLine);
    }
}

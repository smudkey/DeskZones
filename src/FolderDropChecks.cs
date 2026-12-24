namespace DeskZones;

sealed partial class Desktop
{
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out ShellLayer.Bounds bounds);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(ShellLayer.XY p);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

    async Task FolderDropChecks()
    {
        var root=Path.GetDirectoryName(paths.Desktop)!;
        var log=Path.Combine(root,"folder-drop.txt");
        void Check(bool success,string label)
        {
            File.AppendAllText(log,(success?"PASS ":"FAIL ")+label+Environment.NewLine);
            if (!success) throw new IOException(label+" "+status.Text);
        }
        async Task Wait(Func<bool> done,string name)
        {
            for(int i=0;i<150 && !done();i++) await Task.Delay(45);
            Check(done(),name);
        }
        static string Name(DependencyObject o)=>System.Windows.Automation.AutomationProperties.GetName(o);
        async Task Confirm(string action,string? shotName=null,Action? change=null)
        {
            TransferDialog? Current()=>Application.Current.Windows.OfType<TransferDialog>().FirstOrDefault(w=>w.IsVisible);
            await Wait(()=>Current()!=null,"confirm real transfer before "+action);
            var dialog=Current()!;
            await Task.Delay(360);
            if (shotName!=null) Capture((FrameworkElement)dialog.Content,shotName);
            change?.Invoke();
            Descendants<Button>(dialog).Single(b=>Name(b)==action).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Wait(()=>!hold && !dialog.IsVisible,"transfer finished or cancelled");
            await Task.Delay(200);
        }
        Check(demo && shot && Path.GetFileName(root).StartsWith("Sandbox-") && !Guard.Same(paths.Desktop,Paths.Local().Desktop),"only sandbox paths");
        string Folder(string name)=>Directory.CreateDirectory(Path.Combine(root,name)).FullName;
        var a=Folder("项目资料");
        var b=Folder("设计参考");
        var sub=Directory.CreateDirectory(Path.Combine(b,"插图")).FullName;
        var origin=new Zone {Root=a,Name="项目资料",Width=330,Height=210};
        var target=new Zone {Root=b,Name="设计参考",Width=330,Height=210};
        var path=Path.Combine(a,"山湖手记_03.jpg");
        WritePhoto(Wallpaper("lake",740),path);
        var bytes=File.ReadAllBytes(path);
        AddZone(origin);AddZone(target);
        await Wait(()=>!loading && Members(origin).Count==1 && Members(target).Count==1,"two real mapped folders");
        var item=Members(origin).Single();
        var screen=Forms.Screen.PrimaryScreen!.WorkingArea;
        var focus=GetForegroundWindow();
        IntPtr handle;
        using (var preview=new DragPreview(this,item,1,origin))
        {
            handle=preview.Handle;
            var pos=new ShellLayer.XY { x=screen.X+100,y=screen.Y+120 };
            preview.Follow(L("放到桌面"));
            preview.Move(pos);
            await Task.Delay(350);
            bool located=GetWindowRect(handle,out var first);
            Check(handle!=0 && located && first.left>pos.x && first.top>pos.y &&
                first.right-first.left>170,$"native drag card follows a sample pointer ({first.left},{first.top}, width={first.right-first.left})");
            Check(Descendants<Border>(preview.Face).Any(x=>x.Background is ImageBrush),"JPEG thumbnail decoded");
            Capture(preview.Face,"drag-image");
            Check(GetWindowRect(handle,out var box) &&
                WindowFromPoint(new ShellLayer.XY { x=(box.left+box.right)/2,y=(box.top+box.bottom)/2 })!=handle &&
                GetForegroundWindow()==focus,"overlay takes neither hits nor foreground focus");
            pos=new ShellLayer.XY{x=screen.Right-4,y=screen.Bottom-4};
            preview.Move(pos);await Task.Delay(100);
            Check(GetWindowRect(handle,out var edge) && edge.right<pos.x && edge.bottom<pos.y,"card flips near work area edges");
        }
        Check(!ShellLayer.IsWindow(handle),"preview disposed before confirmation");
        var task=DropMapped(origin,item,new Point(150,160));
        await Confirm("复制到桌面","transfer-out");
        await task;
        var copy=Path.Combine(paths.Desktop,item.Name);
        await Wait(()=>!loading && desktop.Any(e=>e.Path==copy && Group(e)==OnDesktop),"mapped photo returned to desktop");
        var data=new DataObject(GroupDrag,"group");
        void Drop(Zone z,Entry file)
        {
            draggedKeys=[file.Key];
            try
            {
                var plate=zones[z.Id];
                Check(RouteDrop(plate,data,DragDrop.PreviewDragEnterEvent)==DragDropEffects.Move &&
                    Descendants<TextBlock>(plate).Any(t=>t.Text.Contains(FolderName(z.Folder)) && t.IsVisible),"folder hover accepts desktop item");
                Check(RouteDrop(plate,data,DragDrop.PreviewDropEvent)==DragDropEffects.Move,"private drag released on mapped zone");
            }
            finally {draggedKeys=null;}
        }
        var loose=desktop.Single(e=>e.Path==copy);
        Drop(target,loose);
        await Confirm("取消","transfer-in");
        Check(File.Exists(copy) && !File.Exists(Path.Combine(b,item.Name)),"cancel leaves disk unchanged");
        Drop(target,loose);
        await Confirm("移动到文件夹");
        await Wait(()=>!loading && desktop.All(e=>e.Path!=copy) && Members(target).Any(e=>e.Name==item.Name),"moving a loose desktop file refreshes both surfaces");
        Check(File.ReadAllBytes(Path.Combine(b,item.Name)).SequenceEqual(bytes) && File.Exists(path),"moved bytes unchanged; initial source retained");
        mappedDrag=(origin,item);
        try { Drop(target,item); }
        finally { mappedDrag=null; }
        await Confirm("复制到文件夹");
        Check(Directory.GetFiles(b,"*.jpg").Length==2,"folder to folder copy handles duplicate names");
        var extra=Folder("批次");
        string[] batch=["A.txt","B.txt"];
        var external=batch.Select(n=>Path.Combine(extra,n)).ToArray();
        foreach (var f in external) File.WriteAllText(f,"batch");
        AddTabs(origin,[b]);
        origin.CurrentSub=sub; Schedule(true);
        await Wait(()=>!loading && origin.Portal && catalog.ContainsKey(sub),"active folder tab shows subfolder");
        var payload=new DataObject(DataFormats.FileDrop,external);
        Check(RouteDrop(zones[origin.Id],payload,DragDrop.PreviewDropEvent)==DragDropEffects.Copy,"external FileDrop routed to active folder tab");
        await Confirm("复制到文件夹","transfer-many");
        Check(external.All(File.Exists) && batch.All(n=>File.ReadAllText(Path.Combine(sub,n))=="batch"),"batch copies into visible subfolder");
        Check(ReadDrop(target,new DataObject(DataFormats.FileDrop,new[]{Path.Combine(b,item.Name)}),DragDropEffects.Copy)==null &&
            ReadDrop(origin,new DataObject(DataFormats.FileDrop,new[]{b}),DragDropEffects.Copy)==null,"reject same directory and recursive destination");
        Check(RouteDrop(zones[origin.Id],payload,DragDrop.PreviewDropEvent)==DragDropEffects.Copy,"accept pending transfer");
        await Confirm("移动到文件夹",change:()=>origin.CurrentSub="");
        Check(external.All(File.Exists) && Directory.GetFiles(sub,"*.txt").Length==2,"changed target cancels pending move");
        File.AppendAllText(log,"OK"+Environment.NewLine);
    }
}

namespace DeskZones;

sealed partial class Desktop
{
    async Task MappedDropChecks()
    {
        var root=Path.GetDirectoryName(paths.Desktop)!;
        var log=Path.Combine(root,"mapped-drop.txt");
        void Check(bool success,string label)
        {
            File.AppendAllText(log,(success?"PASS ":"FAIL ")+label+Environment.NewLine);
            if (!success) throw new IOException(label+" "+status.Text);
        }
        async Task Wait(Func<bool> done,string name)
        {
            for(int i=0;i<120 && !done();i++) await Task.Delay(50);
            Check(done(),name);
        }
        Check(shot && demo && Path.GetFileName(root).StartsWith("Sandbox-") &&
            !Guard.Same(paths.Desktop,Paths.Local().Desktop),"only sandbox paths");
        var mapped=Directory.CreateDirectory(Path.Combine(root,"项目资料")).FullName;
        var source=Path.Combine(mapped,"会议纪要.txt");
        var destination=Path.Combine(paths.Desktop,Path.GetFileName(source));
        var sub=Directory.CreateDirectory(Path.Combine(mapped,"照片")).FullName;
        File.WriteAllText(Path.Combine(sub,"示例.txt"),"nested");
        File.WriteAllText(source,"mapped");
        prefs.AutoClassifyNew=true;
        var zone=new Zone {Root=mapped,Name="项目资料"};
        AddZone(zone);
        await Wait(()=>!loading && Members(zone).Count==2,"folder zone indexed");
        var file=Members(zone).Single(e=>e.Path==source);
        var drop=new Point(186,142);
        async Task Choose(Entry item,string choice,Action? change=null)
        {
            var task=Dispatcher.InvokeAsync(()=>DropMapped(zone,item,drop)).Task.Unwrap();
            TransferDialog? Find()=>Application.Current.Windows.OfType<TransferDialog>().FirstOrDefault(w=>w.IsVisible);
            await Wait(()=>Find()!=null,"desktop transfer chooser opens");
            var window=Find()!;
            await Task.Delay(170);
            var button=Descendants<Button>(window).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)==choice);
            if (choice=="取消") Capture((FrameworkElement)window.Content,"mapped-confirm");
            change?.Invoke();
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await task.WaitAsync(TimeSpan.FromSeconds(8));
            await Task.Delay(180);
        }
        await Choose(file,"取消");
        Check(!File.Exists(destination) && File.Exists(source),"cancel keeps source only");
        await Choose(file,"复制到桌面");
        await Wait(()=>!loading && desktop.Any(e=>e.Path==destination && Group(e)==OnDesktop),"manual copy overrides auto classification");
        Check(File.ReadAllText(destination)=="mapped" && File.Exists(source),"copy retains original");
        var key=Entry.Identity(destination);
        Check(store.Load<Layout>("layout")!.Items[key].DropAt==new YieldPoint(drop.X,drop.Y),"drop point persisted");
        File.WriteAllText(destination,"do not overwrite");
        await Choose(file,"移动到桌面");
        await Wait(()=>!loading && Members(zone).All(e=>e.Path!=source) && !File.Exists(source),"confirmed move refreshes mapping");
        Check(File.ReadAllText(destination)=="do not overwrite" && desktop.Any(e=>e.Path!=destination && e.Ext==".txt" &&
            Group(e)==OnDesktop && File.ReadAllText(e.Path)=="mapped"),"collision keeps both and tracks renamed result");
        await Choose(Members(zone).Single(e=>e.Folder),"复制到桌面");
        Check(File.Exists(Path.Combine(sub,"示例.txt")) && File.ReadAllText(Path.Combine(paths.Desktop,"照片","示例.txt"))=="nested" &&
            layout.Items.GetValueOrDefault(Entry.Identity(Path.Combine(paths.Desktop,"照片")))?.Group==OnDesktop,"folder copy and contents");
        var other=Directory.CreateDirectory(Path.Combine(root,"标签")).FullName;
        var temp=Path.Combine(other,"新资料.txt");
        File.WriteAllText(temp,"old");
        AddTabs(zone,[other]);
        await Wait(()=>zone.Page==1 && !loading && Members(zone).Any(e=>e.Path==temp),"additional mapping tab");
        Check(!CurrentMapping(zone,file),"stale tab rejected");
        await Choose(Members(zone).Single(),"移动到桌面",()=>File.AppendAllText(temp," new"));
        Check(File.ReadAllText(temp)=="old new" && !File.Exists(Path.Combine(paths.Desktop,Path.GetFileName(temp))),"changed source rejected after prompt");
        await Wait(()=>!loading && Members(zone).Single().Time==File.GetLastWriteTimeUtc(temp),"file refresh after change");
        await Choose(Members(zone).Single(),"移动到桌面");
        Check(!File.Exists(temp) && File.ReadAllText(Path.Combine(paths.Desktop,Path.GetFileName(temp)))=="old new","move from folder tab");
        File.AppendAllText(log,"OK"+Environment.NewLine);
    }
}

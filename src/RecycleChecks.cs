namespace DeskZones;

sealed partial class Desktop
{
    // Opt-in: use only the generated profile's temporary sample, never the real desktop.
    async Task RecycleChecks()
    {
        var log = Path.Combine(paths.Home, "..", "recycle.txt");
        void Check(bool success, string label)
        {
            File.AppendAllText(log, (success ? "PASS " : "FAIL ") + label + Environment.NewLine);
            if (!success) throw new IOException(label);
        }
        Check(shot && demo && Path.GetFileName(Path.GetDirectoryName(paths.Desktop)!)!.StartsWith("Sandbox-") &&
            !Guard.Same(paths.Desktop, Paths.Local().Desktop), "disposable desktop profile");
        var zone = layout.Zones.Single(z => z.Id == "inbox");
        var path = Path.Combine(paths.Desktop, "DeskZones-Test-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(path, "temporary recycle check");
        var sample = Entry.FromDisk(new FileInfo(path), "个人桌面", false)!;
        Check(RecyclableLocation(sample,zone) && !RecyclableLocation(sample with { Path=Environment.ProcessPath! }, zone), "scope protects executable and demo system locations");
        var first = Guard.RecycleStamp(sample);
        File.Move(path,path+".old");
        File.WriteAllText(path,"new sample at original path");
        var sink = new Recycle.Sink(() => Guard.RecycleStamp(sample) == first);
        Check(sink.PreDeleteItem(0x80,0) < 0 && new Recycle.Sink(() => true).PreDeleteItem(0,0) < 0, "reject replacement and non-recycling requests");
        var target = Entry.FromDisk(new FileInfo(path), "个人桌面", false)!;
        AppFileMenu(zones["inbox"],target,zone);
        await Task.Delay(250);
        FluentMenu.Latest!.TryGetTarget(out var menu);
        string Name(DependencyObject o) => System.Windows.Automation.AutomationProperties.GetName(o);
        Check(menu!.Items.OfType<MenuItem>().Any(i => Name(i) == "移到回收站…"), "delete action available on file");
        Capture(menu,"delete-menu");
        menu.IsOpen=false;
        async Task Respond(string label)
        {
            _ = Dispatcher.BeginInvoke(() => DeleteIcon(target, zone));
            Sheet? Find() => Application.Current.Windows.OfType<Sheet>().FirstOrDefault(d => d.IsVisible);
            for (int i=0;i<60 && Find()==null;i++) await Task.Delay(50);
            var prompt = Find();
            Check(prompt != null && Descendants<TextBlock>(prompt).Any(t => t.Text == path), "confirmation includes exact sample path");
            Descendants<Button>(prompt!).Single(b => Name(b) == label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            for (int i=0;i<130 && hold;i++) await Task.Delay(50);
        }
        await Respond("取消");
        Check(File.Exists(path) && !hold, "cancel leaves sample untouched");
        await Respond("移到回收站");
        Check(!File.Exists(path) && File.Exists(path+".old") && !hold && status.Text == L("已移到回收站，可在回收站中还原。"),
            "Windows confirms recycle of one disposable file; other file remains");
        File.AppendAllText(log, "OK" + Environment.NewLine);
    }
}

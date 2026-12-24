namespace DeskZones;

sealed partial class Desktop
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr CreateWindowExW(uint exStyle, string cls, string text, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr handle);

    async Task IconChecks()
    {
        string log = Path.Combine(paths.Home, "..", "icons.txt");
        void Check(bool success, string label)
        {
            File.AppendAllText(log, (success ? "PASS " : "FAIL ") + label + Environment.NewLine);
            if (!success) throw new IOException(label);
        }
        async Task Wait(Func<bool> done, string name)
        {
            for (int i = 0; i < 200 && !done(); i++) await Task.Delay(50);
            Check(done(), name);
        }
        static string Name(DependencyObject o) => System.Windows.Automation.AutomationProperties.GetName(o);
        static void Click(DependencyObject parent, string name) =>
            Descendants<Button>(parent).First(b => b.IsVisible && b.IsEnabled && Name(b) == name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task<Sheet> OpenSettings()
        {
            _ = Dispatcher.BeginInvoke(DesktopIconSettings);
            Sheet? Find() => Application.Current.Windows.OfType<Sheet>().FirstOrDefault(d => d.IsVisible);
            await Wait(() => Find() != null, "desktop icons settings opens");
            await Task.Delay(190);
            return Find()!;
        }

        // Real Windows list-view controls, entirely owned by this test. Never hide Explorer in a sandbox.
        var parent = new WindowInteropHelper(this).Handle;
        var list = CreateWindowExW(0, "SysListView32", "DeskZones sample", 0x50000000, -300, -300, 80, 80, parent, 0, 0, 0);
        var hidden = CreateWindowExW(0, "SysListView32", "DeskZones hidden", 0x40000000, -300, -300, 80, 80, parent, 0, 0, 0);
        var real = IconLease.DesktopList();
        bool original = IconLease.VisibleStyle(real);
        bool Layer(bool shown)=>shell is {Count:>0} && shell.Handles.All(h=>IconLease.VisibleStyle(h)==shown);
        try
        {
            Check(real != 0 && list != 0 && list != real && IconLease.VisibleStyle(list), "Explorer list found; separate sample visible");
            Check(hidden != 0 && !IconLease.VisibleStyle(hidden), "separate sample starts hidden");
            var lease = new IconLease();
            Check(lease.Hide(hidden) && lease.Release() && !IconLease.VisibleStyle(hidden), "pre-hidden list stays hidden");
            Check(lease.Hide(list) && !IconLease.VisibleStyle(list), "hide sample list");
            IconLease.Restore(list, Environment.ProcessId + 1);
            Check(!IconLease.VisibleStyle(list), "unrelated owner cannot restore another session");
            Check(IconLease.Restore(list, Environment.ProcessId) && IconLease.VisibleStyle(list) && !IconLease.Owned(list, Environment.ProcessId), "recovery restores only the owner's list");
            Check(lease.Hide(list) && lease.Hide(list) && lease.Release() && lease.Release() && IconLease.VisibleStyle(list), "repeated hide and release are idempotent");
            var before = Directory.EnumerateFileSystemEntries(paths.Desktop).Concat(Directory.EnumerateFileSystemEntries(paths.Shared)).ToArray();
            prefs.AutoClassifyNew = true; // exercise the opt-in grouping path for downloads and temporary files
            var transient = Path.Combine(paths.Desktop, "下载中.crdownload");
            File.WriteAllText(transient, "partial");
            var office = Path.Combine(paths.Desktop, "~$编辑中.docx");
            File.WriteAllText(office, "lock");
            var publicFile = Path.Combine(paths.Shared, "公共资料.txt"); File.WriteAllText(publicFile, "example");
            await Wait(() => !loading && desktop.Any(e => e.Path == publicFile && Group(e) == "public") && before.All(p => desktop.Any(e => e.Path == p)), "collect personal and shared items without moving files");
            Check(desktop.Any(e => e.Path == transient) && desktop.Any(e => e.Path == office) &&
                !archive.Suggest(desktop.Where(e => e.Path == office), prefs).Rows.Single().Valid, "visible temporary icons collected but not archived");
            Check(prefs.AutoCollect && prefs.KeepIcons.Count == 0, "default collect all, no exceptions");
            sampleIconList = list;
            Embed();
            Check(IconLease.VisibleStyle(list) && Layer(false),"native zones start hidden while protection connects");
            await Wait(() => iconsActive && !IconLease.VisibleStyle(list), "hide only after attaching and recovery handshake");
            Check(Layer(true),"zones shown after hiding Windows list");
            Check(RecoveryCore.SetWindowPos(list,0,0,0,0,0,RecoveryCore.Preserve|0x40),"simulate Explorer revealing its list");
            for(int i=0;i<30 && IconLease.VisibleStyle(list);i++) await Task.Delay(30);
            Check(Layer(true) && iconsActive && !IconLease.VisibleStyle(list),"Explorer refresh returns to a single layer without waiting for periodic sync");
            ReleaseIcons();
            Check(IconLease.VisibleStyle(list) && Layer(false),"release hides actual native windows");
            // Simulate the interval between Explorer destroying and recreating its list.
            sampleIconList=new IntPtr(-1);
            NativeDrawingFinished();
            Check(!iconsActive && iconFailed && Layer(false) && IconLease.VisibleStyle(list),"failed takeover never leaves zones above originals");
            sampleIconList=list;
            RefreshIconOwnership();
            Check(iconsActive && !iconFailed && Layer(true) && !IconLease.VisibleStyle(list),"automatic retry after transient failure");
            Check(shell!.Valid && recovery.Ready && systemEntries.Count == 0, "guard ready and no exceptions");
            var home = layout.Zones.Single(z => z.Id == "fav");
            string[] shortcuts() => drawn["fav"].Entries.Where(e => e.Shortcut != null).Select(e => e.Shortcut!.Id).ToArray();
            Check(shortcuts().SequenceEqual(SystemEntry.DefaultGroup) && drawn["fav"].Entries.Take(3).All(e => e.Shortcut != null),
                "default three Shell icons precede ordinary favorites");
            var previous = JsonSerializer.Deserialize<Prefs>("""{"KeepIcons":["computer"]}""")!;
            Check(SystemEntry.All.Where(s => s.InGroup(previous)).Select(s => s.Id).SequenceEqual(["bin", "documents"]), "old profile preserves standalone location without duplicates");
            Check(!desktop.Any(e => e.Shortcut != null) && Members(home).All(e => e.Shortcut == null), "virtual icons never enter file catalogs");
            ChooseAll(home);
            Check(selection.SetEquals(Members(home).Select(e => e.Key)), "file selection excludes system items");
            ClearSelection();
            home.Tabs.Add(new("示例资料", paths.Shared));
            ShowTab(home, 1);
            Check(shortcuts().Length == 0, "mapped page contains no Shell placeholders");
            ShowTab(home, 0); await Task.Delay(300);
            Check(shortcuts().Length == 3 && Descendants<Border>(zones["fav"]).Count(b => b.DataContext is Entry { Shortcut: not null } && b.Focusable) == 3, "all three shortcuts rendered after switching home");
            var labels = Descendants<TextBlock>(zones["fav"]).Select(t => t.Text).ToHashSet();
            Check(new[] { "此电脑", "回收站", "我的文档" }.All(labels.Contains), "display localized titles instead of Shell parsing names");
            CaptureNative("system-icons");
            var bin = drawn["fav"].Entries.Single(e => e.Shortcut?.Id == "bin");
            CheckSystemClick(Descendants<Border>(zones["fav"]).First(b=>b.Focusable && b.DataContext is Entry entry && entry.Key==bin.Key),Check,"grouped Recycle Bin");
            _ = Dispatcher.BeginInvoke(() => RemoveSystemIcon(bin.Shortcut!));
            await Wait(() => Application.Current.Windows.OfType<Sheet>().Any(d => d.IsVisible), "system confirmation displayed");
            Click(Application.Current.Windows.OfType<Sheet>().Single(d => d.IsVisible), "移除图标");
            await Task.Delay(160);
            Check(shortcuts().SequenceEqual(["computer","documents"]) && !store.Load<Prefs>("prefs")!.GroupIcons.Contains("bin"), "removing a system shortcut persists");
            var settings = await OpenSettings();
            Descendants<Expander>(settings).Single().IsExpanded = true; await Task.Delay(150);
            var toggles = Descendants<ComboBox>(settings).Where(b => b.Tag is string).ToArray();
            Check(toggles.Length == 7 && toggles.Count(b => b.SelectedIndex == 0) == 2, "seven destinations and two remaining in group");
            async Task Batch(string name)
            {
                Click(settings, "批量设置"); await Task.Delay(120);
                if (FluentMenu.Latest == null || !FluentMenu.Latest.TryGetTarget(out var batch)) throw new IOException("Missing batch menu");
                var item = batch.Items.OfType<MenuItem>().Single(m => Name(m) == name);
                batch.IsOpen = false;
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            }
            await Batch("全部收纳"); Check(toggles.All(b => b.SelectedIndex == 0), "group all");
            await Batch("全部隐藏"); Check(toggles.All(b => b.SelectedIndex == 2), "hide all");
            await Batch("恢复默认"); Check(toggles.Count(b => b.SelectedIndex == 0) == 3, "restore default group");
            await Task.Delay(180); Capture((FrameworkElement)settings.Content, "icon-settings");
            foreach (var b in toggles.Where(b => b.Tag is "computer" or "bin" or "documents")) b.SelectedIndex = 1;
            Click(settings, "应用到桌面"); await Task.Delay(300);
            settings.Close(); await Task.Delay(120);
            Check(store.Load<Prefs>("prefs")!.KeepIcons.SetEquals(["computer", "bin", "documents"]), "exceptions persist in profile");
            Check(shortcuts().Length == 0 && systemEntries.Count == 3 && systemEntries.All(p => shell!.At(p.Key, p.Value.Bounds)), "selected icons attached to native desktop");
            Check(systemEntries.Values.All(entry => layout.Zones.Where(z => zones.ContainsKey(z.Id)).All(z => !entry.Bounds.IntersectsWith(Area(z)))), "shortcut cells avoid all zones");
            CaptureNative("kept-icons");
            CheckSystemClick(systemEntries[bin.Shortcut!.Key].Face,Check,"standalone Recycle Bin");
            var safety = await OpenSettings();
            await Task.Delay(150);
            Capture((FrameworkElement)safety.Content,"embedded-settings");
            Click(safety, "临时显示原图标");
            await Task.Delay(1100);
            Check(safety.IsVisible && IconLease.VisibleStyle(list) && !iconsActive &&
                Descendants<TextBlock>(safety).Any(t=>t.Text=="已暂停收纳"), "settings reflect pause without closing");
            Draw(); RefreshIconOwnership();
            Check(Layer(false) && IconLease.VisibleStyle(list) && !iconsActive,"paused redraw and periodic check cannot reshow zones");
            Click(safety, "继续自动收纳");
            await Task.Delay(1100);
            Check(safety.IsVisible && !IconLease.VisibleStyle(list) && iconsActive &&
                Descendants<TextBlock>(safety).Any(t=>t.Text=="正在收纳"), "resume in place updates actual status");
            Check(Layer(true),"resume restores native zone and kept icon windows");
            safety.Close(); await Task.Delay(180);
            Check(RecoveryCore.Rescue(()=>list)==RecoveryCore.Result.Restored,"external rescue restores icons");
            NativeDrawingFinished();
            Check(originalsPaused && !iconsActive && systemEntries.Count==0 && IconLease.VisibleStyle(list) && Layer(false),"refresh after recovery leaves only original icons");
            ToggleOriginals();
            Check(!originalsPaused && iconsActive && !IconLease.VisibleStyle(list),"explicit resume re-arms protection");
            ToggleOriginals();
            Check(IconLease.VisibleStyle(list) && systemEntries.Count == 0 && !iconsActive, "temporary show removes replacement entries");
            ToggleOriginals();
            Check(!IconLease.VisibleStyle(list) && systemEntries.Count == 3, "resume automatic grouping");
            Reconnect(); await Task.Delay(200);
            Check(iconsActive && !IconLease.VisibleStyle(list) && systemEntries.Count == 3, "reconnect reapplies selection");
            errors[paths.Desktop] = "unavailable"; NativeDrawingFinished();
            Check(IconLease.VisibleStyle(list) && !iconsActive && Layer(false), "read failure restores only original icons");
            errors.Remove(paths.Desktop); NativeDrawingFinished();
            Reveal();
            Check(IconLease.VisibleStyle(list) && !Embedded, "return to panel restores original visibility");
            sampleIconList = hidden; Embed(); await Task.Delay(120); Reveal();
            Check(!IconLease.VisibleStyle(hidden), "exit preserves originally hidden list");
            sampleIconList = list; Embed(); await Task.Delay(120);
            var off = await OpenSettings();
            Descendants<CheckBox>(off).Single(b => Name(b) == "自动收纳").IsChecked = false;
            Click(off, "应用到桌面");
            Check(!prefs.AutoCollect && IconLease.VisibleStyle(list) && systemEntries.Count == 0 && Layer(false), "disabling feature restores only Windows icons");
            off.Close(); await Task.Delay(100);
            prefs.AutoCollect = true; NativeDrawingFinished();
            Check(!IconLease.VisibleStyle(list), "re-enabled before shutdown");
            StopNative();
            Check(IconLease.VisibleStyle(list) && !IconLease.Owned(list, Environment.ProcessId), "shutdown releases visibility and ownership");
            Check(before.Append(publicFile).All(f => File.Exists(f) || Directory.Exists(f)), "all sample paths preserved");
            Check(real == IconLease.DesktopList() && IconLease.VisibleStyle(real) == original, "personal Explorer visibility unchanged throughout test");
            File.AppendAllText(log, "OK" + Environment.NewLine);
        }
        finally
        {
            ReleaseIcons(); sampleIconList = 0;
            if (list != 0) DestroyWindow(list);
            if (hidden != 0) DestroyWindow(hidden);
        }
    }
}

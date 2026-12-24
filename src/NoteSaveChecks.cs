namespace DeskZones;

sealed partial class Desktop
{
    // Detect a show/hide pair even if it finishes before the save callback returns.
    sealed class SampleVisibility : Forms.NativeWindow
    {
        internal bool Shown;
        protected override void WndProc(ref Forms.Message m)
        {
            if (m.Msg == 0x0047 && IconLease.VisibleStyle(m.HWnd)) Shown = true; // WM_WINDOWPOSCHANGED
            base.WndProc(ref m);
        }
    }

    async Task NoteSaveChecks()
    {
        if (!demo || !shot) throw new IOException("Sandbox only");
        var log = Path.Combine(paths.Home, "..", "note-save.txt");
        void Check(bool success, string label)
        {
            File.AppendAllText(log, (success ? "PASS " : "FAIL ") + label + Environment.NewLine);
            if (!success) throw new IOException(label);
        }
        static string Name(DependencyObject o) => System.Windows.Automation.AutomationProperties.GetName(o);
        var real = IconLease.DesktopList();
        bool original = IconLease.VisibleStyle(real);
        var sample = CreateWindowExW(0, "SysListView32", "DeskZones notes sample", 0x50000000,
            -300,-300,80,80,new WindowInteropHelper(this).Handle,0,0,0);
        Check(sample != 0 && sample != real && IconLease.VisibleStyle(sample), "separate visible sample");
        try
        {
            sampleIconList = sample;
            ShowJournal();
            Embed();
            for (int i=0; i<160 && !iconsActive; i++) await Task.Delay(50);
            var zone = JournalZone!;
            if (zone.Closed) Fold(zone);
            bool Stable() => iconsActive && recovery.Ready && !IconLease.VisibleStyle(sample) &&
                IconLease.Owned(sample, Environment.ProcessId) && shell!.Handles.All(IconLease.VisibleStyle);
            Check(Stable() && !zone.Closed, "journal open with protected desktop");
            async Task SaveText(string text, Memo? edit=null, bool unavailable=false, bool paused=false)
            {
                _ = Dispatcher.BeginInvoke(() => EditMemo(true,edit));
                Sheet? Dialog() => Application.Current.Windows.OfType<Sheet>().LastOrDefault(w=>w.IsVisible);
                for (int i=0; i<80 && Dialog()==null; i++) await Task.Delay(40);
                var dialog=Dialog() ?? throw new IOException("Editor missing");
                var box=Descendants<TextBox>(dialog).Single(b=>Name(b)=="记录内容");
                if (edit!=null) Check(box.Text==edit.Text,"editor reopens full text");
                box.Text=text;
                await Task.Delay(170);
                var button=Descendants<Button>(dialog).Single(b=>Name(b)=="保存");
                var other=zones["fav"];
                var journalHost=zones[zone.Id];
                var monitor=new SampleVisibility();
                monitor.AssignHandle(sample);
                // Simulate a transient Explorer lookup failure only during the synchronous save.
                try
                {
                    if (unavailable) sampleIconList=new IntPtr(-1);
                    try { button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
                    finally { sampleIconList=sample; }
                    await Task.Delay(240);
                    Check(!dialog.IsVisible,"save closes editor");
                    if (paused) Check(!iconsActive && originalsPaused && IconLease.VisibleStyle(sample),
                        "saving during manual pause keeps original icons");
                    else Check(Stable() && !monitor.Shown,"no transient or lasting reveal of Windows icons");
                }
                finally { monitor.ReleaseHandle(); }
                Check(new JournalStore(store).Items.Any(m=>m.Text==text && (edit==null || edit.Id==m.Id)),
                    "complete text survives database reopen");
                Check(zones["fav"]==other && zones[zone.Id]==journalHost,"journal host and other zones stay in place");
            }
            await SaveText(new string('长',159)+"🌿"+new string('长',7839));
            Check(zone.NotesPage,"new note selects notes page");
            var first=journal.Items.Single();
            bool Label(string value) => Descendants<TextBlock>(zones[zone.Id]).Any(t=>t.Text==value);
            Check(Label(new string('长',159)+"…"),"single line preview respects emoji boundary");
            await SaveText("首行\r\n"+new string('文',7996),first, true);
            Check(Label("首行") && Label(new string('文',160)+"…"),"multiline preview shows title and bounded detail");
            Fold(zone);
            Check(zone.Closed,"journal folded before quick capture");
            await SaveText(new string('记',8000));
            Check(zone.Closed,"quick capture preserves folded desktop layout");
            Fold(zone);
            await Task.Delay(180);
            Check(Label(new string('记',160)+"…"),"unfolding shows the saved note");
            ToggleOriginals();
            await Task.Delay(180);
            await SaveText("暂停时保存", paused:true);
            ToggleOriginals();
            await Task.Delay(220);
            Check(Stable() && Label("暂停时保存"),"manual resume shows the saved text");
            Check(IconLease.VisibleStyle(real)==original,"personal Explorer visibility unchanged");
            File.AppendAllText(log,"OK"+Environment.NewLine);
        }
        finally { ReleaseIcons(); sampleIconList=0; DestroyWindow(sample); }
    }
}

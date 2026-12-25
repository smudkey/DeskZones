using System.Windows.Shell;
namespace DeskZones;

sealed partial class Desktop : Window
{
    readonly Paths paths; readonly Store store; readonly Archive archive; readonly Prefs prefs;
    readonly bool demo, shot;
    Layout layout = null!;
    readonly Canvas board = new() { Background = Brushes.Transparent, ClipToBounds = true };
    readonly TextBlock status = T("", 13, "F0FAFF");
    readonly Border note;
    readonly Button undoLink;
    readonly DispatcherTimer toast = new() { Interval = TimeSpan.FromSeconds(4) }, saveTimer = new() { Interval = TimeSpan.FromMilliseconds(440) }, refresh = new() { Interval = TimeSpan.FromMilliseconds(500) };
    readonly List<FileSystemWatcher> watchers = [];
    readonly HashSet<string> changedFolders = new(StringComparer.OrdinalIgnoreCase);
    bool fullRefresh = true;
    readonly Forms.NotifyIcon tray = new();
    readonly Dictionary<string, List<Entry>> catalog = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> errors = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, Border> zones = [];
    readonly HashSet<string> selection = [];
    List<Entry> desktop = [];
    bool trayTipShown, movingZone;
    bool exiting, ready, loading, dirty, hold, writeBlocked;
    DateTime refreshStart;
    int zIndex;
    double W => shell?.Width ?? (floating ? surface.Width : board.ActualWidth);
    double H => shell?.Height ?? (floating ? surface.Height : board.ActualHeight);

    readonly Grid content = new();
    public Desktop(Paths p, bool demo, bool shot, bool repaired=false, bool atLogin=false)
    {
        if (atLogin) ShowActivated=false;
        originalsPaused=repaired;
        iconHeartbeat.Tick+=(_,_)=>CheckIconHealth();
        iconLease.Revealed=()=>Dispatcher.InvokeAsync(()=>{
            if (exiting || !iconsActive || shell==null) return;
            try { NativeDrawingFinished(); }
            catch (Exception ex) { NativeFailure(ex); }
        },DispatcherPriority.Input);
        paths = p; this.demo = demo; this.shot = shot;
        store = new(p.Home); archive = new(store, paths);
        journal = new JournalStore(store);
        prefs = store.Load<Prefs>("prefs") ?? new Prefs();
        DeskZones.Motion.Allowed = prefs.Animations;
        DeskZones.Language.Set(prefs.Language);
        prefs.InitializeThemes();
        Palette.Apply(Palette.Resolve(prefs.Theme, prefs.DarkZones)); UseLayoutRounding = true;
        if (demo) Samples();
        layout = store.Load<Layout>("layout")!;
        Title = L("DeskZones") + (demo ? L("   •   演示空间") : ""); FontFamily = new("Segoe UI, Microsoft YaHei UI"); FontSize = 14;
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/DeskZones.ico"));
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.CanResize;
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new(6), CornerRadius = new(12), GlassFrameThickness = new(0) });
        SourceInitialized+=(_,_)=>WindowDesign.Finish(this);
        var area = SystemParameters.WorkArea; Width = shot ? 1350 : Math.Min(1440, area.Width * .91); Height = shot ? 860 : Math.Min(940, area.Height * .90);
        MinWidth = Math.Min(780, area.Width); MinHeight = Math.Min(570, area.Height);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        LoadBackground();
        var body = frame;
        TitleBar(body);
        board.Margin = new Thickness(10, 9, 10, 9);
        body.Children.Add(board); content.Children.Add(body); Content = content;
        undoLink = Btn(L("撤销分组"), UndoGroup, "", "24FFFFFF", "FFFFFF", 10);
        undoLink.Visibility = Visibility.Collapsed; undoLink.Margin = new(12, 0, 0, 0);
        note = Card(Row(status, undoLink), "ED19394D", 10, 10); note.HorizontalAlignment = HorizontalAlignment.Center; note.VerticalAlignment = VerticalAlignment.Bottom; note.Margin = new(12, 0, 12, 90); note.Visibility = Visibility.Hidden; content.Children.Add(note);
        toast.Tick += (_, _) => { toast.Stop(); note.Visibility = Visibility.Hidden; };
        refresh.Tick += (_, _) => { refresh.Stop(); refreshStart = default; _ = Reload(); };
        saveTimer.Tick += (_, _) => { if (!movingZone) SaveNow(); };
        board.SizeChanged += (_, _) => { if (ready) { Fit(); Draw(); Save(); } };
        board.MouseLeftButtonDown += Blank; board.MouseRightButtonUp += (_, e) => { if (e.OriginalSource == board) PopulateMenu(board, m => m.Items.Add(AddZoneMenu()), (L("主题与背景"), Appearance), (LockText, ToggleLocks), (L("隐藏或显示分区"), Toggle), (L("布局管理"), Restore)); };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.N && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) QuickNote();
            else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control) UndoGroup();
            else if (e.Key == Key.F5) Schedule(true);
            else if (e.Key == Key.L && Keyboard.Modifiers == ModifierKeys.Control) Restore();
            else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) Search();
            else if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control) NewZone();
            else if (e.Key == Key.Escape) { if (layout.Hidden) Toggle(); else ClearSelection(); }
            else return; e.Handled = true;
        };
        Loaded += async (_, _) =>
        {
            try
            {
                if (layout == null) layout = Layout.Create(W, H);
                else if (layout.ManualPosition && layout.Zones.Count == 6 && layout.Zones.TrueForAll(z => z.Builtin && !z.Locked)
                  && layout.Zones.Where(z => z.Id is "fav" or "apps" or "inbox").All(z => Math.Abs(z.X - 18) < 1)
                  && layout.Zones.Where(z => z.Id is "dirs" or "tools" or "public").All(z => Math.Abs(layout.W - z.X - z.Width - 18) < 1)
                  && layout.Zones.Any(z => z.Id == "fav" && Math.Abs(z.Y - 12) < 1))
                {
                    store.Snapshot(layout); layout.ManualPosition = false;
                }
                SetupHost(); Tray(); StartQuickKeys(); StartDateRefresh(); Microsoft.Win32.SystemEvents.UserPreferenceChanged += WallpaperChanged; Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplayChanged;
                if (atLogin) Hide();
                Fit(); ready = true;
                await Task.Run(archive.Recover); await Reload();
                if (atLogin)
                {
                    // Explorer may still be creating its desktop when Windows signs in.
                    for (int i=0; i<20 && !exiting && !IsVisible && prefs.AutoCollect && ShellLayer.FindDesktop()==0; i++)
                        await Task.Delay(500);
                    if (exiting) return;
                    if (!IsVisible && !floating && prefs.AutoCollect) Embed();
                }
#if DESKZONES_CHECKS
                if (shot) { await RunCheck(); ExitApp(); return; }
#endif
                bool firstLaunch=!prefs.Started;
                if (firstLaunch) { prefs.Started=true; Save(); }
                if (!atLogin && (!demo && prefs.AutoCollect || prefs.StartOnDesktop || Environment.GetCommandLineArgs().Contains("--desktop"))) Embed();
                ShellMenuHost.Warm();
                if(repaired) Flash(L("发现上次未释放的图标，本次暂停自动收纳。请检查桌面。"));
                else if (firstLaunch) Flash(Embedded ? L("已嵌入桌面。托盘菜单可设置保留图标或退出还原。") : L("分区不会移动文件。点击「嵌入桌面」放到 Windows 桌面，双击托盘图标可收回。"));
            }
            catch (Exception e) { if (shot) { File.WriteAllText(Path.Combine(paths.Home, "..", "error.txt"), e.ToString()); Environment.ExitCode = 1; } else MessageBox.Show(e.Message, L("启动失败")); ExitApp(); }
        };
        Closing += (_, e) => { if (!exiting && tray.Visible)
            {
                e.Cancel = true; Hide();
                if (!trayTipShown && !shot)
                {
                    trayTipShown = true;
                    tray.ShowBalloonTip(3000, L("DeskZones 仍在托盘运行"), L("双击托盘图标打开面板，右键可退出 DeskZones。"), Forms.ToolTipIcon.Info);
                }
                return;
            } exiting = true; activeMenu?.Cancel(); ShellMenuHost.Shutdown(); ReleaseIcons(); StopQuickKeys(); dateRefresh.Stop(); Collect(); SaveNow(); StopNative(); foreach (var w in watchers) w.Dispose(); tray.Dispose(); Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplayChanged; Microsoft.Win32.SystemEvents.PowerModeChanged -= PowerChanged; displayDelay.Stop(); Microsoft.Win32.SystemEvents.UserPreferenceChanged -= WallpaperChanged; };
    }
    void Welcome()
    {
        var d = new Sheet(this, L("选择使用方式"), 565, 390);
        d.Body.Children.Add(Col(Hint(L("嵌入桌面后，分区直接显示在 Windows 壁纸上。点击标题栏拖动调整位置，文件仍留在原处。")),
            Hint(L("在桌面图标设置中选择保留的系统入口，双击托盘图标可返回面板。")),
            Hint(L("随时可以在面板里新建分区、映射目录或确认文件归档。"))));
        d.Actions.Children.Clear();
        bool embed = false;
        d.Actions.Children.Add(Btn(L("先用面板"), d.Close));
        d.Actions.Children.Add(MainBtn(L("嵌入桌面"), () => { embed = true; d.Close(); }));
        d.ShowDialog(); if (embed) Embed();
    }
    void Tray()
    {
        tray.Text = L("DeskZones"); tray.Icon = new System.Drawing.Icon(Application.GetResourceStream(new Uri("pack://application:,,,/DeskZones.ico")).Stream);
        tray.MouseUp += (_, e) =>
        {
            if (e.Button != Forms.MouseButtons.Right || !IsEnabled || exiting) return;
            Dispatcher.InvokeAsync(TrayMenu);
        };
        tray.DoubleClick += (_, _) => Dispatcher.InvokeAsync(Reveal); tray.Visible = true;
    }
    void TrayMenu()
    {
        if (currentSettings != null) { currentSettings.Window.Activate(); return; }
        bool active = Embedded || floating;
        PopulateMenu(this, m =>
        {
            void Command(string label, Action run)
            {
                var item = new MenuItem { Header = label, Padding = Pad(8,6) };
                item.Click += (_,_)=>Try(run);
                m.Items.Add(item);
            }
            Command(F("桌面图标 · {0}", CollectionState), DesktopIconSettings);
            if (Embedded && prefs.AutoCollect && HasIconSurface && !startingRecovery)
                Command(ToggleIconLabel, ToggleOriginals);
            if (restoreFailed) Command(L("重试恢复原图标"), () => { originalsPaused = true; Draw(true); });
            m.Items.Add(new Separator());
            Command(active || !IsVisible || WindowState == WindowState.Minimized ? L("打开面板 / 收回分区") : L("显示收纳面板"), Reveal);
            if (!Embedded) Command(L("嵌入 Windows 桌面"), Embed);
            if (waitingZones.Count > 0) Command(L("显示其他分区"), PickWaitingZone);
            m.Items.Add(AddZoneMenu());
            Command(L("搜索"), Search);
            Command(L("快速记事"), QuickNote);
            Command(L("待办与速记"), ShowJournal);
            var more = new MenuItem { Header = L("更多操作") };
            void Extra(string label, Action run)
            {
                var item = new MenuItem { Header = label, Padding = Pad(8,6) };
                item.Click += (_,_)=>Try(run);
                more.Items.Add(item);
            }
            Extra(L("记录库"), () => MemoLibrary());
            Extra(L("找回所有分区"), () => { Reveal(); VerifySurface(); layout.Hidden = false; Fit(); Draw(); Save(); });
            Extra(LockText,ToggleLocks);
            Extra(L("主题与背景"),Appearance);
            Extra(L("布局管理"), () => { if (!Embedded) Reveal(); Restore(); });
            Extra(L("归档记录"), () => { Reveal(); History(); });
            m.Items.Add(more);
            Command(L("设置"), Settings);
        }, (L("退出 DeskZones"), ExitApp));
    }
    public void Reveal() { if (!IsEnabled) return; if (Embedded) ReturnFromDesktop(); Collect(); Show(); if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); }
    void Maximize() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void ExitApp() { exiting = true; Close(); }
    void Flash(string msg, bool canUndo = false)
    {
        undoLink.Visibility = canUndo ? Visibility.Visible : Visibility.Collapsed;
        if (Embedded && !shot) { tray.ShowBalloonTip(2200, L("DeskZones"), msg, Forms.ToolTipIcon.Info); return; }
        status.Text = msg; note.Visibility = Visibility.Visible; toast.Stop(); toast.Start();
    }
    void Toggle() { layout.Hidden = !layout.Hidden; selection.Clear(); Draw(); Save(); if (layout.Hidden) Flash(L("双击空白处重新显示分区")); }
    void Save() { if (previewOnly) return; saveTimer.Stop(); saveTimer.Start(); }
    int settingsCommits;
    void SaveNow()
    {
        saveTimer.Stop();
        if (!ready || writeBlocked) return;
        try
        {
            SaveDesktopGeometry();
            var saved = layout;
            if (Embedded)
            {
                saved = JsonSerializer.Deserialize<Layout>(JsonSerializer.Serialize(layout))!;
                saved.W = board.ActualWidth; saved.H = board.ActualHeight;
                foreach (var z in saved.Zones) if (panelLayout.TryGetValue(z.Id, out var pos)) pos.Apply(z);
            }
            store.Save("layout", saved); store.Save("prefs", prefs); settingsCommits++;
        }
        catch { writeBlocked = true; Flash(L("本地记录无法写入，归档已暂停")); }
    }
    void Snap() { if (!writeBlocked) Try(() => store.Snapshot(PanelCopy())); }
    void ScalePosition(Zone z, double width, double height)
    {
        // Scale the available travel, not the entire screen, so flush edges remain flush.
        double Scale(double coordinate, double before, double after, double extent)
            => before == after || before <= extent ? coordinate : coordinate * (Math.Max(0, after - extent) / (before - extent));
        z.X = Scale(z.X, width, W, z.Width);
        z.Y = Scale(z.Y, height, H, Area(z).Height);
    }
    void Fit()
    {
        foreach (var z in layout.Zones)
        {
            ScalePosition(z, layout.W, layout.H); Clamp(z);
        }
        layout.W = W; layout.H = H;
        if (Embedded ? !prefs.ManualDock : !layout.ManualPosition) ArrangeColumns(Embedded);
    }
    void Clamp(Zone z)
    {
        z.Width = Math.Clamp(z.Width, 240, Math.Max(240, W)); z.Height = Math.Clamp(z.Height, 112, Math.Max(112, H));
        z.X = Math.Clamp(z.X, 0, Math.Max(0, W - z.Width)); z.Y = Math.Clamp(z.Y, 0, Math.Max(0, H - (z.Closed ? 42 : z.Height)));
    }
    void Schedule(bool immediately = false, string? folder = null)
    {
        if (exiting) return;
        if (!Dispatcher.CheckAccess()) { Dispatcher.InvokeAsync(() => Schedule(immediately, folder)); return; }
        if (folder == null) fullRefresh = true; else changedFolders.Add(folder);
        if (refreshStart == default) refreshStart = DateTime.UtcNow;
        refresh.Stop(); refresh.Interval = TimeSpan.FromMilliseconds(immediately || (DateTime.UtcNow - refreshStart).TotalSeconds > 2 ? 1 : 500); refresh.Start();
    }
    void Watch(IEnumerable<string> dirs)
    {
        var wanted = dirs.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var old in watchers.Where(w => !wanted.Contains(w.Path)).ToList()) { old.Dispose(); watchers.Remove(old); }
        foreach (var dir in wanted.Where(d => !watchers.Any(w => Guard.Same(w.Path, d))))
        {
            try
            {
                var w = new FileSystemWatcher(dir) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size };
                w.Created += (_, _) => Schedule(false, dir); w.Deleted += (_, _) => Schedule(false, dir); w.Changed += (_, _) => Schedule(false, dir);
                w.Renamed += (_, change) => Dispatcher.InvokeAsync(() =>
                {
                    if (Guard.Same(dir,paths.Desktop))
                        desktopRenames.Add((Entry.Identity(change.OldFullPath), Entry.Identity(change.FullPath)));
                    Schedule(false, dir);
                });
                w.Error += (_, _) => Schedule();
                w.EnableRaisingEvents = true; watchers.Add(w);
            }
            catch { }
        }
    }
    readonly List<(string From,string To)> desktopRenames = [];
    void TrackDesktopItems(List<Entry> files, int renameCount)
    {
        var current = files.Select(e=>e.Key).ToHashSet();
        var previous = layout.KnownDesktop;
        // A missing baseline means first run or an older layout. Preserve its implicit groups.
        bool changed = previous == null || !previous.SetEquals(current);
        if (previous != null)
        {
            foreach (var (from,to) in desktopRenames.Take(renameCount))
            {
                if (from==to || !previous.Remove(from)) continue;
                previous.Add(to);
                if (layout.Items.Remove(from,out var placement)) layout.Items.TryAdd(to,placement);
                changed = true;
            }
            foreach (var key in previous.Except(current)) layout.Items.Remove(key);
            if (!prefs.AutoClassifyNew)
                foreach (var key in current.Except(previous))
                    // A direct Explorer drop can arrive before the first scanner notification.
                    layout.Items.TryAdd(key,new(OnDesktop,0,NewItem:true));
        }
        desktopRenames.RemoveRange(0,renameCount);
        layout.KnownDesktop = current;
        if (changed) Save();
    }
    async Task Reload()
    {
        if (loading || hold || movingZone) { dirty = true; return; }
        loading = true; dirty = false;
        try
        {
            var dirs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { paths.Desktop, "个人桌面" } };
            if (paths.Shared != "") dirs[paths.Shared] = "公共桌面";
            foreach (var zone in layout.Zones.Where(z => z.HasTabs))
                for (int i = zone.HasHome ? 1 : 0; i <= zone.Tabs.Count; i++)
                {
                    var tab = zone.At(i);
                    dirs.TryAdd(tab.Root, tab.Name); dirs.TryAdd(tab.Folder, tab.Name);
                }
            Watch(dirs.Keys);
            var renameCount = desktopRenames.Count;
            var todo = dirs.Where(pair => fullRefresh || changedFolders.Contains(pair.Key) || !catalog.ContainsKey(pair.Key)).ToArray();
            fullRefresh = false; changedFolders.Clear();
            var data = await Task.Run(() => todo.Select(k =>
            {
                try { return (k.Key, List: Entry.Read(k.Key, k.Value, k.Key != paths.Desktop && k.Key != paths.Shared), Err: ""); }
                catch (Exception e) { return (k.Key, List: new List<Entry>(), Err: e.Message); }
            }).ToArray());
            if (hold || movingZone) { dirty = true; fullRefresh = true; return; }
            foreach (var stale in catalog.Keys.Except(dirs.Keys, StringComparer.OrdinalIgnoreCase).ToList()) { catalog.Remove(stale); errors.Remove(stale); }
            foreach (var x in data) { catalog[x.Key] = x.List; errors.Remove(x.Key); if (x.Err.Length > 0) errors[x.Key] = x.Err; }
            foreach (var x in data)
                if (x.Key == paths.Desktop && x.Err.Length == 0) TrackDesktopItems(x.List,renameCount);
            desktop = catalog.GetValueOrDefault(paths.Desktop, []).Concat(catalog.GetValueOrDefault(paths.Shared, [])).ToList();
            if (demo)
            {
                foreach (var exe in new[] { "notepad.exe", "calc.exe", "mspaint.exe", "charmap.exe", "mstsc.exe", "control.exe", "SnippingTool.exe", "magnify.exe", "cmd.exe", "taskmgr.exe", "mmc.exe", "regedit.exe" })
                {
                    var path = Path.Combine(Environment.SystemDirectory, exe); if (!File.Exists(path)) continue;
                    var entry = new Entry(path, "演示", false, DateTime.UtcNow.Date);
                    if (dismissedSamples.Contains(entry.Key)) continue;
                    layout.Items.TryAdd(entry.Key, new Placement(desktop.Count < 22 ? "fav" : "apps", desktop.Count)); desktop.Add(entry);
                }
            }
            if (shellSpots != null && !readingSpots && todo.Any(dir => Guard.Same(dir.Key,paths.Desktop) || Guard.Same(dir.Key,paths.Shared)) &&
                desktop.Any(e => Group(e)==OnDesktop && layout.Items.GetValueOrDefault(e.Key)?.DropAt==null && !shellSpots.ContainsKey(e.Path)))
                ReadSpots(); // Keep existing coordinates available during the asynchronous refresh.
            ArrangeAfterEdit();
            selection.IntersectWith(GroupItems().Select(e => e.Key)); Draw(true);
            if (errors.ContainsKey(paths.Desktop)) Flash(L("个人桌面读取失败，请检查权限后按 F5"));
        }
        finally { loading = false; if (dirty && !hold && !movingZone) Schedule(true, ""); }
    }
    string Group(Entry e) => GroupIn(layout,e);
    IEnumerable<Entry> GroupItems(Layout? state=null) => desktop.Concat((state ?? layout).Items.Values
        .Where(p=>p.Link!=null).Select(p=>p.Link!.File));
    List<Entry> Members(Zone z) => z.Widget ? [] : Sorted(z, z.Portal ? catalog.GetValueOrDefault(z.Folder, []).Select(e => e.Mapped ? e : e with { Mapped = true }) : GroupItems().Where(e => Group(e) == z.Id)).ToList();
    List<Entry> Inbox() => desktop.Where(e => Group(e) == "inbox" && e.Source == "个人桌面").ToList();
    void DrawZone(Zone z, ViewState state)
    {
        var files = state.Entries;
        DockPanel panel = z.Journal ? new JournalView() : new DockPanel();
        var border = ZonePlate(z,panel); border.Width = z.Width; border.Height = z.Closed ? 42 : z.Height;
        HoverStyle(border);
        System.Windows.Automation.AutomationProperties.SetName(border, z.Caption + (z.Closed ? L("，已收起") : L("，已展开")));
        border.BorderBrush = B(Edge); border.BorderThickness = new(1);
        if (!floating && !Embedded) board.Children.Add(border); zones[z.Id] = border; Position(); Panel.SetZIndex(border, ++zIndex);
        void Position() { border.InvalidateVisual(); Canvas.SetLeft(border, z.X); Canvas.SetTop(border, z.Y); }
        border.PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Left || HitTab(e.OriginalSource) == null) previousTabClick = null;
            if (!Embedded) Panel.SetZIndex(border, ++zIndex);
        };
        var head = panel is JournalView journalView ? JournalHead(z, border, journalView) : z.Widget ? TimeHeader(z) : z.HasTabs ? TabHeader(z, border) : Glass ? GlassHead(z, border, files.Count) : ZoneHead(z, border, files.Count);
        var header = new Grid();
        var customInk=TitleContrast.Custom(prefs.ZoneTextColor);
        if (Glass || customInk.HasValue) TitleContrast.Bind(border,head,TransparentZones,()=>BehindZone(z),customInk);
        var ink=border.CaptionInk ?? B(ZoneText);
        header.Children.Add(head);
        DockPanel.SetDock(header, Dock.Top); panel.Children.Add(header);
        var resize = Grip();
        void Motion(FrameworkElement el, bool sizing, bool left = false)
        {
            Point start = default; Rect origin = default; bool moved = false;
            ZoneDrag? drag = null;
            Button? pressedTab = null;
            int tabClicks = 0;
            Button? targetTab = null;
            bool sorting = false;
            if (!sizing && z.HasTabs) el.PreviewMouseLeftButtonDown += (_, e) =>
            {
                if (HitTab(e.OriginalSource) is not Button button) return;
                button.Focus();
                start = CursorPoint(e); origin = Area(z); moved = false;
                if (el.CaptureMouse()) { pressedTab = button; tabClicks = e.ClickCount; e.Handled = true; }
            };
            if (!sizing && !Locked(z)) el.Cursor = Cursors.SizeAll;
            el.MouseLeftButtonDown += (_, e) =>
            {
                if (sizing && e.ClickCount == 2) { e.Handled = true; SizeDialog(z); return; }
                if (!sizing && e.ClickCount == 2) { e.Handled = true; Fold(z); return; }
                if (Locked(z)) return;
                start = CursorPoint(e); origin = Area(z); moved = false;
                e.Handled = el.CaptureMouse();
            };
            el.MouseMove += (_, e) =>
            {
                if (!el.IsMouseCaptured) return;
                if (e.LeftButton != MouseButtonState.Pressed) { el.ReleaseMouseCapture(); return; }
                if (Locked(z)) return;
                var delta = CursorPoint(e) - start;
                if (!moved && Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                previousTabClick = null;
                if (!moved && pressedTab?.Tag is TabHit hit && hit.Index >= (z.HasHome ? 1 : 0) &&
                    z.Tabs.Count > (z.HasHome ? 1 : 0) && Math.Abs(delta.X) > Math.Abs(delta.Y) && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
                    sorting = true;
                movingZone = moved = true;
                if (sorting)
                {
                    if (targetTab != null) targetTab.Opacity = 1;
                    targetTab = Descendants<Button>(head).FirstOrDefault(b => b.Tag is TabHit t && t.Index >= (z.HasHome ? 1 : 0)
                        && new Rect(b.RenderSize).Contains(e.GetPosition(b)));
                    if (targetTab != null) targetTab.Opacity = .58;
                    el.Cursor = Cursors.ScrollWE;
                    return;
                }
                if (Embedded) prefs.ManualDock = true; else layout.ManualPosition = true;
                var before = Area(z);
                try
                {
                    if (!sizing) drag ??= new ZoneDrag(this,z,origin);
                    DragZone(z, origin, delta, sizing, prefs.SnapEdges && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt), left, drag);
                    if (!sizing || Area(z) == before) return;
                    border.Width = z.Width; border.Height = Area(z).Height; Position();
                    if (floating) MoveFloat(z, floats[z.Id]);
                    if (Embedded) shell!.Move(z.Id, Area(z));
                }
                catch (Exception err) when (Embedded) { el.ReleaseMouseCapture(); NativeFailure(err); }
            };
            el.LostMouseCapture += (_, _) =>
            {
                if (sorting)
                {
                    if (targetTab != null) targetTab.Opacity = 1;
                    targetTab = null; sorting = false; el.Cursor = Cursors.SizeAll;
                }
                pressedTab = null;
                if (!moved) return;
                movingZone = moved = false; Save();
                if (drag!=null) { drag.Finish(); drag=null; }
                else border.RefreshContrast?.Invoke();
                if (Embedded && iconsActive && !sizing) NativeDrawingFinished();
                if (dirty) Schedule(true);
                if (sizing || z.Width != origin.Width) Dispatcher.InvokeAsync(() => { if (!exiting) Draw(); });
            };
            el.MouseLeftButtonUp += (_, e) =>
            {
                if (!el.IsMouseCaptured) return;
                var from = sorting ? pressedTab?.Tag as TabHit : null;
                var to = targetTab?.Tag as TabHit;
                var tab = !moved ? pressedTab : null;
                el.ReleaseMouseCapture(); e.Handled = true;
                if (from != null && to != null && from != to) MoveTab(z, from.Index, to.Index);
                else if (tab != null && new Rect(tab.RenderSize).Contains(e.GetPosition(tab))) CompleteTabClick(z, tab, tabClicks);
                else previousTabClick = null;
            };
        }
        Motion(head, false);
        if (z.Closed && !Locked(z))
        {
            if (!Glass && !z.HasTabs) head.Margin = Pad(11, 0);
            foreach (bool left in new[] { true, false })
            {
                var grip = SideGrip(left);
                header.Children.Add(grip); Motion(grip, true, left);
            }
        }
        Border? rule=null;
        if (!z.Closed)
        {
            rule = new Border { Height = 1, Background = B(Glass ? "20FFFFFF" : ZoneSkin.Line), Margin = Pad(Glass ? 0 : 15, 0), IsHitTestVisible = false };
            DockPanel.SetDock(rule, Dock.Top); panel.Children.Add(rule);
        }
        // Keep titles readable while the user adjusts fonts outside the preview.
        if (prefs.HoverHeaders && !previewOnly) RevealHeaderOnHover(border,header,rule);
        if (!z.Closed)
        {
            if (!Glass && !z.Portal && z.Id == "inbox" && z.Width >= 325 && z.Height >= 170)
            {
                var footer = T(L("分区不移动文件，归档前可预览。"), 12, ZoneSkin.Muted);
                footer.Foreground=ink;
                footer.Margin = new(18, 4, 20, 10); DockPanel.SetDock(footer, Dock.Bottom); panel.Children.Add(footer);
            }
            var grid = new Grid { Margin = new Thickness(0, 3, 0, 8) };
            if (panel is JournalView view)
            {
                var body = new Decorator();
                view.RefreshBody = () => body.Child = JournalBody(z,ink);
                view.RefreshBody();
                grid.Children.Add(body);
            }
            else if (z.Widget) grid.Children.Add(TimeBody(z,ink));
            else if (files.Count == 0)
            {
                var empty = T(z.Portal ? (errors.ContainsKey(z.Folder) ? L("目录不可用 · 请重新定位") : !catalog.ContainsKey(z.Folder) ? L("正在读取目录…") : L("此目录为空")) : z.Id == "fav" ? L("点击 ＋ 挑选常用快捷方式") : z.Id == "inbox" && prefs.AutoClassifyNew ? L("新文件会出现在这里") : L("拖入桌面图标即可分组"), 13, ZoneMuted);
                empty.Foreground=ink;
                empty.HorizontalAlignment = HorizontalAlignment.Center; grid.Children.Add(empty);
                if ((!z.Portal && z.Id == "fav") || z.Portal && errors.ContainsKey(z.Folder))
                {
                    grid.Children.Remove(empty);
                    var action = !z.Portal && z.Id == "fav" ? Btn(L("挑选常用应用"), PickFav, "\uE710", ZoneSkin.Tint, ZoneSkin.Accent) : Btn(L("重新定位"), () => Map(z), "\uE8B7", ZoneSkin.Tint, ZoneSkin.Accent);
                    ZoneInk(action,ink);action.HorizontalAlignment = HorizontalAlignment.Center; grid.Children.Add(action);
                }
            }
            else
            {
                int cols = PerRow(z);
                var rows = files.Chunk(cols).Select(items => new Cells(items, (z.Width - 28) / cols, e => Tile(e, z,ink))).ToList();
                var list = new ItemsControl { ItemsSource = rows, Background = Brushes.Transparent, BorderThickness = new(0), Focusable = false };
                list.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
                var scroll = new FrameworkElementFactory(typeof(ScrollViewer)); scroll.SetValue(ScrollViewer.CanContentScrollProperty, true);
                scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
                scroll.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
                scroll.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
                list.Template = new ControlTemplate(typeof(ItemsControl)) { VisualTree = scroll };
                VirtualizingPanel.SetIsVirtualizing(list, true); VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
                VirtualizingPanel.SetScrollUnit(list, ScrollUnit.Pixel); VirtualizingPanel.SetCacheLengthUnit(list, VirtualizationCacheLengthUnit.Item); VirtualizingPanel.SetCacheLength(list, new(1));
                list.ItemTemplate = new DataTemplate() { VisualTree = new FrameworkElementFactory(typeof(IconRow)) };
                list.Margin = new Thickness(0, 0, 3, 0);
                Track(list, state); grid.Children.Add(list);
            }
            if (!Locked(z)) { grid.Children.Add(resize); Motion(resize, true); }
            panel.Children.Add(grid);
        }
        if (previewOnly)
        {
            // Only hover is interactive on the temporary desktop. No drag targets,
            // menu commands or keyboard shortcuts are attached to the preview host.
            panel.IsHitTestVisible=false;
            shell!.Set(z.Id,border,Area(z));
            return;
        }
        if (!z.Widget) WireDrop(z, border, header);
        border.MouseRightButtonUp += (_, e) =>
        {
            if (e.Handled || !layout.Zones.Contains(z)) return;
            e.Handled = true; ZoneMenu(z, border);
        };
        if (Embedded) AddToDesktop(z, border);
        else if (floating) FloatZone(z, border);
    }
    sealed record Cells(Entry[] Items, double Size, Func<Entry, FrameworkElement> Make);
    public sealed class IconRow : StackPanel
    {
        public IconRow()
        {
            Orientation = Orientation.Horizontal; Margin = new(8, 0, 0, 0);
            DataContextChanged += (_, e) => { Children.Clear(); if (e.NewValue is Cells r) foreach (var x in r.Items) { var t = r.Make(x); t.Width = r.Size; Children.Add(t); } };
        }
    }
    FrameworkElement Tile(Entry entry, Zone zone,Brush ink)
    {
        var stack = ItemFace(entry, zone,ink);
        var tile = Card(stack, "00000000", 8); tile.Height = Slot(zone); tile.Focusable = true;
        tile.DataContext = entry;
        tile.BorderThickness = new Thickness(1);
        tile.ToolTip = entry.Shortcut != null ? entry.Name : entry.Name + "\n" + entry.Path + (prefs.Fixed.Contains(entry.Key) ? L("\n已固定") : "");
        System.Windows.Automation.AutomationProperties.SetName(tile, entry.Name);
        var g = new Grid(); tile.Child = null; g.Children.Add(stack); tile.Child = g;
        if (entry.IsZoneLink) tile.ToolTip=L("分区入口，原文件仍在原处")+"\n"+entry.Path;
        if (prefs.Fixed.Contains(entry.Key)) { var pin = G("\uE718", 13, Glass ? "FFFFFF" : ZoneSkin.Accent); pin.Margin = new(0, 8, 7, 0); pin.VerticalAlignment = VerticalAlignment.Top; pin.HorizontalAlignment = HorizontalAlignment.Right; g.Children.Add(pin); }
        void Color()
        {
            bool selected=!entry.Mapped && selection.Contains(entry.Key);
            tile.BorderBrush=selected || tile.IsKeyboardFocused ? ink : tile.IsMouseOver ? B(Edge) : Brushes.Transparent;
        }
        Color(); tile.Tag = (Action)Color;
        tile.MouseEnter += (_, _) => {
            Color();
            if (!shot && !previewOnly && activeMenu==null) ShellMenuHost.Warm();
        };
        tile.MouseLeave += (_, _) => Color(); tile.GotFocus += (_, _) => Color(); tile.LostFocus += (_, _) => Color();
        Point? pt = null;
        bool collapseOnRelease = false;
        var fullName = new ToolTip { Content = tile.ToolTip, PlacementTarget = tile, IsHitTestVisible = false, MaxWidth = 680 };
        tile.GotKeyboardFocus += (_, _) => { if (drawn.TryGetValue(zone.Id, out var view)) view.Focus = entry.Key; if (Keyboard.Modifiers != ModifierKeys.Alt && Mouse.LeftButton != MouseButtonState.Pressed && !tile.IsMouseOver) fullName.IsOpen = true; };
        tile.LostKeyboardFocus += (_, _) => fullName.IsOpen = false;
        tile.Unloaded += (_, _) => fullName.IsOpen = false;
        tile.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true; tile.Focus(); collapseOnRelease = false;
            if (e.ClickCount == 2) { pt = null; Try(() => OpenEntry(entry, zone)); return; }
            var mods = Keyboard.Modifiers;
            if (entry.Shortcut != null) { pt = null; ClearSelection(); return; }
            collapseOnRelease = !entry.Mapped && mods == ModifierKeys.None && selection.Count > 1 && selection.Contains(entry.Key);
            if (!collapseOnRelease) ChooseRange(zone, entry, mods);
            pt = e.GetPosition(tile);
            if (entry.Mapped || selection.Contains(entry.Key)) tile.CaptureMouse();
        };
        tile.MouseLeftButtonUp += (_, _) =>
        {
            if (pt != null && collapseOnRelease) ChooseRange(zone, entry, ModifierKeys.None);
            collapseOnRelease = false; pt = null;
            tile.ReleaseMouseCapture();
        };
        tile.LostMouseCapture += (_,_)=> { collapseOnRelease = false; pt = null; };
        tile.MouseMove += (_, e) =>
        {
            if (pt == null || e.LeftButton != MouseButtonState.Pressed || (!entry.Mapped && !selection.Contains(entry.Key)) || (pt.Value - e.GetPosition(tile)).Length < 6) return;
            collapseOnRelease = false; pt = null;
            tile.ReleaseMouseCapture();
            if (entry.Mapped) BeginGroupDrag(tile,[entry.Key],zone,entry);
            else BeginGroupDrag(tile);
        };
        tile.AllowDrop = true;
        tile.MouseRightButtonUp += (_, e) => { e.Handled = true; FileMenu(tile, entry, zone); };
        tile.KeyDown += (_, e) =>
        {
            e.Handled = true;
            if (e.Key == Key.C && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) { if (entry.Shortcut == null) Try(() => CopyPaths(entry)); }
            else if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control) ChooseAll(zone);
            else if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
            {
                int cols = PerRow(zone);
                var view = drawn[zone.Id];
                var next = view.Entries.FindIndex(x => x.Key == entry.Key) +
                    (e.Key == Key.Up ? -cols : e.Key == Key.Down ? cols : e.Key == Key.Left ? -1 : 1);
                if (next < 0 || next >= view.Entries.Count || view.Scroller == null) return;
                var top = next / cols * view.Slot;
                var scroll = view.Scroller;
                if (top < scroll.VerticalOffset) scroll.ScrollToVerticalOffset(top);
                else if (top + view.Slot > scroll.VerticalOffset + scroll.ViewportHeight)
                    scroll.ScrollToVerticalOffset(top + view.Slot - scroll.ViewportHeight);
                Dispatcher.InvokeAsync(() => Descendants<Border>(scroll)
                    .FirstOrDefault(b => b.Focusable && b.DataContext is Entry f && f.Key == view.Entries[next].Key)?.Focus(), DispatcherPriority.ContextIdle);
            }
            else if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.Control) ChooseRange(zone, entry, ModifierKeys.Control);
            else if (e.Key == Key.Space && entry.Shortcut == null) Preview(entry);
            else if (entry.Shortcut==null && PropertiesKey(e)) { if (!e.IsRepeat) Try(()=>ShowProperties(tile,entry)); }
            else if (e.Key==Key.Delete && entry.IsZoneLink && Keyboard.Modifiers==ModifierKeys.None) { if (!e.IsRepeat) DeleteIcon(entry,zone); }
            else if (e.Key == Key.Enter) Try(() => OpenEntry(entry, zone));
            else if (e.Key == Key.Apps || e.Key == Key.F10) { if (!e.IsRepeat) FileMenu(tile, entry, zone,true); } else e.Handled = false;
        };
        return tile;
    }
    void Highlight(DependencyObject node)
    {
        if (node is Border { Tag: Action color }) color();
        else for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Highlight(VisualTreeHelper.GetChild(node, i));
    }
    (Zone? Zone, string? Sort, Dictionary<string, Placement?> Before, Dictionary<string, Placement> After)? lastGroup;
    void UndoGroup()
    {
        if (lastGroup is not { } last || hold || writeBlocked || last.Zone!=null && !layout.Zones.Contains(last.Zone)
            // A returned reference is absent after the drop. Never overwrite a later regrouping.
            || last.Before.Keys.Any(key => layout.Items.GetValueOrDefault(key) != last.After.GetValueOrDefault(key)))
        { Flash(L("没有可撤销的分组")); return; }
        foreach (var (key, previous) in last.Before)
            if (previous == null) layout.Items.Remove(key); else layout.Items[key] = previous;
        if (last.Zone?.Sort == "auto" && last.Sort != null) last.Zone.Sort = last.Sort;
        lastGroup = null; selection.Clear(); ArrangeAfterEdit(); Draw(); SaveNow(); Flash(L("已撤销上次分组，文件位置未变"));
    }
    void Place(string[] keys, Zone z, string? before,Dictionary<string,ZoneLink>? links=null)
    {
        if (z.Widget) return;
        if (z.Portal) { Flash(L("映射目录不支持拖入分组")); return; }
        var valid = GroupItems().Select(x => x.Key).ToHashSet();
        if (links!=null) valid.UnionWith(links.Keys);
        keys = keys.Where(valid.Contains).Distinct().ToArray();
        if (keys.Length == 0 || before != null && keys.Contains(before)) return;
        if (!layout.Zones.Contains(z)) return;
        var sorted = Members(z).Select(e => e.Key).Except(keys).ToList();
        string previousSort = z.Sort; z.Sort = "auto";
        int index = before == null ? -1 : sorted.IndexOf(before); sorted.InsertRange(index < 0 ? sorted.Count : index, keys);
        var prior = sorted.ToDictionary(k => k, k => layout.Items.GetValueOrDefault(k));
        for (int i = 0; i < sorted.Count; i++)
        {
            string key=sorted[i];
            layout.Items[key]=new(z.Id,i,Link:links?.GetValueOrDefault(key) ?? prior[key]?.Link);
        }
        lastGroup = (z, previousSort, prior, sorted.ToDictionary(k => k, k => layout.Items[k]));
        selection.Clear(); Save(); ArrangeAfterEdit(); Draw(); Flash(F("已将 {0} 项加入「{1}」，文件位置未变   Ctrl+Z", keys.Length, z.Caption), true);
    }
    void Fold(Zone z,bool duringDrop=false)
    {
        var flow = FlowBelow(z, z.Width);
        bool auto = !prefs.LockAll && z.Builtin && (Embedded ? !prefs.ManualDock : !layout.ManualPosition)
            && !layout.Zones.Any(x => x.Builtin && x.Locked) && flow.Below.All(t => t.Builtin);
        if (auto) z.Closed = !z.Closed;
        else if (!ToggleColumn(z, flow)) return;
        if (z.Id == "apps") z.UserFold = z.Closed;
        if (auto) ArrangeColumns(Embedded);
        if (duringDrop) Draw(true,z); else Draw();
        RevealContents(z); Save();
    }
    void RevealContents(Zone z)
    {
        if (zones.TryGetValue(z.Id,out var border) && border.Child is DockPanel panel &&
            panel.Children.Count>0 && panel.Children[panel.Children.Count-1] is Grid grid)
            Motion.Enter(grid,z.Closed ? 0 : -5,145);
    }
    void Blank(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource != board) return;
        if (e.ClickCount == 2) { Toggle(); return; }
        ClearSelection();
        Point p = e.GetPosition(board);
        var b = Card(new Grid(), "00000000"); b.BorderThickness = new(1); b.BorderBrush = B("CCFFFFFF"); Panel.SetZIndex(b, 9999); b.IsHitTestVisible = false;
        board.Children.Add(b); board.CaptureMouse();
        void Move(object? o, MouseEventArgs ev) { var r = new Rect(p, ev.GetPosition(board)); Canvas.SetLeft(b, r.Left); Canvas.SetTop(b, r.Top); b.Width = r.Width; b.Height = r.Height; }
        void End(object? o, MouseEventArgs ev) { board.Children.Remove(b); board.MouseMove -= Move; board.LostMouseCapture -= End; board.MouseLeftButtonUp -= Up; }
        void Up(object? o, MouseButtonEventArgs ev) { var r = new Rect(p, ev.GetPosition(board)); board.ReleaseMouseCapture(); if (r.Width > 110 && r.Height > 65) NewZone(r); }
        board.MouseMove += Move; board.LostMouseCapture += End; board.MouseLeftButtonUp += Up;
    }
}

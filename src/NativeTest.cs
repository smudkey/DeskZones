namespace DeskZones;

sealed partial class Desktop
{
    // Test only our windows. No capture of the user's Windows background or icon labels.
    async Task NativeTest()
    {
        var log = Path.Combine(paths.Home, "..", "native.txt");
        void Pass(bool ok, string name)
        {
            File.AppendAllText(log, (ok ? "PASS " : "FAIL ") + name + Environment.NewLine);
            if (!ok) throw new IOException(name);
        }
        var original = ShellLayer.FindDesktop();
        Pass(original != 0, "Explorer desktop view found: " + original);
        var originalLayout = layout.Zones.ToDictionary(z => z.Id, Geometry.Of);
        Embed();
        await Task.Delay(350);
        Pass(!IsVisible && !floating && shell?.Parent == original && shell.Valid, "native WS_CHILD hosts; no floating or panel windows");
        Pass(shell!.Count >= 4, "visible groups: " + shell.Count);
        foreach (var pair in zones)
        {
            var zone = layout.Zones.First(z => z.Id == pair.Key);
            Pass(shell.Hits(pair.Key) && pair.Value.ActualWidth > 0 && pair.Value.ActualHeight > 0, pair.Key + " " + shell.Verify(pair.Key));
        }
        CaptureNative("native-light");
        ToggleLocks();
        var frozen = layout.Zones.ToDictionary(x => x.Id, Geometry.Of);
        foreach (var z in layout.Zones)
        {
            DragZone(z, Area(z), new Vector(50, 64), false, true);
            DragZone(z, Area(z), new Vector(50, 64), true, true);
        }
        ApplyAppearance(Palette.Resolve("orbit", true));
        await Task.Delay(260);
        Pass(layout.Zones.All(z => Geometry.Of(z) == frozen[z.Id] && Locked(z)) && shell.Valid, "global lock and theme change preserve embedded geometry");
        Pass(layout.Zones.Where(z => zones.ContainsKey(z.Id)).All(z => zones[z.Id].Background.ToString() == B(ZonePaper(z)).ToString()), "theme reaches all embedded zones");
        ToggleLocks(); ApplyAppearance(Palette.Choices[0]);
        await CheckPlacement(Pass);
        var demoLong = new Entry(Path.Combine(paths.Desktop, "溪岸项目-第一批交付材料-费用预算说明-重要修订-最终确认-12月版.xlsx"), "个人桌面", false, DateTime.UtcNow);
        desktop.Insert(0, demoLong);
        var inbox = layout.Zones.First(z => z.Id == "inbox");
        ChooseAll(inbox); await Task.Delay(120);
        Pass(shell.Count == zones.Count + 1 && shell.Hits(ActionsId), "native selection actions attached");
        ClearSelection(); Pass(shell.Count == zones.Count, "native selection actions removed");
        var oldWidth = inbox.Width;
        inbox.Width = 245; Draw(); await Task.Delay(130);
        var names = new List<TextBlock>();
        void FindLabels(DependencyObject v)
        {
            if (v is TextBlock t) names.Add(t);
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(v); i++) FindLabels(VisualTreeHelper.GetChild(v, i));
        }
        FindLabels(zones["inbox"]);
        Pass(names.Any(t => t.Text == ".xlsx" && t.ActualWidth > 22) && names.Any(t => t.Text == inbox.Name && t.ActualWidth > 30), "245 DIP title and long filename extension");
        desktop.Remove(demoLong); inbox.Width = oldWidth; Draw();
        var app = layout.Zones.First(z => z.Id == "apps");
        Fold(app);
        await Task.Delay(120);
        Pass(shell.Hits("apps") && !app.Closed && zones["apps"].ActualHeight > 100, "expand attached group");
        Fold(app);
        var fav = layout.Zones.First(z => z.Id == "fav");
        fav.X -= 32; Clamp(fav); shell.Move("fav", Area(fav));
        SaveNow();
        var before = shell.Handles;
        Reconnect();
        await Task.Delay(200);
        Pass(shell.Valid && shell.Hits("fav") && !shell.Handles.Intersect(before).Any(), "disconnect and reattach");
        ApplyAppearance(true);
        await Task.Delay(180);
        CaptureNative("native-dark");
        Pass(shell.Valid && shell.Hits("dirs"), "dark style redraw and bounds");
        var prior = shell.Handles;
        Reveal();
        await Task.Delay(140);
        Pass(prior.All(h => !ShellLayer.IsWindow(h)) && IsVisible && !Embedded, "release native windows and recover panel");
        Pass(layout.Zones.All(z => Geometry.Of(z) == originalLayout[z.Id]), "independent panel positions");
        Pass(ShellLayer.FindDesktop() == original, "original desktop view unchanged");
        Pass(store.Load<Prefs>("prefs")?.StartOnDesktop == false, "return to panel saved");
        Embed(); await Task.Delay(150);
        Pass(shell?.Valid == true && store.Load<Prefs>("prefs")?.StartOnDesktop == true, "re-enter and remember desktop mode");
        Reveal();
        await Task.Delay(180);
        Pass(board.Children.OfType<Border>().Count() == zones.Count && zones.Values.All(b => b.ActualWidth > 0), "restored panel rendered");
        Capture(content, "dark-panel");
        Width = 820; Height = 615;
        await Task.Delay(230);
        Capture(content, "narrow");
        Pass(zones.Values.All(b => Canvas.GetLeft(b) >= 0 && Canvas.GetTop(b) >= 0 && Canvas.GetLeft(b) + b.Width <= W + 1 && Canvas.GetTop(b) + b.Height <= H + 1), "narrow panel within work area");
        var visible = layout.Zones.Where(ActiveZone).ToArray();
        Pass(visible.All(a => visible.All(b => a == b || !Area(a).IntersectsWith(Area(b)))), "no overlap at 820 x 615");
    }
    async Task StackTest()
    {
        var log = Path.Combine(paths.Home, "..", "stack.txt");
        void Check(bool success, string label)
        {
            File.AppendAllText(log, (success ? "PASS " : "FAIL ") + label + Environment.NewLine);
            if (!success) throw new IOException(label);
        }
        layout.ManualPosition = true;
        await CheckCrossColumn(Check);
        await CheckLane(Check);
        await CheckInboxGap(Check);
        await CheckPlacement(Check, true);
        Embed(); await Task.Delay(250);
        Check(Embedded && shell!.Valid, "Explorer children attached");
        var inboxPlate = (FrostPlate)zones["inbox"];
        Check(!TransparencyEnabled() || inboxPlate.Backdrop?.Invoke(new Rect(inboxPlate.RenderSize))?.ImageSource is BitmapSource,
            "embedded frost uses the sample wallpaper without capturing the desktop");
        await CheckCrossColumn(Check);
        await CheckLane(Check);
        await CheckInboxGap(Check);
        await CheckPlacement(Check, true);
        await CheckDesktopDrops(Check);
        await CheckFolderTabs(Check);
        Reveal();
        Check(!Embedded, "native layout released");
    }
    async Task CheckInboxGap(Action<bool,string> check)
    {
        var old = layout;
        bool manual = prefs.ManualDock;
        prefs.ManualDock = true;
        layout = CopyLayout(old);
        layout.Zones.RemoveAll(z => z.Id is not ("inbox" or "apps" or "dirs" or "fav"));
        layout.Zones.Add(new Zone { Id="journal-zone", Name="待办与速记" });
        Zone Get(string id) => layout.Zones.Single(z => z.Id==id);
        double x = W-388;
        var inbox = Get("inbox");
        var folders = Get("dirs");
        var apps = Get("apps");
        var notes = Get("journal-zone");
        var left = Get("fav");
        new Geometry(x-398,0,388,218,false).Apply(left);
        new Geometry(x,0,388,300,true).Apply(inbox);
        new Geometry(x,378,388,150,false).Apply(folders);
        new Geometry(x,538,388,112,false).Apply(apps);
        new Geometry(x,660,388,H-660,false).Apply(notes);
        Draw(); await Task.Delay(150);
        var lower = new[] {folders,apps,notes};
        var initial = lower.Select(Area).ToArray();
        var column = Embedded ? "native" : "panel";
        void CaptureGap(string name)
        {
            if (Embedded) CaptureNative("gap-"+name);
            else Capture(content,"panel-gap-"+name);
        }
        void Arrow()
        {
            string label = inbox.Closed ? L("展开分区") : L("折叠分区");
            Descendants<Button>(zones[inbox.Id]).Single(b => System.Windows.Automation.AutomationProperties.GetName(b)==label)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        if (Embedded)
        {
            ZoneMenu(inbox,zones[inbox.Id]);
            await Task.Delay(260);
            if (FluentMenu.Latest==null || !FluentMenu.Latest.TryGetTarget(out var menu)) throw new IOException("Missing desktop menu");
            var first=(MenuItem)menu.Items[0];
            check(System.Windows.Automation.AutomationProperties.GetName(first)==L("分区设置…"),"zone settings first in desktop title menu");
            Capture(menu,"desktop-zone-menu");
            menu.IsOpen=false;
            check(menu.Items.OfType<MenuItem>().Count() <= 8 && System.Windows.Automation.AutomationProperties.GetName(menu.Items.OfType<MenuItem>().Last()) == L("删除此分区…"), "compact native title menu");
            _ = Dispatcher.BeginInvoke(() => first.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)));
            Sheet? Editor() => Application.Current.Windows.OfType<Sheet>().FirstOrDefault(w => w.IsVisible);
            for (int i = 0; i < 60 && Editor() == null; i++) await Task.Delay(50);
            var settings = Editor() ?? throw new IOException("Missing settings");
            await Task.Delay(160);
            var controls = Descendants<ComboBox>(settings).ToArray();
            check(Embedded && controls.Single(box => System.Windows.Automation.AutomationProperties.GetName(box) == L("选择分区")).SelectedItem as string == inbox.Caption &&
                controls.Any(box => System.Windows.Automation.AutomationProperties.GetName(box) == L("显示方式")),
                "opens correct zone settings without detaching desktop");
            settings.Close();
        }
        CaptureGap("closed");
        Arrow(); await Task.Delay(170);
        check(!inbox.Closed && Area(inbox).Height==300 && inbox.Y==0 && lower.Select(Area).SequenceEqual(initial) &&
            (!Embedded || shell!.At(inbox.Id,Area(inbox))),column+" inbox expands into gap above bottom-flush journal");
        CaptureGap("open");
        SaveNow();
        if (Embedded) { Reconnect(); await Task.Delay(130); }
        else
        {
            layout=store.Load<Layout>("layout")!;
            inbox=Get("inbox"); folders=Get("dirs"); apps=Get("apps"); notes=Get("journal-zone");
            lower=[folders,apps,notes]; Draw(); await Task.Delay(100);
        }
        Arrow();
        check(inbox.Closed && lower.Select(Area).SequenceEqual(initial),column+" closing after reload preserves original gap");
        // Leave 16 DIPs of travel while keeping the journal above its 112 DIP minimum.
        notes.Height-=16; inbox.Height=440; Draw();
        var partial=lower.Select(Area).ToArray();
        Fold(inbox);
        check(!inbox.Closed && Area(inbox).Bottom+PlacementRules.Gap==folders.Y && folders.Y==partial[0].Y+16 &&
            Area(notes).Bottom==H && inbox.FullHeight==440,column+" short travel combines with gap and respects work area");
        Fold(inbox);
        check(inbox.Height==440 && lower.Select(Area).SequenceEqual(partial),column+" close reverses only actual travel");
        layout=old; prefs.ManualDock=manual; Draw(); SaveNow();
    }
    async Task CheckPlacement(Action<bool,string> pass, bool stackOnly = false)
    {
        // Recreate the saved, partly overlapping two-column layout reported on 0.5.
        var old = CopyLayout(layout);
        bool auto = !prefs.ManualDock, dark = Palette.Night;
        var tool = new Entry(Path.Combine(paths.Desktop, "桌面助手.exe"), "个人桌面", false, DateTime.UtcNow);
        desktop.Add(tool); prefs.ManualDock = true;
        int order = 0;
        foreach (var e in desktop.Where(e => e.Source == "演示"))
            layout.Items[e.Key] = new(order < 2 ? "fav" : "apps", order++);
        Zone Get(string id) => layout.Zones.Single(z => z.Id == id);
        var app = Get("apps"); var tools = Get("tools");
        double col = Math.Min(388, Math.Floor((W - 60) / 2));
        double right = W - col - 16, left = right - col - 16;
        new Geometry(left, 16, col, 222, true).Apply(Get("fav"));
        new Geometry(left, 70, col, 224, false).Apply(app);
        new Geometry(left, 135, col, 200, true).Apply(tools);
        new Geometry(right, 16, col, 300, true).Apply(Get("inbox"));
        new Geometry(right, 70, col, 200, true).Apply(Get("dirs"));
        bool Free()
        {
            var active = layout.Zones.Where(ActiveZone).ToArray();
            return active.All(a => zones.ContainsKey(a.Id) && Area(a).Left >= 0 && Area(a).Top >= 0 &&
                Area(a).Right <= W + .01 && Area(a).Bottom <= H + .01 &&
                active.All(b => a == b || PlacementRules.Clear(Area(a), Area(b))));
        }
        // The app theme no longer redraws zones. Render the injected geometry explicitly.
        Draw(); ApplyAppearance(true); await Task.Delay(350);
        pass(Free() && tools.Y >= Area(app).Bottom + 10, "legacy overlapping tools header moved below applications");
        bool Located(Zone z)
        {
            if (Embedded) return shell!.At(z.Id, Area(z)) && (stackOnly || shell.Hits(z.Id));
            var host = zones[z.Id];
            return Canvas.GetLeft(host) == z.X && Canvas.GetTop(host) == z.Y && host.Height == Area(z).Height;
        }
        void Frame(string step)
        {
            if (Embedded) CaptureNative("stack-" + step);
            else Capture(content, "panel-" + step);
        }
        var fav = Get("fav");
        var rightRect = Area(Get("dirs"));
        var toolsRect = Area(tools);
        var appRect = Area(app);
        var beforeFav = Area(fav);
        Frame("before");
        Fold(fav); await Task.Delay(170);
        var change = Area(fav).Height - beforeFav.Height;
        pass(change > 0 && Free() && app.Y == appRect.Y + change && tools.Y == toolsRect.Y + change
            && Area(Get("dirs")) == rightRect && Located(tools) && Located(app), "opening first row moves both lower rows, right column stable");
        Frame("open");
        Fold(fav); await Task.Delay(180);
        pass(Free() && Area(app) == appRect && Area(tools) == toolsRect && Area(Get("dirs")) == rightRect && Located(tools) && Located(app),
            "closing first row restores both lower rows");
        Frame("return");
        var heightBefore = Area(app);
        DragZone(app, heightBefore, new Vector(0, 68), true, false);
        pass(Free() && tools.Y == toolsRect.Y + 68 && Canvas.GetTop(zones[tools.Id]) == tools.Y, "live resize moves lower host");
        DragZone(app, heightBefore, new Vector(0, -31), true, false);
        pass(Free() && tools.Y == toolsRect.Y - 31, "dragging smaller pulls lower group back");
        DragZone(app, heightBefore, new Vector(0, 0), true, false);
        Draw();
        pass(Area(tools) == toolsRect && Area(app) == appRect, "drag resize round trip preserves spacing");
        for (int i = 0; i < 4; i++) { Fold(fav); Fold(app); Fold(fav); Fold(app); }
        pass(Free() && Area(fav) == beforeFav && Area(app) == appRect && Area(tools) == toolsRect, "interleaved folding has no accumulated drift");
        tools.Locked = true;
        Fold(app);
        pass(Area(tools) == toolsRect && Free(), "individually locked lower zone stays put");
        Fold(app); tools.Locked = false;
        prefs.LockAll = true;
        Fold(fav);
        pass(app.Y == appRect.Y + change && tools.Y == toolsRect.Y + change, "global lock still permits automatic following");
        Fold(fav); prefs.LockAll = false;
        Fold(app); await Task.Delay(100);
        pass(tools.Y == toolsRect.Y - (appRect.Height - Area(app).Height) && Located(tools), "collapsed height uses actual header bounds");
        SaveNow();
        if (Embedded) Reconnect();
        else { layout = store.Load<Layout>("layout")!; app = Get("apps"); tools = Get("tools"); Draw(); }
        await Task.Delay(180);
        pass(Free() && app.Closed && tools.Y == Area(app).Bottom + 10, "collapsed geometry survives reload");
        Fold(app); await Task.Delay(150);
        pass(Area(app) == appRect && Area(tools) == toolsRect, $"reopen after reconnect returns to original geometry: {appRect} -> {Area(app)}, {toolsRect} -> {Area(tools)}");
        if (stackOnly)
        {
            new Geometry(left, H - 210, col, 270, true).Apply(app);
            new Geometry(left + 4, H - 154, col - 12, 180, true).Apply(tools);
            Draw();
            var pinned = Area(tools);
            Fold(app);
            pass(Free() && !app.Closed && app.Height < 270 && tools.Y > pinned.Y && Area(tools).Bottom <= H + .001,
                "limited space and offset neighbour stay inside work area");
            Fold(app);
            pass(Area(tools) == pinned && app.Height == 270, "limited expansion restores custom gap and requested height");
            desktop.Remove(tool); layout = old; prefs.ManualDock = !auto;
            Draw(); ApplyAppearance(dark); SaveNow();
            return;
        }
        var rect = Area(app);
        Fold(app); Fold(app); await Task.Delay(150);
        pass(Free() && Area(app) == rect && shell!.Hits("tools"), "fold and reopen do not conceal app icons");
        var border = zones["apps"];
        void Hover(bool over) => border.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount)
        {
            RoutedEvent = over ? Mouse.MouseEnterEvent : Mouse.MouseLeaveEvent
        });
        Hover(false); await Task.Delay(360);
        pass(Math.Abs(border.Background.Opacity - (SystemParameters.HighContrast ? 1 : .88)) < .01, "idle background opacity");
        CaptureNative("zones-idle");
        Hover(true); await Task.Delay(220);
        pass(Math.Abs(border.Background.Opacity - 1) < .01, "mouse enter restores opacity");
        CaptureNative("zones-hover");
        Hover(false); await Task.Delay(360);
        pass(Math.Abs(border.Background.Opacity - (SystemParameters.HighContrast ? 1 : .88)) < .01, "mouse leave dims again");
        var at = Area(tools);
        DragZone(tools, at, new Vector(7 - at.X, 6 - at.Y), false, false);
        pass(Free() && Math.Abs(tools.X - 7) < .01 && Math.Abs(tools.Y - 6) < .01, "free placement without magnet");
        DragZone(tools, at, new Vector(7 - at.X, 6 - at.Y), false, true);
        pass(Free() && tools.X == 0 && tools.Y == 0, "top and left edge snap");
        prefs.IdleOpacity = 100;
        Hover(false);
        pass(border.Background.Opacity == 1, "opaque mode disables fade");
        prefs.IdleOpacity = 88;
        DragZone(tools, at, new Vector(W - at.Right - 6, H - at.Bottom - 8), false, true);
        Draw(); await Task.Delay(120);
        pass(Free() && Math.Abs(Area(tools).Right - W) < .01 && Math.Abs(Area(tools).Bottom - H) < .01 && shell!.Hits("tools"), "right and bottom snap inside desktop work area");
        SaveNow(); Reconnect(); await Task.Delay(180);
        pass(Free() && Math.Abs(Area(tools).Right - W) < .01 && Math.Abs(Area(tools).Bottom - H) < .01, "snapped position survives reconnect");
        tools.Width = app.Width + 27;
        DragZone(tools, Area(tools), new Vector(left - tools.X + 4, Area(app).Bottom + 16 - tools.Y), false, true);
        Draw(); await Task.Delay(100);
        pass(Free() && tools.X == app.X && Area(tools).Right == Area(app).Right && tools.Y == Area(app).Bottom + 10, "both edges and gap snap to a differently sized neighbour");
        var blocked = new Rect(50, 165, 280, 116);
        pass(PlacementRules.MatchColumn(blocked, 900, [new Rect(50, 20, 380, 125), new Rect(345, 160, 260, 145)]) == blocked, "aligning a wider column cannot overlap another zone");
        var narrow = new Rect(58, 60, 270, 42);
        pass(PlacementRules.MatchColumn(narrow, 900, [new Rect(50, 140, 320, 125)]) == new Rect(50, 60, 320, 42), "collapsed title aligns to lower zone");
        tools.Locked = true;
        var anchor = Area(tools);
        DragZone(app, Area(app), new Vector(2, 145), true, true);
        Draw();
        pass(Free() && Area(tools) == anchor && Area(app).Bottom + 10 <= tools.Y, "resize stops before locked neighbour");
        DragZone(app, Area(app), new Vector(0, 60), false, false);
        Draw(); pass(Free() && Area(tools) == anchor, "snap off still prevents collision");
        desktop.Remove(tool); layout = old; prefs.ManualDock = !auto;
        Draw(); ApplyAppearance(dark); SaveNow();
    }
    void CaptureNative(string name)
    {
        var bmp = new RenderTargetBitmap((int)W, (int)H, 96, 96, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(content.Background, null, new Rect(0, 0, W, H));
            foreach (var pair in zones)
            {
                var zone = layout.Zones.First(z => z.Id == pair.Key);
                dc.DrawRectangle(new VisualBrush(pair.Value), null, Area(zone));
            }
            foreach (var item in systemEntries.Values)
                dc.DrawRectangle(new VisualBrush(item.Face),null,item.Bounds);
        }
        bmp.Render(dv); var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
        using var f = File.Create(Path.Combine(paths.Home, "..", name + ".png")); enc.Save(f);
    }
}

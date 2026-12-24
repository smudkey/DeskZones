namespace DeskZones;

sealed record Geometry(double X, double Y, double Width, double Height, bool Closed, bool? UserFold = null, double FoldLift = 0, double FullHeight = 0, double InPlaceGrowth = 0, FoldSpan? ClosedSpan = null, YieldPoint? YieldHome = null)
{
    internal static Geometry Of(Zone z) => new(z.X, z.Y, z.Width, z.Height, z.Closed, z.UserFold, z.FoldLift, z.FullHeight, z.InPlaceGrowth, z.ClosedSpan, z.YieldHome);
    internal void Apply(Zone z) { z.X = X; z.Y = Y; z.Width = Width; z.Height = Height; z.Closed = Closed; z.UserFold = UserFold; z.FoldLift = FoldLift; z.FullHeight = FullHeight; z.InPlaceGrowth = InPlaceGrowth; z.ClosedSpan = ClosedSpan; z.YieldHome = YieldHome; }
}
sealed partial class Desktop
{
    ShellLayer? shell;
    readonly DispatcherTimer shellWatch = new() { Interval = TimeSpan.FromSeconds(3) };
    int lostCount;
    bool Embedded => shell != null;
    Point CursorPoint(MouseEventArgs e)
    {
        if ((Embedded || floating) && ShellLayer.GetCursorPos(out var pt))
        {
            var dpi = shell?.Scale ?? VisualTreeHelper.GetDpi(floats.Values.First()).DpiScaleX;
            return new Point(pt.x / dpi, pt.y / dpi);
        }
        return e.GetPosition(board);
    }
    readonly Dictionary<string, Geometry> panelLayout = [];
    bool EmptyFavourites => !GroupItems().Any(e => Group(e) == "fav");
    bool ActiveZone(Zone z)
    {
        if (z.HasTabs || !z.Builtin || z.Id == "inbox" || (!Embedded && !prefs.HideUnused) || z.Locked) return true;
        if (z.Id == "fav" && GroupedShortcuts) return true;
        if (z.Id == "fav" && EmptyFavourites)
            return !GroupItems().Any(e => Group(e) == "apps");
        return GroupItems().Any(e => Group(e) == z.Id);
    }
    static Rect Area(Zone z) => new(z.X, z.Y, z.Width, z.Closed ? 42 : z.Height);
    void SetupHost()
    {
        Microsoft.Win32.SystemEvents.PowerModeChanged += PowerChanged;
        displayDelay.Tick += (_, _) =>
        {
            if (hold || movingZone || !IsEnabled) return;
            displayDelay.Stop();
            if (!exiting) VerifySurface();
        };
        shellWatch.Tick += (_, _) =>
        {
            if (exiting || shell == null || hold || !IsEnabled) return;
            if (shell.Valid)
            {
                lostCount=0;
                try { RefreshIconOwnership(); }
                catch (Exception ex) { NativeFailure(ex); }
                return;
            }
            if (ShellLayer.FindDesktop() == 0 && ++lostCount < 4) return;
            Reconnect();
        };
    }
    void StopNative()
    {
        shellWatch.Stop(); ReleaseIcons(); InvalidateSpots(); returned.Clear();
        var old = shell; shell = null;
        if (old != null) old.Dispose();
    }
    void Reconnect()
    {
        if (shell == null) return;
        SaveNow();
        StopNative();
        try
        {
            iconFailed=false; iconRetries=0;
            shell = new ShellLayer(prefs.Monitor,!HasIconSurface); RefreshWallpaper(); Fit(); Draw();
            if (shell != null) { shellWatch.Start(); lostCount = 0; }
        }
        catch (Exception e) { NativeFailure(e); }
    }
    void ResetNative()
    {
        if (prefs.LockAll) { Flash(L("请先解除全局锁定")); return; }
        prefs.Dock.Clear(); prefs.ManualDock = false; layout.DesktopColumns = "right";
        if (Embedded) { ArrangeNative(); Draw(); Save(); }
        else SaveNow();
    }
    void ArrangeNative()
    {
        double gap = 12, right = 24;
        var width = Math.Clamp(Math.Floor((W - 2 * right - gap) / 2), 240, 388);
        double x2 = W - width - right;
        double x1 = Math.Max(0, x2 - gap - width);
        double[] next = [24, 24];
        int custom = 0;
        foreach (var z in layout.Zones)
        {
            int column = z.Id switch { "fav" or "apps" => 0, "inbox" or "dirs" or "tools" or "public" => 1, _ => custom++ % 2 };
            if (prefs.Dock.TryGetValue(z.Id, out var pos))
            {
                pos.Apply(z);
                ScalePosition(z, prefs.DockWidth, prefs.DockHeight);
            }
            else
            {
                z.YieldHome = null; z.ClosedSpan = null;
                z.InPlaceGrowth = z.FoldLift = z.FullHeight = 0;
                z.X = column == 0 ? x1 : x2;
                z.Y = next[column]; z.Width = width;
                z.Height = z.Id switch { CalendarId => CalendarHeight, ClockId => ClockHeight, "journal-zone" => JournalHeight, "fav" => 222, "apps" => 230, "inbox" => Math.Clamp(H * .34, 200, 325), "dirs" => 214, _ => 202 };
                if (z.Id == "apps") { z.UserFold = null; z.Closed = !EmptyFavourites; }
                if (z.Id == "fav" && DisplayItems(z).Count == 0) z.Height = 124;
                if (z.Y + z.Height > H - 20) z.Closed = true;
            }
            Clamp(z);
            if (ActiveZone(z)) next[column] = Math.Max(next[column], Area(z).Bottom + gap);
        }
        layout.W = W; layout.H = H;
        if (!prefs.ManualDock) ArrangeColumns(true);
    }
    void Embed()
    {
        if (!ready || hold || exiting || Embedded) return;
        if (HasIconSurface && !prefs.AutoCollect)
        {
            Flash(L("请在「桌面图标」中开启自动收纳，再嵌入桌面。"));
            return;
        }
        iconFailed=false; iconRetries=0;
        if (floating) Collect();
        layout.Hidden = false; selection.Clear();
        SaveNow(); panelLayout.Clear();
        foreach (var z in layout.Zones) panelLayout[z.Id] = Geometry.Of(z);
        try
        {
            shell = new ShellLayer(prefs.Monitor,!HasIconSurface); RefreshWallpaper();
            ArrangeNative(); alignLoadedEdges = true; Draw();
            if (shell == null) return;
            if (shell.Count == 0 && !layout.Zones.Any(ActiveZone)) { ReturnFromDesktop(); Show(); return; }
            if (shell.Count == 0 || !shell.Valid) throw new IOException(L("未找到可用的桌面分区。"));
            prefs.StartOnDesktop = true;
            Hide(); shellWatch.Start(); SaveNow();
        }
        catch (Exception e) { NativeFailure(e); }
    }
    void NativeFailure(Exception e)
    {
        ReturnFromDesktop(); Show();
        if (shot) throw new IOException(L("原生桌面失败"), e);
        Flash(L("桌面连接不可用，已返回面板。") + e.Message);
    }
    void SaveDesktopGeometry()
    {
        if (!Embedded) return;
        prefs.Dock = layout.Zones.ToDictionary(z => z.Id, Geometry.Of);
        prefs.DockWidth = W; prefs.DockHeight = H;
    }
    void ReturnFromDesktop()
    {
        SaveDesktopGeometry(); StopNative();
        prefs.StartOnDesktop = false;
        foreach (var z in layout.Zones) if (panelLayout.TryGetValue(z.Id, out var old)) old.Apply(z);
        panelLayout.Clear(); layout.W = W; layout.H = H; layout.Hidden = false;
        Fit(); Draw(); SaveNow();
    }
    void AddToDesktop(Zone z, Border border)
    {
        shell!.Set(z.Id, border, Area(z));
        border.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; if (selection.Count > 0) ClearSelection(); else Dispatcher.InvokeAsync(Reveal); }
            if (e.Key == Key.N && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) { e.Handled = true; QuickNote(); }
            if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; UndoGroup(); }
            if (e.Key == Key.L && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) { e.Handled = true; Restore(); }
            if (e.Key == Key.F && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) { e.Handled = true; Search(); }
        };
        border.PreviewMouseDown += (_, _) => { try { shell?.Move(z.Id, Area(z)); } catch { Dispatcher.InvokeAsync(Reconnect); } };
    }
    void NativeDrawingFinished()
    {
        if (shell == null) return;
        bool grouped = GroupedShortcuts;
        SyncIcons();
        if (grouped != GroupedShortcuts) Dispatcher.InvokeAsync(() => { if (!exiting && Embedded) Draw(true); });
        var keep=zones.Keys.Concat(systemEntries.Keys);
        shell.Retain(selectionBar == null ? keep : keep.Append(ActionsId));
        if (!shell.SetVisible(!HasIconSurface || iconsActive))
            throw new InvalidOperationException(L("无法定位桌面分区。"));
    }
}

namespace DeskZones;

sealed partial class Desktop
{
    // WPF owns the DragEventArgs constructor. Route events using the actual
    // FileDrop data format without moving the user's mouse or touching their desktop.
    static DragDropEffects RouteDrop(UIElement target, IDataObject data, RoutedEvent evt,
        DragDropEffects allowed = DragDropEffects.Link | DragDropEffects.Copy | DragDropEffects.Move)
    {
        var ctor = typeof(DragEventArgs).GetConstructors(System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance).Single(c => c.GetParameters().Length == 5);
        var e = (DragEventArgs)ctor.Invoke([data, DragDropKeyStates.LeftMouseButton, allowed, target, new Point(5, 5)]);
        e.RoutedEvent = evt; target.RaiseEvent(e);
        return e.Handled ? e.Effects : DragDropEffects.None;
    }
    async Task CheckDesktopDrops(Action<bool,string> check)
    {
        var fav = layout.Zones.Single(z => z.Id == "fav");
        var trayZone = layout.Zones.Single(z => z.Id == "inbox");
        foreach (var (key, title) in ColumnModes)
        {
            Reflow(key); await Task.Delay(130);
            check(layout.DesktopColumns == key && (key == "right" ? Area(trayZone).Right > W - 30 : fav.X < 30)
                && (key == "split" ? Area(trayZone).Right > W - 30 : Math.Abs(trayZone.X - Area(fav).Right) < 24)
                && shell!.At(fav.Id, Area(fav)) && shell.At(trayZone.Id, Area(trayZone)), "native layout: " + title);
            CaptureNative("columns-" + key);
        }
        check(layout.PanelColumns == "split" && store.Load<Workspace>("prior-workspace")?.Panel.DesktopColumns == "split", "independent panel layout and saved prior layout");
        var target = layout.Zones.Single(z => z.Id == "apps");
        if (!target.Closed) Fold(target);
        var host = zones[target.Id];
        string shortcut = Path.Combine(paths.Shared, "项目入口.lnk");
        string file = Path.Combine(paths.Desktop, "周报.txt");
        string folder = Path.Combine(paths.Desktop, "项目资料");
        File.WriteAllText(shortcut, "test shortcut"); File.WriteAllText(file, "sample"); Directory.CreateDirectory(folder);
        var data = new DataObject(DataFormats.FileDrop, new[] { file, shortcut, folder, file });
        var header = Descendants<Grid>(host).First();
        check(RouteDrop(header, data, DragDrop.PreviewDragEnterEvent) == DragDropEffects.Link, "native title accepts desktop files as references");
        await Task.Delay(150); CaptureNative("drop-ready");
        check(RouteDrop(header, data, DragDrop.PreviewDropEvent) == DragDropEffects.Link && target.Closed, "drop on collapsed title keeps closed state");
        await Task.Delay(650);
        check(target.Closed,"quick release cancels pending expansion");
        check(new[] { shortcut, file, folder }.All(path => Members(target).Count(e => Guard.Same(e.Path, path)) == 1), "public shortcut, desktop file and folder grouped once");
        var over=new DataObject(DataFormats.FileDrop,new[]{file});
        RouteDrop(zones[target.Id],over,DragDrop.PreviewDragEnterEvent);
        await Task.Delay(120);
        RouteDrop(zones[target.Id],over,DragDrop.PreviewDragLeaveEvent);
        await Task.Delay(650);
        check(target.Closed,"passing over a folded native zone does not open it");
        RouteDrop(zones[target.Id],over,DragDrop.PreviewDragEnterEvent);
        for(int i=0;i<20 && target.Closed;i++) await Task.Delay(55);
        check(!target.Closed && shell!.At(target.Id,Area(target)),"external file dwell opens native zone");
        await Task.Delay(240);
        var directory=Descendants<Border>(zones[target.Id]).First(t=>t.Tag is Action && t.DataContext is Entry e && e.Path==folder);
        check(RouteDrop(directory,over,DragDrop.PreviewDragOverEvent)!=DragDropEffects.None &&
            dropHint?.Contains("项目资料")==true,"newly exposed folder becomes target after spring opening");
        RouteDrop(zones[target.Id],over,DragDrop.PreviewDragLeaveEvent);
        check(!File.Exists(Path.Combine(folder,Path.GetFileName(file))) && File.Exists(file),"hovering alone transfers nothing");
        Fold(target);await Task.Delay(200);
        check(File.ReadAllText(file) == "sample" && File.Exists(shortcut) && Directory.Exists(folder) && archive.History().Count == 0, "source paths intact and no archive operation");
        var bad = new DataObject(DataFormats.FileDrop, new[] { file, Path.Combine(paths.Home, "outside.txt") });
        check(ReadDrop(target, bad, DragDropEffects.All) == null && ReadDrop(target, data, DragDropEffects.Move) == null,
            "unrelated paths and move-only sources rejected");
        var mapped = new Zone { Name = "映射", Root = folder };
        layout.Zones.Add(mapped);
        check(ReadDrop(mapped, data, DragDropEffects.Link) == null, "mapped zone rejects link-only payload");
        layout.Zones.Remove(mapped);
        var inbox = layout.Zones.Single(z => z.Id == "inbox");
        var firstTile = Descendants<Border>(zones[inbox.Id]).First(t => t.Tag is Action && t.DataContext is Entry);
        var one = new DataObject(DataFormats.FileDrop, new[] { file });
        check(RouteDrop(firstTile, one, DragDrop.PreviewDropEvent) == DragDropEffects.Link && Members(inbox).First().Path == file, "drop on existing icon inserts before it");
        check(RouteDrop(zones[target.Id], one, DragDrop.PreviewDropEvent, DragDropEffects.Copy) == DragDropEffects.Copy &&
            File.Exists(file) && Members(target).Any(e => e.Path == file), "copy-only shell payload groups without moving source");
        draggedKeys = [Entry.Identity(file)];
        try
        {
            check(RouteDrop(zones[inbox.Id], new DataObject(GroupDrag,"group"), DragDrop.PreviewDropEvent, DragDropEffects.Move) == DragDropEffects.Move &&
                Members(inbox).Any(e => e.Path == file), "internal reorder preserved");
        }
        finally { draggedKeys = null; }
        prefs.ManualDock = true;
        var origin = Area(target);
        var originalHeight = target.Height;
        var neighbor = Area(inbox);
        DragZone(target, origin, new Vector(-52, 50), true, false);
        check(target.Closed && target.Width == origin.Width - 52 && Area(target).Height == 42 && target.Height == originalHeight, "folded width changes independently of height");
        DragZone(target, Area(target), new Vector(15, 0), true, false, true);
        check(target.X == origin.Left + 15 && Area(target).Right == origin.Right - 52 && Area(inbox) == neighbor, "left resize keeps opposite edge and neighbouring column");
        Draw(); await Task.Delay(150);
        check(Descendants<Border>(zones[target.Id]).Count(n => n.Cursor == Cursors.SizeWE) == 2, "two visible folded resize handles");
        Exception? failure = null;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(async () =>
        {
            var d = Application.Current.Windows.OfType<Sheet>().Single();
            try
            {
                var fields = Descendants<TextBox>(d).ToArray();
                fields[0].Text = "310"; fields[1].Text = "245";
                await Task.Delay(130); Capture((FrameworkElement)d.Content, "folded-size");
                Descendants<Button>(d).Single(b => b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            catch (Exception ex) { failure = ex; d.Close(); }
        }));
        SizeDialog(target);
        if (failure != null) throw failure;
        check(target.Width == 310 && target.Height == 245 && target.Closed && Area(target).Height == 42, "size dialog presets height without expanding");
        var saved = store.Load<Prefs>("prefs")!.Dock[target.Id];
        check(saved.Width == 310 && saved.Height == 245 && saved.Closed, "folded geometry saved");
        Fold(target); await Task.Delay(200);
        check(target.Height == 245 && shell!.At(target.Id, Area(target)), "preset size applies on next native expansion");
        Fold(target); ToggleLocks();
        var locked = Area(target);
        DragZone(target, locked, new Vector(-30, 0), true, false);
        check(Area(target) == locked && !Descendants<Border>(zones[target.Id]).Any(n => n.Cursor == Cursors.SizeWE), "locked titles reject resize");
        ToggleLocks();
        var layoutBefore = Geometry.Of(target);
        prefs.GlassZones = false; Draw();
        check(Geometry.Of(target) == layoutBefore && zones[target.Id].Background.ToString() == B(Palette.Panel).ToString(), "classic style keeps geometry");
        prefs.GlassZones = true; target.Finish = "jade"; Draw(); SaveNow();
        check(zones[target.Id].Background.ToString() == B(Finish(Palette.Current, prefs.GlassStrength, "jade")).ToString() && store.Load<Layout>("layout")!.Zones.Single(z => z.Id == target.Id).Finish == "jade", "per-zone tint persists");
    }
}

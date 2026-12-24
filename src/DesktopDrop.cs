namespace DeskZones;

sealed partial class Desktop
{
    // DeskZones consumes its own marker first. Only Explorer performs a native drop;
    // never remove an original based on the effect returned by DoDragDrop.
    const string GroupDrag = "DeskZones.GroupSelection";
    string[]? draggedKeys;
    (Zone Zone,Entry File)? mappedDrag;
    string? dropHint;
    Zone? dragZone;
    DispatcherTimer? openOnDrag;

    // Both Shell-hosted and WPF drops share a single dwell target. Never retain
    // the OLE data object or a transfer request across a layout change.
    void DragOverZone(Zone? next,bool accepted=false)
    {
        if (next!=dragZone)
        {
            if (dragZone!=null && zones.GetValueOrDefault(dragZone.Id) is FrostPlate old)
                old.DragHover?.Invoke(false);
            openOnDrag?.Stop();
            openOnDrag=null;
            dragZone=next;
        }
        if (next==null) return;
        if (zones.GetValueOrDefault(next.Id) is not FrostPlate host) return;
        host.DragHover?.Invoke(true);
        if (!accepted || !next.Closed || next.Widget)
        {
            openOnDrag?.Stop();
            openOnDrag=null;
            return;
        }
        if (openOnDrag!=null) return;
        var timer=new DispatcherTimer(DispatcherPriority.Input) {Interval=TimeSpan.FromMilliseconds(550)};
        openOnDrag=timer;
        timer.Tick+=(_,_)=>{
            timer.Stop();
            if (openOnDrag!=timer || dragZone!=next || !next.Closed || hold || writeBlocked ||
                exiting || movingZone || layout.Hidden || !layout.Zones.Contains(next) ||
                zones.GetValueOrDefault(next.Id)!=host || !host.IsLoaded) return;
            Fold(next,duringDrop:true);
            if (!next.Closed && zones.GetValueOrDefault(next.Id) is FrostPlate expanded)
                expanded.DragHover?.Invoke(true);
        };
        timer.Start();
    }

    (DataObject Data,DragDropEffects Allowed) DragPayload(Entry[] items)
    {
        var data=new DataObject(GroupDrag,"group");
        if (items.Length==0 || items.Any(e=>e.Source=="演示" || e.Shortcut!=null || e.ArchiveItem!=null ||
            !Path.IsPathFullyQualified(e.Path) || Guard.Under(e.Path,paths.Home) ||
            demo && !Guard.Under(e.Path,Path.GetDirectoryName(paths.Desktop)!)))
            return (data,DragDropEffects.Move);
        var allowed=DragDropEffects.Copy;
        if (items.All(CanRemoveOriginal)) allowed|=DragDropEffects.Move;
        data.SetData(DataFormats.FileDrop,items.Select(f=>f.Path).ToArray(),false);
        data.SetData("Preferred DropEffect",new MemoryStream(BitConverter.GetBytes((int)DragDropEffects.Copy)),false);
        return (data,allowed);
    }

    static FrameworkElement? DropElement(DependencyObject? hit,Border zone)
    {
        for (; hit is Visual && hit!=zone;hit=VisualTreeHelper.GetParent(hit))
        {
            if (hit is Button {Tag:TabHit} tab) return tab;
            if (hit is Border {Tag:Action,DataContext:Entry} tile) return tile;
        }
        return null;
    }

    void BeginGroupDrag(FrameworkElement tile, string[]? keys = null, Zone? from=null, Entry? mapped=null)
    {
        if (draggedKeys!=null || hold || writeBlocked || exiting) return;
        var files=keys ?? selection.ToArray();
        if (files.Length==0 || mapped!=null && (from==null || !CurrentMapping(from,mapped))) return;
        var layer=shell;
        var view=layer?.Parent ?? ShellLayer.FindDesktop();
        var list=IconLease.DesktopList();
        var first=mapped ?? tile.DataContext as Entry ?? GroupItems().FirstOrDefault(e=>files.Contains(e.Key));
        if (first==null) return;
        var items=mapped!=null ? [mapped] : GroupItems().Where(e=>files.Contains(e.Key)).ToArray();
        if (items.Length!=files.Length) return;
        var (data,allowed)=DragPayload(items);
        Point? desktopPoint=null;
        bool onDesktop=false;
        Zone? target=null;
        FrameworkElement? landing=null;
        DropPlan? plan=null;
        bool explorer=false;
        var ghost=new DragPreview(this,first,files.Length,from);
        Zone? lastHover=null;
        FrameworkElement? lastElement=null;
        DropPlan? hoverPlan=null;
        bool OverDesktop(out Point? point)
        {
            point=null;
            return (mapped!=null || items.All(e=>e.IsZoneLink) || iconsActive) && layer==shell &&
                ShellLayer.DesktopTarget(view,list,layer,out point);
        }
        Zone? OverZone(out FrameworkElement? element)
        {
            element=null;
            if (layer==null || layer!=shell) return null;
            var hit=layer.DragHit();
            if (hit.Host==null || !zones.TryGetValue(hit.Host,out var border)) return null;
            var zone=layout.Zones.FirstOrDefault(z=>z.Id==hit.Host && !z.Widget);
            if (zone==null) return null;
            var local=new Point(hit.Local.X-zone.X,hit.Local.Y-zone.Y);
            element=DropElement(border.InputHitTest(local) as DependencyObject,border);
            return zone;
        }
        void Feedback(object sender,GiveFeedbackEventArgs e)
        {
            var hovered=OverZone(out var element);
            bool desk=hovered==null && OverDesktop(out _);
            if (hovered!=lastHover || element!=lastElement)
            {
                lastHover=hovered;lastElement=element;
                hoverPlan=hovered==null ? null : ReadDrop(hovered,data,allowed,element);
            }
            if (layer!=null) DragOverZone(hovered,hoverPlan!=null);
            if (!desk && hovered==null && ShellLayer.SurfaceUnderCursor()==ShellLayer.DropSurface.Explorer)
            {
                ghost.Follow((e.Effects & DragDropEffects.Move)!=0 ? L("移动到资源管理器") :
                    (e.Effects & DragDropEffects.Copy)!=0 ? L("复制到资源管理器") : null);
                return;
            }
            ghost.Follow(desk ? L("放到桌面") : hoverPlan!=null ? TargetLabel(hovered!,hoverPlan) :
                hovered!=null && mapped!=null ? DropReason(hovered) : dropHint);
            if (hoverPlan==null && !desk) return;
            e.UseDefaultCursors=false;
            Mouse.SetCursor(Cursors.Arrow);
            e.Handled=true;
        }
        void Released(object sender,QueryContinueDragEventArgs e)
        {
            const DragDropKeyStates buttons=DragDropKeyStates.LeftMouseButton|DragDropKeyStates.RightMouseButton|DragDropKeyStates.MiddleMouseButton;
            if (e.EscapePressed) { e.Action=DragAction.Cancel; e.Handled=true; return; }
            if ((e.KeyStates & buttons)!=0) { ghost.Follow(); return; }
            if (layer!=shell || view!=ShellLayer.FindDesktop()) { e.Action=DragAction.Cancel; e.Handled=true; return; }
            target=OverZone(out landing);
            plan=target==null ? null : ReadDrop(target,data,allowed,landing);
            onDesktop=target==null && OverDesktop(out desktopPoint);
            // Embedded zones are child HWNDs of Explorer. Consume all such releases,
            // even invalid ones, so they cannot fall through to a Shell file operation.
            if (onDesktop || target!=null) { e.Action=DragAction.Cancel;e.Handled=true;return; }
            var surface=ShellLayer.SurfaceUnderCursor();
            if (surface==ShellLayer.DropSurface.App) return;
            explorer=surface==ShellLayer.DropSurface.Explorer && !demo && !hold && !exiting &&
                data.GetDataPresent(DataFormats.FileDrop,false) && (mapped==null || CurrentMapping(from!,mapped));
            e.Action=explorer ? DragAction.Drop : DragAction.Cancel;
            e.Handled=true;
        }
        draggedKeys=files;
        mappedDrag=mapped!=null ? (from!,mapped) : null;
        tile.PreviewQueryContinueDrag+=Released;
        tile.PreviewGiveFeedback+=Feedback;
        try { DragDrop.DoDragDrop(tile,data,allowed); }
        catch (COMException) { Flash(L("未能开始拖动，请重试。"));return; }
        finally
        {
            DragOverZone(null);
            draggedKeys=null; mappedDrag=null;dropHint=null;
            tile.PreviewQueryContinueDrag-=Released;
            tile.PreviewGiveFeedback-=Feedback;
            ghost.Dispose();
        }
        if (layer!=shell || exiting) return;
        if (explorer) { Schedule(true);return; }
        if (onDesktop)
        {
            if (mapped!=null) _=DropMapped(from!,mapped,desktopPoint);
            else if (items.All(e=>e.IsZoneLink))
                _=RunTransfer(new(items.Select(e=>e.Path).ToArray(),paths.Desktop,null,null,items,true,desktopPoint));
            else if (items.Any(e=>e.IsZoneLink)) Flash(L("请将分区入口与桌面文件分开拖出"));
            else if (desktopPoint is Point at) PlaceOnDesktop(files,at);
            return;
        }
        if (plan==null || target==null || !zones.TryGetValue(target.Id,out var border)) return;
        AcceptDrop(target,plan,plan.Request==null ? BeforeTile(landing,border,target) : null);
    }

    void PlaceOnDesktop(string[] keys, Point point)
    {
        if (shell==null || !iconsActive || hold || movingZone || writeBlocked || exiting || layout.Hidden) return;
        var chosen = keys.ToHashSet();
        var files = desktop.Where(f=>chosen.Contains(f.Key) && !f.Mapped && f.Shortcut==null && f.Source!="演示").ToList();
        if (files.Count==0 || files.Count!=chosen.Count || !new Rect(0,0,W,H).Contains(point)) return;
        var occupied = layout.Zones.Where(z=>zones.ContainsKey(z.Id)).Select(Area).ToList();
        occupied.AddRange(systemEntries.Values.Where(i=>i.Face.Tag is not ReturnedIcon r || !chosen.Contains(r.File.Key)).Select(i=>i.Bounds));
        if (occupied.Any(b=>b.Contains(point))) return;
        var prior = files.ToDictionary(f=>f.Key,f=>layout.Items.GetValueOrDefault(f.Key));
        var after = new Dictionary<string,Placement>();
        var cell = LooseCell(point);
        foreach (var file in files)
        {
            var fit = PlacementRules.Place(cell.Bounds,W,H,occupied,false);
            if (fit == null) { Flash(L("桌面空间不足，未更改分组")); return; }
            var area = fit.Value;
            occupied.Add(area);
            after[file.Key] = new(OnDesktop,0,new(area.X+area.Width/2,area.Y+cell.IconSize/2d));
        }
        var source = layout.Zones.FirstOrDefault(z=>files.Any(f=>Group(f)==z.Id));
        foreach (var (key,item) in after) layout.Items[key]=item;
        lastGroup = (source,null,prior,after);
        selection.Clear(); anchorZone = anchorItem = null;
        ArrangeAfterEdit(); Draw(); SaveNow();
        if (!writeBlocked) Flash(F("已将 {0} 项放回桌面，文件位置未变   Ctrl+Z",files.Count),true);
    }

    bool CanGroupPath(string file) => Path.IsPathFullyQualified(file) && !file.StartsWith('\\') &&
        !Guard.Under(file,paths.Home) && !Guard.Under(paths.Home,file) && !Guard.Under(paths.Desktop,file) &&
        (!demo || Guard.Under(file,Path.GetDirectoryName(paths.Desktop)!));

    sealed record DropPlan(DragDropEffects Effect, string[] Keys, string[]? Files,TransferRequest? Request=null,
        bool HomeTab=false,FolderLanding? ReturnTo=null);
    DropPlan? ReadDrop(Zone zone, IDataObject data, DragDropEffects allowed,FrameworkElement? element=null)
    {
        if (zone.Widget || hold || writeBlocked || movingZone || exiting || !layout.Zones.Contains(zone)) return null;
        try
        {
            var landing=FolderTarget(zone,element);
            bool homeTab=zone.HasHome && element is Button {Tag:TabHit {Index:0}};
            if (landing==null && zone.Portal && !homeTab) return null;
            if (draggedKeys is { Length: > 0 } keys && data.GetDataPresent(GroupDrag, false))
            {
                bool move=allowed.HasFlag(DragDropEffects.Move);
                var action=move ? DragDropEffects.Move : DragDropEffects.Copy;
                if (!allowed.HasFlag(action)) return null;
                if (landing==null)
                {
                    if (mappedDrag is not { } drag) return new(action,keys,null,HomeTab:homeTab);
                    if (!CurrentMapping(drag.Zone,drag.File) || !CanGroupPath(drag.File.Path)) return null;
                    return new(allowed.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy : action,keys,[drag.File.Path],HomeTab:homeTab);
                }
                var items=mappedDrag is { } source ? [source.File] : GroupItems().Where(f=>keys.Contains(f.Key)).ToArray();
                if (items.Length!=keys.Length || items.Any(f=>f.Source=="演示" || f.Shortcut!=null)) return null;
                // A reference already points into this folder. Returning it edits the layout only.
                if (items.All(f=>f.IsZoneLink && InOriginalFolder(f.Path,landing)))
                    return StillTargets(zone,landing) ? new(action,keys,null,ReturnTo:landing) : null;
                return FolderPlan(zone,landing,items.Select(f=>f.Path).ToArray(),action,move,items,mappedDrag?.Zone);
            }

            var effect = allowed.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link :
                allowed.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy : DragDropEffects.None;
            if (effect == DragDropEffects.None || !data.GetDataPresent(DataFormats.FileDrop, false) ||
                data.GetData(DataFormats.FileDrop, false) is not string[] { Length: > 0 } dropped) return null;
            var files = new List<string>();
            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in dropped)
            {
                if (string.IsNullOrWhiteSpace(raw) || !Path.IsPathFullyQualified(raw)) return null;
                string file = Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
                string dir = Path.GetDirectoryName(file) ?? "";
                if (dir.Length == 0 || (landing==null && !CanGroupPath(file))) return null;
                if (unique.Add(file)) files.Add(file);
            }
            if (landing!=null)
                return allowed.HasFlag(DragDropEffects.Copy) ?
                    FolderPlan(zone,landing,files.ToArray(),DragDropEffects.Copy,allowed.HasFlag(DragDropEffects.Move)) : null;
            return new(effect, files.Select(Entry.Identity).ToArray(), files.ToArray(),HomeTab:homeTab);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException or COMException or InvalidOperationException or UnauthorizedAccessException)
        { return null; }
    }

    bool InOriginalFolder(string path,FolderLanding landing) =>
        CanGroupPath(path) && Guard.Same(Path.GetDirectoryName(path) ?? "",landing.Path);

    bool ReturnLinks(Zone zone,FolderLanding landing,string[] keys)
    {
        if (movingZone || !StillTargets(zone,landing)) return false;
        var prior=new Dictionary<string,Placement?>();
        foreach (var key in keys)
        {
            if (layout.Items.GetValueOrDefault(key) is not {Link:{ } link} place ||
                !InOriginalFolder(link.Path,landing) ||
                !(link.Folder ? Directory.Exists(link.Path) : File.Exists(link.Path)))
            {
                Flash(L("有项目不可用，未更改分组"));
                return false;
            }
            prior[key]=place;
        }
        foreach (var key in prior.Keys) layout.Items.Remove(key);
        lastGroup=(zone,null,prior,[]);
        selection.Clear();anchorZone=anchorItem=null;
        ArrangeAfterEdit();Draw();SaveNow();
        if (zone.Portal || landing.TabId!=null) Schedule(true,landing.Path);
        if (!writeBlocked) Flash(F("已移除 {0} 个入口，原件仍在「{1}」   Ctrl+Z",prior.Count,FolderName(landing.Path)),true);
        return true;
    }

    bool AcceptDrop(Zone z, DropPlan plan, string? before)
    {
        if (z.Widget || hold || writeBlocked || exiting || !layout.Zones.Contains(z)) return false;
        if (plan.ReturnTo is { } folder) return ReturnLinks(z,folder,plan.Keys);
        if (plan.Request is { } request)
        {
            if (request.Target!=z || !ValidRoute(request)) return false;
            Dispatcher.InvokeAsync(()=>RunTransfer(request));
            return true;
        }
        if (z.Portal && !(plan.HomeTab && z.HasHome)) return false;
        var links=new Dictionary<string,ZoneLink>();
        if (plan.Files != null)
        {
            // Explorer may deliver a just-created file before FileSystemWatcher has fired.
            // Revalidate every item before changing any placement.
            var known = desktop.Select(e => e.Key).ToHashSet();
            List<Entry> additions = [];
            foreach (string file in plan.Files)
            {
                var info = new FileInfo(file);
                if (!CanGroupPath(file)) return false;
                string source = Guard.Same(info.DirectoryName ?? "", paths.Desktop) ? "个人桌面" :
                    Guard.Same(info.DirectoryName ?? "",paths.Shared) ? "公共桌面" : "分区入口";
                var item = Entry.FromDisk(info, source, false);
                if (item == null) { Flash(L("有项目不可用，未更改分组")); return false; }
                if (item.IsZoneLink) links[item.Key]=new(item.Path,item.Folder,item.Time);
                else if (known.Add(item.Key)) additions.Add(item);
            }
            desktop.AddRange(additions);
            if (additions.Count != 0) Schedule(true);
            if (before != null && plan.Keys.Contains(before)) before = null;
        }
        if (before != null && plan.Keys.Contains(before)) return false;
        if (z.Portal) ShowTab(z,0);
        Place(plan.Keys,z,before,links);
        return true;
    }

    static string TargetLabel(Zone zone,DropPlan plan) => plan.ReturnTo is { } folder ?
        F("放回「{0}」 · 仅移除入口",FolderName(folder.Path)) : plan.Request is { } request ?
        F("放入「{0}」",FolderName(request.Destination)) : F("加入「{0}」",zone.Caption);
    static string DropReason(Zone zone) => zone.Portal
        ? L("请选择其他目标文件夹")
        : L("请拖入本地文件或文件夹");

    string? BeforeTile(DependencyObject? hit, Border border, Zone zone)
    {
        for (; hit is Visual && hit != border; hit = VisualTreeHelper.GetParent(hit))
            if (hit is Border { Tag: Action, DataContext: Entry entry })
                return entry.Shortcut == null ? entry.Key : Members(zone).FirstOrDefault()?.Key;
        return null;
    }

    void WireDrop(Zone zone, Border border, Grid header)
    {
        var ink=(border as FrostPlate)?.CaptionInk ?? B(ZoneText);
        var hint=T("",14,ZoneText,true);hint.Foreground=ink;
        var heading=header.Children[0];
        hint.TextAlignment = TextAlignment.Center; hint.Margin = Pad(10, 0);
        var banner = Card(hint,"00000000",10);
        banner.Margin = new(3); banner.Visibility = Visibility.Collapsed;
        banner.IsHitTestVisible = false;
        header.Children.Add(banner);
        border.AllowDrop = true;
        DropPlan? hovering = null;
        FrameworkElement? highlighted=null;
        Brush? oldBorder=null;
        Thickness oldThickness=default;
        FrameworkElement? UnderPointer(DragEventArgs e)
        {
            return DropElement(e.OriginalSource as DependencyObject,border) ??
                DropElement(border.InputHitTest(e.GetPosition(border)) as DependencyObject,border);
        }
        void Clear()
        {
            if (highlighted is Button tab) { tab.BorderBrush=oldBorder;tab.BorderThickness=oldThickness; }
            if (highlighted is Border { Tag: Action color }) color();
            highlighted=null;dropHint=null;
            hovering = null;
            border.BorderBrush=B(Edge);heading.Opacity=1;
            banner.Visibility = Visibility.Collapsed;
            ApplyOpacity(border, border.IsMouseOver);
        }
        void Enter(object sender, DragEventArgs e)
        {
            var element=UnderPointer(e);
            Clear();
            highlighted=element;
            if (element is Button button) { oldBorder=button.BorderBrush;oldThickness=button.BorderThickness; }
            hovering = ReadDrop(zone,e.Data,e.AllowedEffects,element);
            DragOverZone(zone,hovering!=null);
            if (hovering != null)
            {
                dropHint=TargetLabel(zone,hovering);
                border.BorderBrush=ink;
                hint.Text = hovering.ReturnTo!=null ? dropHint :
                    hovering.Request!=null ? dropHint+"  ·  "+F("{0} 项",hovering.Keys.Length) :
                    F("加入「{0}」 · {1} 项，原位置不变", zone.Caption, hovering.Keys.Length);
                if (element is Button tab) { tab.BorderBrush=ink;tab.BorderThickness=new(2); }
                if (element is Border folder && (hovering.Request!=null || hovering.ReturnTo!=null))
                {
                    folder.BorderBrush=ink;
                }
                if (!zone.HasTabs) { heading.Opacity=0;banner.Visibility=Visibility.Visible; }
                ApplyOpacity(border, true);
            }
            else
            {
                if (mappedDrag!=null) dropHint=DropReason(zone);
                if (!zone.HasTabs && !hold && !movingZone && !writeBlocked)
                {
                    hint.Text = DropReason(zone);
                    heading.Opacity=0;
                    banner.Visibility = Visibility.Visible;
                    ApplyOpacity(border, true);
                }
            }
            e.Effects = hovering?.Effect ?? DragDropEffects.None; e.Handled = true;
        }
        border.PreviewDragEnter += Enter;
        border.PreviewDragOver += (_, e) =>
        {
            if (UnderPointer(e)!=highlighted) { Enter(border,e);return; }
            e.Effects = hovering == null ? DragDropEffects.None : hovering.Effect & e.AllowedEffects;
            e.Handled = true;
        };
        void Leave()
        {
            if (dragZone==zone && zones.GetValueOrDefault(zone.Id)==border) DragOverZone(null);
        }
        border.PreviewDragLeave += (_, e) => { Leave(); Clear(); e.Handled = true; };
        border.Unloaded+=(_,_)=>Leave();
        border.PreviewDrop += (_, e) =>
        {
            Leave();
            var element=UnderPointer(e);
            Clear(); e.Effects = DragDropEffects.None; e.Handled = true;
            var plan = ReadDrop(zone,e.Data,e.AllowedEffects,element);
            if (plan == null) return;
            string? before = plan.Request==null ? BeforeTile(element,border,zone) : null;
            try { if (AcceptDrop(zone, plan, before)) e.Effects = plan.Effect; }
            catch (Exception ex) { Flash(L("未能加入分区：") + Archive.Describe(ex)); }
        };
    }
}

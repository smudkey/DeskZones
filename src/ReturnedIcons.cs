namespace DeskZones;

sealed partial class Desktop
{
    // Entries projected at their Explorer coordinates are not files created on disk.
    // Keep the paths out of window titles, and reuse hosts across redraws.
    sealed record ReturnedIcon(string Host, Entry File, Rect Bounds, int Size);
    readonly Dictionary<string, ReturnedIcon> returned = new(StringComparer.OrdinalIgnoreCase);
    Dictionary<string,IconSpot>? shellSpots;
    IntPtr spotSource;
    bool readingSpots, missingSpots;
    int spotSize = 48;
    bool NeedPositions => desktop.Any(e => Group(e) == OnDesktop && layout.Items.GetValueOrDefault(e.Key)?.DropAt == null) ||
        !HasFavorites && SystemEntry.All.Any(s => s.InGroup(prefs));

    void InvalidateSpots()
    {
        if (demo || shot) return;
        shellSpots = null;
        spotSource = IntPtr.Zero;
    }

    async void ReadSpots()
    {
        if (readingSpots || demo || shot || shell == null) return;
        var source = spotSource = IconLease.DesktopList();
        readingSpots = true;
        Dictionary<string,IconSpot> spots;
        try
        {
            await Task.Yield();
            spots = await Task.Run(() => DesktopPositions.Read(source)).WaitAsync(TimeSpan.FromSeconds(4));
            if (Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\Shell\Bags\1\Desktop",
                "IconSize",48) is int size) spotSize = Math.Clamp(size,16,256);
        }
        catch { spots = new(StringComparer.OrdinalIgnoreCase); }
        readingSpots = false;
        if (exiting || shell == null) return;
        if (source == spotSource && source == IconLease.DesktopList()) shellSpots = spots;
        if (NeedPositions) Draw(true);
    }

    // Only collect coordinates when the current workspace actually needs them.
    void PrepareReturns()
    {
        missingSpots = false;
        if (shell == null || !EligibleForReturns ||
            HasFavorites && !desktop.Any(e=>Group(e)==OnDesktop))
        {
            returned.Clear();
            return;
        }
        if (!demo && !shot && spotSource != IconLease.DesktopList()) InvalidateSpots();
        if (shellSpots == null && NeedPositions) ReadSpots();
        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(Entry entry, (Rect rect,int size) cell)
        {
            if (!keep.Add(entry.Key)) return;
            var (rect,size) = cell;
            var id = returned.TryGetValue(entry.Key, out var old) ? old.Host : "returned-" + Guid.NewGuid().ToString("N");
            returned[entry.Key] = new(id,entry,rect,size);
        }
        var loose = new List<(Entry File,Placement Location)>();
        foreach (var e in desktop.Where(e=>Group(e)==OnDesktop))
        {
            if (layout.Items.TryGetValue(e.Key,out var location) && (location.DropAt != null || location.NewItem))
                loose.Add((e,location));
            else if (shellSpots != null && shellSpots.TryGetValue(e.Path,out var spot)) Add(e,shell.IconBounds(spot,spotSize));
            else missingSpots = true;
        }
        if (!HasFavorites)
        {
            if (shellSpots == null && NeedPositions) missingSpots = true;
            foreach (var s in SystemEntry.All.Where(s => s.InGroup(prefs)))
            {
                string key = s.Id switch
                {
                    "computer" => "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}",
                    "bin" => "::{645FF040-5081-101B-9F08-00AA002F954E}",
                    "documents" => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "network" => "::{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}",
                    "user" => "::{59031A47-3F72-44A7-89C5-5595FE6B30EE}",
                    "control" => "::{26EE0668-A00A-44D7-9371-BEB064C98683}",
                    _ => ""
                };
                if (shellSpots != null && shellSpots.TryGetValue(key,out var spot))
                    Add(s.AsEntry(),shell.IconBounds(spot,spotSize));
            }
        }
        if (loose.Count > 0)
        {
            // Windows can publish a file before it has Explorer coordinates. Use a free
            // cell meanwhile, without moving a zone or releasing the hidden icon list.
            var occupied = layout.Zones.Where(ActiveZone).Select(Area).ToList();
            occupied.AddRange(keep.Select(key=>returned[key].Bounds));
            foreach (var (file,location) in loose.OrderBy(i=>i.Location.DropAt==null))
            {
                var cell = LooseCell(new Point(48,34));
                if (location.DropAt is { } p) cell = LooseCell(new Point(p.X,p.Y));
                else if (shellSpots != null && shellSpots.TryGetValue(file.Path,out var spot))
                    cell = shell.IconBounds(spot,spotSize);
                var fit = PlacementRules.Place(cell.Bounds,W,H,occupied,false);
                if (fit == null) { missingSpots = true; break; }
                occupied.Add(fit.Value);
                Add(file,(fit.Value,cell.IconSize));
            }
        }
        foreach (var id in returned.Keys.Where(k=>!keep.Contains(k)).ToArray()) returned.Remove(id);
    }
    (Rect Bounds,int IconSize) LooseCell(Point center)
    {
        int size = Math.Clamp(spotSize,24,96), width = Math.Max(78,size+16);
        return (new Rect(Math.Round(center.X-width/2d),Math.Round(center.Y-size/2d),width,size+37),size);
    }
    bool EligibleForReturns => prefs.AutoCollect && !originalsPaused && !layout.Hidden && !iconFailed && HasIconSurface;
    Border ReturnedFace(ReturnedIcon icon)
    {
        var file = icon.File;
        var title = T(file.Label,12,"FFFFFF");
        title.TextAlignment = TextAlignment.Center;
        title.TextWrapping = TextWrapping.Wrap; title.MaxHeight = 34; title.Margin = new(1,2,1,0);
        var body = Col(file.Shortcut?.Picture(icon.Size,"FFFFFF") ?? Icons.Get(file,icon.Size),IconCaption(title));
        body.VerticalAlignment = VerticalAlignment.Top;
        var face = Card(body,"01000000",4);
        face.Width = icon.Bounds.Width; face.Height = icon.Bounds.Height;
        face.Focusable = true; face.Tag = icon; face.ClipToBounds = true;
        face.ToolTip = file.Shortcut == null ? file.Path : file.Name;
        System.Windows.Automation.AutomationProperties.SetName(face,file.Label);
        face.MouseEnter+=(_,_)=>{
            title.TextDecorations=TextDecorations.Underline;
            if (file.Shortcut!=null && !shot && !previewOnly && activeMenu==null) ShellMenuHost.Warm();
        };
        face.MouseLeave+=(_,_)=>title.TextDecorations=null;
        void MenuForIcon(bool keyboard=false)
        {
            if (file.Shortcut!=null) { FileMenu(face,file,null,keyboard); return; }
            Menu(face,(L("打开"),()=>OpenEntry(file)),(L("打开所在位置"),()=>Locate(file.Path)),
                (L("加入分区（不移动文件）…"),()=>AssignGroup(face,[file.Key])),
                (file.App ? L("回收快捷方式…") : L("移到回收站…"),()=>DeleteIcon(file,null)));
        }
        Point? start = null;
        face.MouseLeftButtonDown += (_,e)=>
        {
            e.Handled = true; face.Focus();
            start = null;
            if (e.ClickCount == 2) Try(()=>OpenEntry(file));
            else if (file.Shortcut == null) { start = e.GetPosition(face); face.CaptureMouse(); }
        };
        face.MouseLeftButtonUp += (_,_)=> { start=null; face.ReleaseMouseCapture(); };
        face.LostMouseCapture += (_,_)=>start=null;
        face.MouseMove += (_,e)=>
        {
            if (start == null || e.LeftButton != MouseButtonState.Pressed || (start.Value-e.GetPosition(face)).Length<6) return;
            start=null; face.ReleaseMouseCapture(); BeginGroupDrag(face,[file.Key]);
        };
        face.MouseRightButtonUp += (_,e)=>{e.Handled=true;MenuForIcon();};
        face.KeyDown += (_,e)=>
        {
            if(e.Key==Key.Enter) { e.Handled=true; Try(()=>OpenEntry(file)); }
            if(e.Key is Key.Apps or Key.F10) { e.Handled=true; if (!e.IsRepeat) MenuForIcon(true); }
            if(e.Key==Key.Z && Keyboard.Modifiers==ModifierKeys.Control) { e.Handled=true; UndoGroup(); }
        };
        return face;
    }
}

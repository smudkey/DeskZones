namespace DeskZones;

sealed record SystemEntry(string Id, string Title, string FolderId, string ShellName, string Glyph)
{
    internal static readonly string[] DefaultGroup = ["computer", "bin", "documents"];
    internal bool InGroup(Prefs settings) => settings.GroupIcons.Contains(Id) && !settings.KeepIcons.Contains(Id);
    internal static readonly SystemEntry[] All = [
        new("computer","此电脑","0AC0837C-BBF8-452A-850D-79D08E667CA7","MyComputerFolder","\uE7F4"),
        new("bin","回收站","B7534046-3ECB-4C18-BE4E-64CD4CB7D6AC","RecycleBinFolder","\uE74D"),
        new("documents","我的文档","FDD39AD0-238F-46AF-ADB4-6C85480369C7","Personal","\uE8A5"),
        new("user","用户文件","F3CE0F7C-4901-4ACC-8648-D5D44B04EF8F","UsersFilesFolder","\uE77B"),
        new("network","网络","D20BEEC4-5CA8-4905-AE3B-BF251EA09B53","NetworkPlacesFolder","\uE968"),
        new("control","控制面板","82A74AEB-AEB4-465C-A014-D097EE346D63","ControlPanelFolder","\uE713"),
        new("downloads","下载","374DE290-123F-4565-9164-39C4925E467B","Downloads","\uE896")
    ];
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct FileInfo
    {
        public IntPtr Icon; public int Index; public uint Attr;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string Type;
    }
    [DllImport("shell32.dll")] static extern int SHGetKnownFolderIDList(ref Guid folder, uint flags, IntPtr token, out IntPtr pidl);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfoW(IntPtr pidl, uint attr, out FileInfo info, uint size, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    internal Entry AsEntry()=>new("shell:"+ShellName,"Shell",false,DateTime.MinValue) {Shortcut=this,Name=L(Title)};
    internal bool TryGetIdList(out IntPtr pidl)
    {
        Guid folder=new(FolderId);
        const uint dontVerify=0x4000;
        return SHGetKnownFolderIDList(ref folder,dontVerify,0,out pidl)==0 && pidl!=0;
    }
    internal FrameworkElement Picture(int size, string fallback)
    {
        var image=Icons.Get(AsEntry(),size);
        var glyph=G(Glyph,size,fallback);
        var host=new Grid { Width=size,Height=size };
        host.Children.Add(glyph);host.Children.Add(image);
        glyph.SetBinding(UIElement.VisibilityProperty,new System.Windows.Data.Binding("Source")
            {Source=image,Converter=new IconFallbackVisibility()});
        return host;
    }
    sealed class IconFallbackVisibility : System.Windows.Data.IValueConverter
    {
        public object Convert(object value,Type type,object parameter,System.Globalization.CultureInfo culture)=>
            value==null ? Visibility.Visible : Visibility.Collapsed;
        public object ConvertBack(object value,Type type,object parameter,System.Globalization.CultureInfo culture)=>System.Windows.Data.Binding.DoNothing;
    }
    internal BitmapSource? FallbackIcon()
    {
        BitmapSource? bitmap=null;
        {
            if (TryGetIdList(out var pidl))
            {
                try
                {
                    if (SHGetFileInfoW(pidl, 0, out var result, (uint)Marshal.SizeOf<FileInfo>(), 0x108) != 0 && result.Icon != 0)
                    {
                        try
                        {
                            bitmap = Imaging.CreateBitmapSourceFromHIcon(result.Icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                            bitmap.Freeze();
                        }
                        finally { DestroyIcon(result.Icon); }
                    }
                }
                finally { Marshal.FreeCoTaskMem(pidl); }
            }
        }
        return bitmap;
    }
    internal void Open()
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = false };
        info.ArgumentList.Add("shell:" + ShellName);
        Process.Start(info);
    }
    internal string Key => "system-entry-" + Id;
}

sealed partial class Desktop
{
    // Shell items belong to the view, never to the desktop file catalog or archive.
    bool GroupedShortcuts => prefs.AutoCollect && (!shot || sampleIconList != 0) &&
        (!Embedded || !originalsPaused && !iconFailed) && SystemEntry.All.Any(s => s.InGroup(prefs));
    List<Entry> DisplayItems(Zone zone)
    {
        var items = Members(zone);
        if (zone.Id == "fav" && !zone.Portal && GroupedShortcuts)
            items.InsertRange(0,SystemEntry.All.Where(s=>s.InGroup(prefs)).Select(s=>s.AsEntry()));
        return items;
    }
    readonly Dictionary<string, (Border Face, Rect Bounds)> systemEntries = [];
    (string Name,Action Action)[] SystemActions(SystemEntry item)
    {
        var actions=new List<(string,Action)> { (L("桌面图标设置"),DesktopIconSettings) };
        if (iconsActive) actions.Add((L("临时显示原图标"),ToggleOriginals));
        actions.Add((L("从 DeskZones 移除…"),()=>RemoveSystemIcon(item)));
        return actions.ToArray();
    }

    void RemoveSystemIcon(SystemEntry item)
    {
        if (!ConfirmIconDelete(F("从 DeskZones 移除「{0}」入口？不会删除文件或清空回收站，可在桌面图标设置中恢复。", L(item.Title)))) return;
        prefs.GroupIcons.Remove(item.Id);
        prefs.KeepIcons.Remove(item.Id);
        RefreshIconChoices();
    }
    Border EntryFace(SystemEntry item)
    {
        var title = T(L(item.Title), 13, "FFFFFF");
        title.TextAlignment = TextAlignment.Center;
        title.Margin = new(1, 5, 1, 1);
        var body = Col(item.Picture(38, "FFFFFF"), IconCaption(title));
        body.VerticalAlignment = VerticalAlignment.Center;
        var face = Card(body, "01000000", 5);
        face.Width = 86; face.Height = 76; face.Focusable = true;
        System.Windows.Automation.AutomationProperties.SetName(face, L(item.Title));
        face.MouseEnter+=(_,_)=>{
            title.TextDecorations=TextDecorations.Underline;
            if (!shot && !previewOnly && activeMenu==null) ShellMenuHost.Warm();
        };
        face.MouseLeave+=(_,_)=>title.TextDecorations=null;
        face.MouseLeftButtonDown += (_, e) => { e.Handled = true; face.Focus(); if (e.ClickCount == 2) Try(item.Open); };
        face.MouseRightButtonUp += (_, e) => { e.Handled = true; FileMenu(face,item.AsEntry(),null); };
        face.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; Try(item.Open); }
            if (e.Key is Key.Apps or Key.F10) { e.Handled=true; if (!e.IsRepeat) FileMenu(face,item.AsEntry(),null,true); }
        };
        return face;
    }
    internal static List<Rect> EntryPositions(double width, double height, List<Rect> occupied, int count)
    {
        var result = new List<Rect>();
        for (double x = 6; x + 86 <= width && result.Count < count; x += 92)
            for (double y = 6; y + 76 <= height && result.Count < count; y += 82)
            {
                var cell = new Rect(x, y, 86, 76);
                if (occupied.All(r => !cell.IntersectsWith(r))) result.Add(cell);
            }
        return result;
    }
    bool PlaceSystemEntries()
    {
        if (shell == null) return false;
        var chosen = SystemEntry.All.Where(x => prefs.KeepIcons.Contains(x.Id) ||
            !HasFavorites && x.InGroup(prefs) && !returned.ContainsKey(Entry.Identity("shell:"+x.ShellName))).ToList();
        var occupied = layout.Zones.Where(z => zones.ContainsKey(z.Id)).Select(Area).ToList();
        if (selectionBar != null) occupied.Add(barBounds);
        occupied.AddRange(returned.Values.Select(icon=>icon.Bounds));
        var cells = EntryPositions(W, H, occupied, chosen.Count);
        if (cells.Count != chosen.Count) return false;
        var next = new Dictionary<string, (Border Face, Rect Bounds)>();
        for (int i = 0; i < chosen.Count; i++)
        {
            var item = chosen[i];
            var face = systemEntries.TryGetValue(item.Key, out var existing) ? existing.Face : EntryFace(item);
            if (existing.Face == null || existing.Bounds != cells[i]) shell.Set(item.Key, face, cells[i]);
            next.Add(item.Key, (face, cells[i]));
        }
        foreach (var icon in returned.Values)
        {
            if (!systemEntries.TryGetValue(icon.Host, out var previous) || !Equals(previous.Face.Tag,icon))
            {
                var face = ReturnedFace(icon);
                shell.Set(icon.Host, face, icon.Bounds);
                next.Add(icon.Host,(face, icon.Bounds));
            }
            else next.Add(icon.Host,previous);
        }
        systemEntries.Clear();
        foreach (var pair in next) systemEntries.Add(pair.Key, pair.Value);
        return true;
    }
}

namespace DeskZones;

sealed record Entry(string Path, string Source, bool Folder, DateTime Time, bool Mapped = false)
{
    static readonly byte[] Initials = Load();
    static byte[] Load()
    {
        using var f = typeof(Entry).Assembly.GetManifestResourceStream("DeskZones.initials.bin")!; var b = new byte[0xa000 - 0x4e00]; f.ReadExactly(b); return b;
    }
    public static string Identity(string s) => s.ToUpperInvariant();
    public SystemEntry? Shortcut { get; init; }
    public ArchivedFile? ArchiveItem { get; init; }
    public string Key { get; } = Identity(Path);
    public bool IsZoneLink => !Mapped && Source=="分区入口";
    public string Name { get; init; } = System.IO.Path.GetFileName(Path);
    public string Ext => System.IO.Path.GetExtension(Path).ToLowerInvariant();
    public bool App => !Folder && Ext is ".lnk" or ".url" or ".appref-ms";
    public string Label => Source == "演示" ? Name switch
    {
        "notepad.exe" => L("记事本"),
        "calc.exe" => L("计算器"),
        "charmap.exe" => L("字符映射表"),
        "mspaint.exe" => L("画图"),
        "control.exe" => L("控制面板"),
        "magnify.exe" => L("放大镜"),
        "cmd.exe" => L("命令提示符"),
        "taskmgr.exe" => L("任务管理器"),
        "SnippingTool.exe" => L("截图工具"),
        "mstsc.exe" => L("远程桌面"),
        _ => Name
    } : App ? System.IO.Path.GetFileNameWithoutExtension(Name) : Name;
    public string Default => App ? "apps" : Folder ? "dirs" : Ext is ".exe" or ".bat" or ".cmd" or ".msi" or ".ps1" or ".com" or ".vbs" ? "tools" : Source == "公共桌面" ? "public" : "inbox";
    public string Letters { get; } = string.Concat(System.IO.Path.GetFileName(Path).Select(c => c >= 0x4e00 && c < 0xa000 ? (char)Initials[c - 0x4e00] : c));
    public int Rank(string q, Prefs p) => Label.Equals(q, StringComparison.OrdinalIgnoreCase) ? 0 : Label.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 1 : (Label.Contains(q, StringComparison.OrdinalIgnoreCase) || Name.Contains(q, StringComparison.OrdinalIgnoreCase)) ? 2 : Letters.Contains(q, StringComparison.OrdinalIgnoreCase) || p.Aliases.GetValueOrDefault(Key, "").Contains(q, StringComparison.OrdinalIgnoreCase) ? 3 : -1;
    public static List<Entry> Read(string path, string source, bool mapped)
    {
        List<Entry> list = []; if (string.IsNullOrEmpty(path)) return list;
        foreach (var i in new DirectoryInfo(path).EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = mapped }))
            if (FromDisk(i, source, mapped) is Entry item) list.Add(item);
        return list;
    }
    public static Entry? FromDisk(FileSystemInfo i, string source, bool mapped)
    {
        if (mapped && (i.Name.StartsWith("~$") || i.Extension.ToLowerInvariant() is ".tmp" or ".crdownload" or ".part" or ".download")) return null;
        try
        {
            var flags = i.Attributes;
            if ((flags & (FileAttributes.Hidden | FileAttributes.System)) != 0) return null;
            return new(i.FullName, source, (flags & FileAttributes.Directory) != 0, i.LastWriteTimeUtc, mapped);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
sealed class Icons
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SH
    {
        public IntPtr Icon; public int Index; public uint Attr;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Display;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string Type;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfoW(string file, uint attr, out SH info, int size, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    [DllImport("ole32.dll")] static extern int OleInitialize(IntPtr reserved);
    static readonly System.Collections.Concurrent.BlockingCollection<Action> work = new(300);
    static readonly Dictionary<string, BitmapSource> images = [];
    static readonly Dictionary<string, List<WeakReference<ShellImage>>> pending = [];
    static readonly Queue<string> keys = [];
    static long bytes;
    static Icons()
    {
        var t = new Thread(() => { OleInitialize(0); foreach (var action in work.GetConsumingEnumerable()) try { action(); } catch { } });
        t.IsBackground = true; t.SetApartmentState(ApartmentState.STA); t.Start();
    }
    sealed class ShellImage : Image
    {
        internal string? Requested;
        internal Action? Reload;
        protected override void OnDpiChanged(DpiScale oldDpi,DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi,newDpi);
            if (IsLoaded) Dispatcher.InvokeAsync(()=>Reload?.Invoke(),DispatcherPriority.Loaded);
        }
    }
    public static Image Get(Entry e, int size)
    {
        var img = new ShellImage { Width=size,Height=size,Stretch=Stretch.Uniform,SnapsToDevicePixels=true,UseLayoutRounding=true };
        RenderOptions.SetBitmapScalingMode(img,BitmapScalingMode.HighQuality);
        void Request()
        {
            if (!img.IsLoaded || PresentationSource.FromVisual(img)==null) return;
            var span=img.PointToScreen(new Point(size,0))-img.PointToScreen(new Point());
            int pixels=Math.Clamp((int)Math.Round(span.Length),16,512);
            var key=e.Key+"|"+e.Time.Ticks+"|"+pixels;
            if (img.Requested==key && img.Source!=null) return;
            img.Requested=key;
            if (images.TryGetValue(key, out var icon)) { img.Source = icon; return; }
            if (pending.TryGetValue(key, out var l)) { l.Add(new(img)); return; }
            pending[key] = [new(img)];
            if (!work.TryAdd(() =>
            {
                BitmapSource? b = null;
                try
                {
                    try { b=ShellPictures.Load(e,pixels); }
                    catch (Exception ex) when (ex is COMException or IOException or ArgumentException or UnauthorizedAccessException or NotSupportedException) { }
                    if (b==null && e.Shortcut!=null) b=e.Shortcut.FallbackIcon();
                    if (b==null && SHGetFileInfoW(e.Path, 0, out var info, Marshal.SizeOf<SH>(), 0x100) != 0 && info.Icon != 0) try
                        {
                            b = Imaging.CreateBitmapSourceFromHIcon(info.Icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); b.Freeze();
                        }
                        finally { DestroyIcon(info.Icon); }
                }
                finally
                {
                    img.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                    {
                        if (!pending.Remove(key, out var list) || b == null) return;
                        images[key] = b; keys.Enqueue(key); bytes += (long)b.PixelWidth * b.PixelHeight * 4;
                        while (bytes > 16 * 1024 * 1024 || keys.Count > 1000) { var old = images[keys.Peek()]; bytes -= (long)old.PixelWidth * old.PixelHeight * 4; images.Remove(keys.Dequeue()); }
                        foreach (var weak in list) if (weak.TryGetTarget(out var v) && v.Requested==key) v.Source = b;
                    }));
                }
            })) pending.Remove(key);
        }
        img.Reload=Request;
        img.Loaded+=(_,_)=>Request();
        return img;
    }
}

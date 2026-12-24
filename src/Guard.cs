using Microsoft.Win32.SafeHandles;


namespace DeskZones;

record Stamp(uint Volume, ulong Id, long Size, long Modified, long Created);
static class Guard
{
    public static readonly string[] Types = [".txt", ".docx", ".pptx", ".xlsx", ".pdf", ".jpg", ".png", ".jpeg", ".zip", ".rar", ".7z"];
    [StructLayout(LayoutKind.Sequential)]
    struct Info
    {
        public uint attr, cl, ch, al, ah, ml, mh, vol, sh, sl, links, hi, lo;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle h, out Info info);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle handle, int type, byte[] buf, uint size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern uint GetFileAttributesW(string name);
    const uint unsafeAttr = 0x400 | 0x1000 | 0x40000 | 0x400000;
    public static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    public static bool Under(string p, string root) => root.Length > 0 && (Same(p, root) || p.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
    public static bool ValidPart(string s)=>ValidPart(s,128);
    public static bool ValidPart(string s,int maxLength)
    {
        if (s.Length==0 || s.Length>maxLength || s != s.Trim() || s.EndsWith('.') || s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
        return !System.Text.RegularExpressions.Regex.IsMatch(s.Split('.')[0].TrimEnd(), @"^(CON|AUX|NUL|PRN|COM[0-9¹²³]|LPT[0-9¹²³]|CONIN\$|CONOUT\$)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }
    public static bool Relative(string s) => s.Length > 0 && s.Split('\\', '/').All(ValidPart);
    public static void Check(bool value, string err) { if (!value) throw new IOException(err); }
    public static bool Exists(string path)
    {
        if (GetFileAttributesW(path) != uint.MaxValue) return true;
        if (Marshal.GetLastWin32Error() is 2 or 3) return false; throw new IOException("无法检查路径权限");
    }
    static readonly Lazy<string[]> Clouds = new(() =>
    {
        List<string> roots = [];
        foreach (var k in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" }) if (Environment.GetEnvironmentVariable(k) is string s) roots.Add(s);
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\SyncRootManager");
        if (key != null) foreach (var k in key.GetSubKeyNames())
        {
            using var sub = key.OpenSubKey(k + @"\UserSyncRoots"); if (sub == null) continue;
            foreach (var n in sub.GetValueNames()) if (sub.GetValue(n) is string r) roots.Add(r);
        }
        return roots.ToArray();
    });
    static void Local(string path)
    {
        Check(Path.IsPathFullyQualified(path) && path.Length < 248 && !path.StartsWith('\\') && Same(Path.GetFullPath(path), path), "仅支持规范的本地路径（少于 248 字符）");
        var d = new DriveInfo(Path.GetPathRoot(path)!);
        Check(d.DriveType == DriveType.Fixed && d.DriveFormat == "NTFS", "仅支持本机固定 NTFS 磁盘");
        Check(!Clouds.Value.Any(c => Under(path, c)), "同步目录仅可分组");
    }
    public static void Root(Paths p, string root)
    {
        Local(p.Desktop); Local(root);
        Check(Same(Path.GetPathRoot(p.Desktop)!, Path.GetPathRoot(root)!), "请选择与桌面同盘的文件夹");
        Check(!Under(root, p.Desktop) && !Under(root, p.Shared) && !Under(root, p.Home) && !Under(root, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)) && !Under(root, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)) && !Under(root, Environment.GetFolderPath(Environment.SpecialFolder.Windows)), "选择桌面与应用数据之外的目录");
        Check(!Under(p.Desktop, root) && !Under(p.Shared, root) && !Under(p.Home, root), "请使用独立的归档目录");
    }
    static SafeFileHandle Handle(string path, uint access, uint share, bool dir)
    {
        var h = CreateFileW(path, access, share, 0, 3, 0x00200000u | (dir ? 0x02000000u : 0), 0);
        if (h.IsInvalid) { var code = Marshal.GetLastWin32Error(); h.Dispose(); throw new IOException(code switch { 2 or 3 => "文件或目录不存在", 32 or 33 => "文件被占用", 5 => "无操作权限", _ => "无法打开项目 (" + code + ")" }); }
        return h;
    }
    static Info Read(SafeFileHandle h)
    {
        Check(GetFileInformationByHandle(h, out var n), "无法验证文件身份");
        Check((n.attr & unsafeAttr) == 0, "不处理链接或云文件"); return n;
    }
    static Stamp Identity(SafeFileHandle h)
    {
        var n = Read(h);
        Check(n.links == 1 && (n.attr & 0x117) == 0 && (n.hi != 0 || n.lo != 0), "不处理多链接、只读、隐藏、系统或无法识别的文件");
        return new(n.vol, ((ulong)n.hi << 32) | n.lo, ((long)n.sh << 32) | n.sl, ((long)n.mh << 32) | n.ml, ((long)n.ch << 32) | n.cl);
    }
    public static Stamp RecycleStamp(Entry entry)
    {
        const string unsupported = "此项目不支持安全回收，请在资源管理器中检查。";
        Check(entry.Shortcut == null && entry.ArchiveItem == null && ValidPart(entry.Name), unsupported);
        Local(entry.Path);
        return ItemStamp(entry,unsupported);
    }
    public static Stamp ItemStamp(Entry entry, string unsupported)
    {
        // Reject links both at the target and in any parent of a mapped folder.
        for (var dir = Directory.GetParent(entry.Path); dir != null; dir = dir.Parent)
            Check((dir.Attributes & FileAttributes.ReparsePoint) == 0, unsupported);
        using var h = Handle(entry.Path, 0x80, 7, entry.Folder);
        var n = Read(h);
        Check((n.attr & 6) == 0 && ((n.attr & 16) != 0) == entry.Folder && (n.hi != 0 || n.lo != 0), unsupported);
        var stamp = new Stamp(n.vol, ((ulong)n.hi << 32) | n.lo, ((long)n.sh << 32) | n.sl,
            ((long)n.mh << 32) | n.ml, ((long)n.ch << 32) | n.cl);
        Check(stamp.Modified == entry.Time.ToFileTimeUtc(), "文件已变化，请刷新后重试。");
        return stamp;
    }
    public static (uint Volume, ulong Id) FolderIdentity(string path)
    {
        for (var dir=new DirectoryInfo(path);dir!=null;dir=dir.Parent)
            Check((dir.Attributes & FileAttributes.ReparsePoint)==0,"不处理链接或云文件");
        using var h=Handle(path,0x80,7,true);
        var n=Read(h);
        Check((n.attr & 16)!=0 && (n.hi!=0 || n.lo!=0),"目标已变化");
        return (n.vol,((ulong)n.hi<<32)|n.lo);
    }
    public static Stamp Stat(string path)
    {
        using var h = Handle(path, 0x80, 7, false); return Identity(h);
    }
    // Hold each directory against renaming during the operation, and refuse junctions.
    sealed class Chain : IDisposable
    {
        readonly List<SafeFileHandle> dirs = [];
        public string Last = "";
        public SafeFileHandle Tail => dirs[^1];

        public string Lock(string folder, bool create, bool allowMissing = false)
        {
            Local(folder);
            var cur = Path.GetPathRoot(folder)!; var key = new StringBuilder();
            foreach (var part in folder[cur.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
            {
                Check(ValidPart(part), "目录名无效");
                cur = Path.Combine(cur, part);
                if (!Exists(cur))
                {
                    if (allowMissing) break;
                    Check(create, "原目录不存在"); Directory.CreateDirectory(cur);
                }
                var dir = Handle(cur, 0x80, 3, true); dirs.Add(dir); var n = Read(dir);
                Check((n.attr & 16) != 0, "目标不是目录"); key.Append($"{n.vol}.{n.hi}.{n.lo}/"); Last = cur;
            }
            Check(dirs.Count > 0, "请选择已有父目录"); return key.ToString();
        }
        public void Dispose() { foreach (var d in dirs) d.Dispose(); }
    }
    public static (Stamp, string) Inspect(Paths p, string src, string dst, string root, bool undo, bool execute, Stamp? expected = null, string? dirKey = null, Action? intent = null)
    {
        var original = undo ? dst : src; var archived = undo ? src : dst;
        Check(undo || !Path.GetFileName(original).StartsWith("~$", StringComparison.Ordinal), "临时文件仅可分组");
        Check(Same(Path.GetDirectoryName(original) ?? "", p.Desktop) && ValidPart(Path.GetFileName(original)) && Types.Contains(Path.GetExtension(original).ToLowerInvariant()), "仅支持个人桌面上的文档、图片、压缩包");
        Root(p, root);
        Check(Under(archived, root) && Path.GetFileName(src) == Path.GetFileName(dst) && Relative(Path.GetRelativePath(root, archived)), "归档路径无效");
        Local(src); Local(dst);
        using var from = new Chain(); var sourceKey = from.Lock(Path.GetDirectoryName(src)!, false);
        using var to = new Chain(); var folder = Path.GetDirectoryName(dst)!;
        var targetKey = to.Lock(folder, false, !undo);
        var key = sourceKey + ":" + targetKey;
        if (dirKey != null) Check(key.StartsWith(dirKey, StringComparison.Ordinal), "父目录已变化");
        using var h = Handle(src, 0x10080, 1, false);
        var st = Identity(h); Check(st.Volume == Read(to.Tail).vol, "不是同一磁盘");
        if (expected != null) Check(st == expected, "原文件已变化");
        Check(!Exists(dst), "目标已有同名文件");
        using (var probe = Handle(to.Last, Same(to.Last, folder) ? 2u : 4u, 7, true)) { }
        if (!execute) return (st, key);
        intent!();
        using var full = new Chain();
        var finalKey = full.Lock(folder, !undo);
        Check(finalKey.StartsWith(targetKey, StringComparison.Ordinal) && !Exists(dst), "目标已变化");
        var name = Encoding.Unicode.GetBytes(dst);
        byte[] buf = new byte[20 + name.Length + 4]; // x64 FILE_RENAME_INFO, ReplaceIfExists = FALSE.
        BitConverter.GetBytes(name.Length).CopyTo(buf, 16); name.CopyTo(buf, 20);
        if (!SetFileInformationByHandle(h, 3, buf, (uint)buf.Length)) throw new IOException("移动失败，系统错误 " + Marshal.GetLastWin32Error());
        Check(Identity(h) == st, "移动后需复核");
        return (st, key);
    }
}


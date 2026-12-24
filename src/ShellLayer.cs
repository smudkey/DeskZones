namespace DeskZones;

// Each zone owns one small child HWND. Never reparent the Explorer view or edit its settings.
internal sealed class ShellLayer : IDisposable
{
    const int Child = 0x40000000, Siblings = 0x04000000, ClipChildren = 0x02000000;
    const uint ShowWindow=0x40, HideWindow=0x80, NoFocus=0x10|0x200;
    [StructLayout(LayoutKind.Sequential)] internal struct XY { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] internal struct Bounds { public int left, top, right, bottom; }
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern IntPtr GetParent(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Bounds rect);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr parent, ref XY point);
    [DllImport("user32.dll")] internal static extern bool GetCursorPos(out XY p);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(XY point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,uint kind);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassNameW(IntPtr hwnd,StringBuilder name,int length);
    [DllImport("user32.dll")] static extern IntPtr ChildWindowFromPointEx(IntPtr parent, XY point, uint flags);
    internal static IntPtr FindDesktop() => RecoveryCore.DesktopView();
    internal enum DropSurface { Other, App, Explorer }
    internal static DropSurface SurfaceUnderCursor()
    {
        if (!GetCursorPos(out var p)) return DropSurface.Other;
        var top=GetAncestor(WindowFromPoint(p),2); // GA_ROOT, including File Explorer's tab host
        if (top==0) return DropSurface.Other;
        if (HwndSource.FromHwnd(top)!=null) return DropSurface.App;
        var name=new StringBuilder(64);
        GetClassNameW(top,name,name.Capacity);
        return name.ToString() is "CabinetWClass" or "ExploreWClass" ? DropSurface.Explorer : DropSurface.Other;
    }
    readonly Dictionary<string, HwndSource> cells = [];
    internal readonly IntPtr Parent;
    readonly XY origin;
    public readonly double Scale;
    public readonly double Width, Height;
    readonly DisplayTarget target;
    bool visible, retryVisibility;
    public ShellLayer(string device,bool initiallyVisible=true)
    {
        visible=initiallyVisible;
        Parent = FindDesktop();
        if (Parent == 0) throw new InvalidOperationException(L("没有找到可用的 Windows 桌面。"));
        target = DisplayTarget.Choose(DisplayTarget.Screens(), device);
        origin = new XY { x = target.X, y = target.Y };
        if (!ScreenToClient(Parent, ref origin)) throw new InvalidOperationException(L("无法确定桌面位置。"));
        Scale = target.Scale;
        if (Scale <= 0) throw new InvalidOperationException(L("无法读取桌面缩放。"));
        Width = target.Width / Scale; Height = target.Height / Scale;
    }
    internal (Rect Bounds, int IconSize) IconBounds(IconSpot spot, int size)
    {
        // IFolderView returns the top-left of the icon, not the label or the grid cell.
        int pixels = Math.Clamp((int)Math.Round(size * Scale), 1, Math.Min(spot.Width,spot.Height));
        int left = spot.X - (spot.Width - pixels) / 2;
        return (new Rect((left-target.X)/Scale,(spot.Y-target.Y)/Scale,spot.Width/Scale,
            Math.Min(spot.Height,pixels+Math.Ceiling(37*Scale))/Scale),Math.Max(1,(int)Math.Round(pixels/Scale)));
    }
    public bool Valid => Parent != 0 && Parent == FindDesktop() && cells.Values.All(s => !s.IsDisposed && IsWindow(s.Handle) && GetParent(s.Handle) == Parent);
    internal static bool DesktopTarget(IntPtr view, IntPtr list, ShellLayer? layer, out Point? local)
    {
        local = null;
        if (view==0 || !GetCursorPos(out var p)) return false;
        var hit = WindowFromPoint(p);
        if (hit==0 || (hit!=view && hit!=list && hit!=GetParent(view))) return false;
        if (layer==null) return true;
        var pt = layer.LocalPoint(p);
        if (!new Rect(0,0,layer.Width,layer.Height).Contains(pt)) return false;
        local = pt;
        return true;
    }
    Point LocalPoint(XY p) => new((p.x-target.X)/Scale,(p.y-target.Y)/Scale);
    internal (string? Host, Point Local) DragHit()
    {
        if (!GetCursorPos(out var p)) return default;
        var local = LocalPoint(p);
        var hit = WindowFromPoint(p);
        // On some Explorer builds the wallpaper host receives hits through the
        // transparent desktop view while its list of original icons is hidden.
        if (hit!=0 && (hit==Parent || hit==GetParent(Parent)) &&
            local.X >= 0 && local.Y >= 0 && local.X < Width && local.Y < Height)
            return ("",local);
        if (hit != 0 && GetParent(hit)==Parent)
            foreach (var (id,source) in cells)
                if (!source.IsDisposed && source.Handle==hit) return (id,local);
        return default;
    }
    internal int Count => cells.Count;
    internal IntPtr[] Handles => cells.Values.Select(s => s.Handle).ToArray();
    public void Set(string id, UIElement root, Rect area)
    {
        if (!cells.TryGetValue(id, out var source))
        {
            var param = new HwndSourceParameters("DeskZones.Zone." + id)
            {
                ParentWindow = Parent,
                WindowStyle = Child | Siblings | ClipChildren,
                ExtendedWindowStyle = 0x80,
                UsesPerPixelTransparency = true,
                Width = 1,
                Height = 1,
                PositionX = origin.x,
                PositionY = origin.y,
                TreatAsInputRoot = true
            };
            source = new HwndSource(param);
            cells.Add(id, source); source.SizeToContent = SizeToContent.Manual;
            source.CompositionTarget.BackgroundColor = Colors.Transparent;
        }
        if (source.IsDisposed || GetParent(source.Handle) != Parent || (GetWindowLongW(source.Handle, -16) & Child) == 0)
            throw new InvalidOperationException(L("桌面分区没有成功挂接。"));
        var ratio = Scale / source.CompositionTarget.TransformToDevice.M11;
        if (root is FrameworkElement element && Math.Abs(ratio - 1) > .001)
            element.LayoutTransform = new ScaleTransform(ratio, ratio);
        if (source.RootVisual != root) source.RootVisual = root;
        Move(id, area);
    }
    public void Move(string id, Rect area)
    {
        var hwnd = cells[id].Handle;
        var px = target.Pixels(area);
        if (!SetWindowPos(hwnd, 0, origin.x + (int)px.X - target.X, origin.y + (int)px.Y - target.Y, (int)px.Width, (int)px.Height,
            NoFocus | (visible ? ShowWindow : HideWindow)))
            throw new InvalidOperationException(L("无法定位桌面分区。"));
    }
    // Hide the HWNDs, not just their content: an invisible zone must not
    // intercept clicks intended for Windows icons. Keep all layout geometry.
    internal bool SetVisible(bool show)
    {
        if (visible==show && !retryVisibility) return true;
        visible=show;
        bool ok=true;
        foreach (var source in cells.Values.ToArray())
        {
            if (source.IsDisposed) continue;
            if (!SetWindowPos(source.Handle,0,0,0,0,0,RecoveryCore.Preserve | (show ? ShowWindow : HideWindow)))
                ok=false;
        }
        retryVisibility=!ok;
        return ok;
    }
    internal bool At(string id, Rect area)
    {
        if (!GetWindowRect(cells[id].Handle, out var r)) return false;
        var corner = new XY { x = r.left, y = r.top };
        int px(double n) => (int)Math.Round(n * Scale);
        return ScreenToClient(Parent, ref corner) && corner.x == origin.x + px(area.X) && corner.y == origin.y + px(area.Y)
            && r.right - r.left == px(area.Width) && r.bottom - r.top == px(area.Height);
    }
    public bool Hits(string id)
    {
        var h = cells[id].Handle;
        if (!GetWindowRect(h, out var r) || !IsWindowVisible(h)) return false;
        var pt = new XY { x = (r.left + r.right) / 2, y = r.top + 15 };
        return ScreenToClient(Parent, ref pt) && ChildWindowFromPointEx(Parent, pt, 7) == h;
    }
    public string Verify(string id)
    {
        var h = cells[id].Handle;
        GetWindowRect(h, out var r);
        return $"parent={GetParent(h)}, style=0x{GetWindowLongW(h, -16):X}, visible={IsWindowVisible(h)}, hit={Hits(id)}, position={r.left},{r.top}, size={r.right - r.left}x{r.bottom - r.top}";
    }
    public void Retain(IEnumerable<string> active)
    {
        foreach (var id in cells.Keys.Except(active).ToList())
        {
            var old = cells[id]; cells.Remove(id);
            if (!old.IsDisposed) { old.RootVisual = null; old.Dispose(); }
        }
    }
    public void Dispose() => Retain(Array.Empty<string>());
}

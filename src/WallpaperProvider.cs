namespace DeskZones;

internal static class WallpaperProvider
{
    [StructLayout(LayoutKind.Sequential)] struct Bounds { public int Left, Top, Right, Bottom; }
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
        uint GetMonitorDevicePathCount();
        Bounds GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor);
        void SetBackgroundColor(uint color);
        uint GetBackgroundColor();
        void SetPosition(int position);
        int GetPosition();
    }
    internal static (BitmapSource, Stretch)? Load(System.Drawing.Rectangle screen)
    {
        var type = Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD"),true)!;
        var provider = (IDesktopWallpaper)Activator.CreateInstance(type)!;
        try
        {
            var position = provider.GetPosition();
            if (position is not (2 or 3 or 4)) return null;
            uint count = provider.GetMonitorDevicePathCount();
            for (uint i = 0; i < count; i++)
            {
                var id = provider.GetMonitorDevicePathAt(i);
                var rect = provider.GetMonitorRECT(id);
                if (rect.Left != screen.Left || rect.Top != screen.Top || rect.Right != screen.Right || rect.Bottom != screen.Bottom) continue;
                var file = provider.GetWallpaper(id);
                if (string.IsNullOrEmpty(file) || !File.Exists(file)) return null;
                return (Desktop.ReadPhoto(file, 1024), position switch { 2 => Stretch.Fill, 3 => Stretch.Uniform, _ => Stretch.UniformToFill });
            }
            return null;
        }
        finally { Marshal.ReleaseComObject(provider); }
    }
}

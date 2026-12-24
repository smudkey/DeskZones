namespace DeskZones;

// Runs on the existing Shell STA worker. Let Explorer select the appropriate
// icon resource (or photo thumbnail) for the final physical display size.
static class ShellPictures
{
    [ComImport,Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(System.Drawing.Size size,uint flags,out IntPtr bitmap);
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory factory);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr bitmap);

    internal static BitmapSource? Load(Entry entry,int pixels)
    {
        const uint IconOnly=4, CacheOnly=16;
        var iid=typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(entry.Path,0,ref iid,out var factory)<0 || factory==null) return null;
        try
        {
            uint flags=IconOnly;
            if (!entry.Folder && entry.Ext is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".webp" or ".gif")
            {
                flags=entry.Path.StartsWith(Path.DirectorySeparatorChar) ||
                    (File.GetAttributes(entry.Path) & (FileAttributes.Offline|FileAttributes.ReparsePoint))!=0
                    ? CacheOnly : 0;
            }
            if (factory.GetImage(new(pixels,pixels),flags,out var handle)<0 || handle==0) return null;
            try
            {
                var bitmap=Imaging.CreateBitmapSourceFromHBitmap(handle,0,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                bitmap.Freeze();
                return bitmap;
            }
            finally { DeleteObject(handle); }
        }
        finally { Marshal.ReleaseComObject(factory); }
    }
}

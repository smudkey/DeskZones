using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace DeskZones;

// Read only. Explorer keeps its own icon layout, including while its list is hidden.
internal readonly record struct IconSpot(int X, int Y, int Width, int Height);
internal static class DesktopPositions
{
    [StructLayout(LayoutKind.Sequential)] struct Point { internal int X, Y; }
    [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    interface IShellWindows
    {
        void Count(); void Item(); void NewEnum(); void Register(); void RegisterPending();
        void Revoke(); void OnNavigate(); void OnActivated();
        void FindWindowSW([MarshalAs(UnmanagedType.Struct)] ref object location,
            [MarshalAs(UnmanagedType.Struct)] ref object root, int windowClass, out int hwnd,
            int options, [MarshalAs(UnmanagedType.IDispatch)] out object window);
    }
    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IProvider
    {
        void QueryService(ref Guid service, ref Guid iid, out IBrowser browser);
    }
    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IBrowser
    {
        void GetWindow(); void ContextSensitiveHelp(); void InsertMenusSB(); void SetMenuSB();
        void RemoveMenusSB(); void SetStatusTextSB(); void EnableModelessSB(); void TranslateAcceleratorSB();
        void BrowseObject(); void GetViewStateStream(); void GetControlWindow(); void SendControlMsg();
        void QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object view);
    }
    [ComImport, Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFolderView
    {
        void GetCurrentViewMode(); void SetCurrentViewMode(); void GetFolder();
        void Item(int index, out IntPtr pidl);
        void ItemCount(uint flags, out int count);
        void Items(); void GetSelectionMarkedItem(); void GetFocusedItem();
        void GetItemPosition(IntPtr pidl, out Point pos);
        void GetSpacing(out Point spacing);
    }
    [DllImport("shell32.dll")] static extern int SHGetNameFromIDList(IntPtr item, uint form, out IntPtr text);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window, ref Point point);
    internal static string? Name(IntPtr pidl,uint form)
    {
        if (SHGetNameFromIDList(pidl,form,out var text) < 0 || text == IntPtr.Zero) return null;
        try { return Marshal.PtrToStringUni(text); }
        finally { Marshal.FreeCoTaskMem(text); }
    }
    internal static Dictionary<string,IconSpot> Read(IntPtr list)
    {
        var result = new Dictionary<string,IconSpot>(StringComparer.OrdinalIgnoreCase);
        var cls = Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"),true)!;
        var windows = (IShellWindows)Activator.CreateInstance(cls)!;
        object? window = null, view = null;
        IBrowser? browser = null;
        try
        {
            object loc = 0, root = null!;
            windows.FindWindowSW(ref loc,ref root,8,out _,1,out window);
            var sid = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
            var iid = typeof(IBrowser).GUID;
            ((IProvider)window).QueryService(ref sid,ref iid,out browser);
            browser.QueryActiveShellView(out view);
            var folder=(IFolderView)view;
            folder.ItemCount(2,out var count);
            folder.GetSpacing(out var size);
            if(size.X<=0 || size.Y<=0) return result;
            for(int i=0;i<count;i++)
            {
                IntPtr pidl = IntPtr.Zero;
                try
                {
                    folder.Item(i,out pidl);
                    if (pidl == IntPtr.Zero) continue;
                    var name=Name(pidl,0x80058000) ?? Name(pidl,0x80028000);
                    if(string.IsNullOrEmpty(name)) continue;
                    folder.GetItemPosition(pidl,out var pos);
                    if(ClientToScreen(list,ref pos))
                        result[name]=new(pos.X,pos.Y,size.X,size.Y);
                }
                catch(COMException) { /* A desktop change invalidated this item. */ }
                finally { if(pidl!=IntPtr.Zero) Marshal.FreeCoTaskMem(pidl); }
            }
            return result;
        }
        finally
        {
            if(view!=null) Marshal.ReleaseComObject(view);
            if(browser!=null) Marshal.ReleaseComObject(browser);
            if(window!=null) Marshal.ReleaseComObject(window);
            Marshal.ReleaseComObject(windows);
        }
    }
}

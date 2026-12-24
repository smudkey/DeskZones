namespace DeskZones;

// Use the Shell's property sheets, including registered file-type extensions.
// Never launch a file or resolve a shortcut to its target.
static class FileProperties
{
    const uint SHOP_FILEPATH=2;
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern bool SHObjectProperties(IntPtr owner,uint type,string path,string? page);

    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
    internal static extern void SHParseDisplayName(string path,IntPtr context,out IntPtr pidl,uint attributes,IntPtr result);
    [DllImport("shell32.dll",PreserveSig=false)]
    static extern void SHCreateShellItemArrayFromIDLists(uint count,[In] IntPtr[] pidls,out IShellItemArray items);
    [DllImport("shell32.dll",PreserveSig=false)]
    static extern void SHMultiFileProperties(IntPtr data,uint flags);

    [ComImport,Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemArray
    {
        void BindToHandler(IntPtr context,ref Guid handler,ref Guid iid,out IntPtr data);
    }

    internal static void Verify(Entry[] files)
    {
        foreach (var file in files)
        {
            file.ArchiveItem?.Verify();
            Guard.Check(file.Folder ? Directory.Exists(file.Path) : File.Exists(file.Path),
                file.IsZoneLink ? L("原件不可用，请检查原路径或右键移除此入口。") : L("文件已变化，请刷新后重试。"));
        }
    }

    internal static void Show(IntPtr owner,Entry[] files)
    {
        Verify(files);
        if (files.Length==1)
        {
            Guard.Check(SHObjectProperties(owner,SHOP_FILEPATH,files[0].Path,null),L("无法打开 Windows 属性窗口。"));
            return;
        }

        // A selection may span the personal desktop, public desktop and zone
        // links. Absolute PIDLs preserve each item's actual parent directory.
        var ids=new IntPtr[files.Length];
        IShellItemArray? items=null;
        IntPtr data=0;
        try
        {
            for (int i=0;i<files.Length;i++) SHParseDisplayName(files[i].Path,0,out ids[i],0,0);
            SHCreateShellItemArrayFromIDLists((uint)ids.Length,ids,out items);
            Guid handler=new("B8C0BD9F-ED24-455C-83E6-D5390C4FE8C4"); // BHID_DataObject
            Guid iid=typeof(System.Runtime.InteropServices.ComTypes.IDataObject).GUID;
            items.BindToHandler(0,ref handler,ref iid,out data);
            SHMultiFileProperties(data,0);
        }
        catch (COMException ex) { throw new IOException(L("无法打开 Windows 属性窗口。"),ex); }
        finally
        {
            if (data!=0) Marshal.Release(data);
            if (items!=null) Marshal.ReleaseComObject(items);
            foreach (var id in ids) if (id!=0) Marshal.FreeCoTaskMem(id);
        }
    }
}

sealed partial class Desktop
{
    Entry[] FileSelection(Entry file) =>
        !file.Mapped && file.Shortcut==null && selection.Count>1 && selection.Contains(file.Key)
            ? [file,..Chosen().Where(f=>f.Key!=file.Key)] : [file];

    void ShowProperties(FrameworkElement tile,Entry file)
    {
        // An embedded zone is an Explorer child, not an owner for modal UI.
        var owner=Window.GetWindow(tile) is Window window ? new WindowInteropHelper(window).Handle : IntPtr.Zero;
        FileProperties.Show(owner,FileSelection(file));
    }

    static bool PropertiesKey(KeyEventArgs e)=>
        (e.Key==Key.System ? e.SystemKey : e.Key)==Key.Enter && Keyboard.Modifiers==ModifierKeys.Alt;
}

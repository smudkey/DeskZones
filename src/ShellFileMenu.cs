namespace DeskZones;

// The menu host owns both the Shell interfaces and their window on one STA.
static class ShellFileMenu
{
    internal const int Unavailable=-1, Cancelled=-2, Invoked=-3, Rename=-4, Failed=-5, Properties=-6;
    const uint First=1, Last=0x6fff, AppFirst=0x7000;
    const uint CanRename=0x10, ExtendedVerbs=0x100, AsyncVerbState=0x400;
    const uint ReturnCommand=0x100, RightButton=2;
    const uint Unicode=0x4000, PointInvoke=0x20000000, ShiftDown=0x10000000, ControlDown=0x40000000;
    [ComImport,Guid("000214E6-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellFolder
    {
        void ParseDisplayName(); void EnumObjects(); void BindToObject(); void BindToStorage();
        void CompareIDs(); void CreateViewObject(); void GetAttributesOf();
        void GetUIObjectOf(IntPtr owner,uint count,[In,MarshalAs(UnmanagedType.LPArray,SizeParamIndex=1)] IntPtr[] children,ref Guid iid,IntPtr reserved,
            [MarshalAs(UnmanagedType.Interface)] out IContextMenu menu);
    }
    [DllImport("shell32.dll",PreserveSig=false)]
    static extern void SHBindToParent(IntPtr pidl,ref Guid iid,out IShellFolder folder,out IntPtr child);
    [DllImport("shell32.dll")] static extern IntPtr ILFindLastID(IntPtr pidl);

    static IContextMenu? Bind(IntPtr owner,Entry[] files)
    {
        // GetUIObjectOf takes child identifiers relative to one folder. Never
        // reinterpret an item from another directory as a same-named sibling.
        var ids=new IntPtr[files.Length];
        var children=new IntPtr[files.Length];
        IShellFolder? folder=null;
        try
        {
            for (int i=0;i<ids.Length;i++)
            {
                if (files[i].Shortcut is { } system)
                {
                    if (ids.Length!=1 || !system.TryGetIdList(out ids[i])) return null;
                }
                else FileProperties.SHParseDisplayName(files[i].Path,0,out ids[i],0,0);
            }
            var iid=typeof(IShellFolder).GUID;
            SHBindToParent(ids[0],ref iid,out folder,out children[0]);
            for (int i=1;i<ids.Length;i++)
            {
                if (!string.Equals(Path.GetDirectoryName(files[0].Path),Path.GetDirectoryName(files[i].Path),
                    StringComparison.OrdinalIgnoreCase)) return null;
                children[i]=ILFindLastID(ids[i]);
            }
            iid=typeof(IContextMenu).GUID;
            folder.GetUIObjectOf(owner,(uint)ids.Length,children,ref iid,0,out var context);
            return context;
        }
        finally
        {
            if (folder!=null) Marshal.ReleaseComObject(folder);
            foreach (var id in ids) if (id!=0) Marshal.FreeCoTaskMem(id);
        }
    }

    [ComImport,Guid("000214E4-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu
    {
        [PreserveSig] int QueryContextMenu(IntPtr menu,uint index,uint first,uint last,uint flags);
        [PreserveSig] int InvokeCommand(ref Command command);
        [PreserveSig] int GetCommandString(UIntPtr offset,uint flags,IntPtr reserved,
            [Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder verb,uint capacity);
    }
    [ComImport,Guid("000214F4-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu2
    {
        void QueryContextMenu(); void InvokeCommand(); void GetCommandString();
        [PreserveSig] int HandleMenuMsg(uint msg,IntPtr w,IntPtr l);
    }
    [ComImport,Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IContextMenu3
    {
        void QueryContextMenu(); void InvokeCommand(); void GetCommandString(); void HandleMenuMsg();
        [PreserveSig] int HandleMenuMsg2(uint msg,IntPtr w,IntPtr l,out IntPtr result);
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Command // CMINVOKECOMMANDINFOEX
    {
        public uint Size,Mask;
        public IntPtr Owner,Verb,Parameters,Directory;
        public int Show;
        public uint HotKey;
        public IntPtr Icon,Title,VerbW,ParametersW,DirectoryW,TitleW;
        public ShellLayer.XY Point;
    }
    [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern bool AppendMenuW(IntPtr menu,uint flags,IntPtr id,string? text);
    [DllImport("user32.dll")] static extern int GetMenuItemCount(IntPtr menu);
    [DllImport("user32.dll")] internal static extern uint GetMenuItemID(IntPtr menu,int position);
    [DllImport("user32.dll")] static extern bool DeleteMenu(IntPtr menu,uint id,uint flags);
    [DllImport("user32.dll",SetLastError=true)]
    static extern uint TrackPopupMenuEx(IntPtr menu,uint flags,int x,int y,IntPtr owner,IntPtr options);

    static string Verb(IContextMenu context,uint id)
    {
        if (id<First || id>Last) return "";
        var buffer=new StringBuilder(256);
        return context.GetCommandString(id-First,4,0,buffer,(uint)buffer.Capacity)==0
            ? buffer.ToString().ToLowerInvariant() : "";
    }

    static bool AddActions(IntPtr menu,string title,string[] actions)
    {
        const uint separator=0x800,popup=0x10;
        var sub=CreatePopupMenu();
        if (sub==0) return false;
        try
        {
            for (int i=0;i<actions.Length;i++)
            {
                string text=actions[i].Replace("&","&&").Replace("   ","\t");
                if (!AppendMenuW(sub,0,(IntPtr)(AppFirst+i),text)) return false;
            }
            if (!AppendMenuW(menu,separator,0,null) || !AppendMenuW(menu,popup,sub,title)) return false;
            sub=0; // the parent now owns the submenu
            return true;
        }
        finally { if (sub!=0) DestroyMenu(sub); }
    }

#if DESKZONES_CHECKS
    internal static Func<IntPtr,IntPtr,Func<uint,string>,uint?>? Inspect;
#endif

    [DllImport("ole32.dll")] static extern int OleFlushClipboard();

    // Load the standard folder handlers using a known local directory.
    // Never show this menu, run a verb, or reuse its selection.
    internal static void Prime(IntPtr owner)
    {
        var context=Bind(owner,[new Entry(Environment.SystemDirectory,"",true,DateTime.MinValue)]);
        if (context==null) return;
        var menu=CreatePopupMenu();
        try { if (menu!=0) context.QueryContextMenu(menu,0,First,Last,AsyncVerbState); }
        finally
        {
            if (menu!=0) DestroyMenu(menu);
            Marshal.ReleaseComObject(context);
        }
    }

    internal static int Show(HwndSource source,Entry[] files,ShellMenuHost.Request request,
        Action ready,Func<bool> beginCommand)
    {
        var owner=source.Handle;
        var point=new ShellLayer.XY { x=request.X,y=request.Y };
        var actions=request.Actions;
        bool system=files.Length==1 && files[0].Shortcut!=null;
        if (!system) FileProperties.Verify(files);
        var context=Bind(owner,files);
        if (context==null) return Unavailable;
        var menu=CreatePopupMenu();
        try
        {
            bool linked=files.Any(f=>f.IsZoneLink);
            bool rename=files.Length==1 && !linked && !system;
            // Known folders may resolve to real user directories. Removing
            // their icon must never delete, cut or rename the directory.
            bool Blocked(string name)=>((linked || system) && name is "delete" or "rename") ||
                (system && name=="cut");
            bool extended=request.Extended;
            // Let providers which support CMF_ASYNCVERBSTATE finish checking
            // command availability without delaying the initial popup.
            uint flags=AsyncVerbState | (rename ? CanRename : 0) | (extended ? ExtendedVerbs : 0);
            if (menu==0 || context.QueryContextMenu(menu,0,First,Last,flags)<0 || GetMenuItemCount(menu)<=0)
                return Unavailable;
            // A virtual reference is removed from the layout, not from disk.
            if (linked || system)
                for (int i=GetMenuItemCount(menu)-1;i>=0;i--)
                    if (Blocked(Verb(context,GetMenuItemID(menu,i))))
                        DeleteMenu(menu,(uint)i,0x400);
            if (!AddActions(menu,request.Title,actions) || source.IsDisposed) return Unavailable;

            var third=context as IContextMenu3;
            var second=context as IContextMenu2;
            IntPtr Forward(IntPtr hwnd,int message,IntPtr w,IntPtr l,ref bool handled)
            {
                // Owner-drawn items, lazy submenus (Open with / Send to) and mnemonics.
                const int draw=0x2b, measure=0x2c, init=0x117, menuChar=0x120;
                if (message is not (draw or measure or init or menuChar) ||
                    (message is draw or measure && w!=0)) return 0;
                if (third!=null)
                {
                    handled=third.HandleMenuMsg2((uint)message,w,l,out var result)==0;
                    return handled ? result : 0;
                }
                if (second!=null && message!=menuChar)
                    handled=second.HandleMenuMsg((uint)message,w,l)==0;
                return handled && message is draw or measure ? 1 : 0;
            }
            uint Track()=>TrackPopupMenuEx(menu,ReturnCommand|RightButton,point.x,point.y,owner,0);
            uint id;
            source.AddHook(Forward);
            try
            {
                ready();
#if DESKZONES_CHECKS
                id=Inspect?.Invoke(menu,owner,n=>Verb(context,n)) ?? Track();
#else
                id=Track();
#endif
            }
            finally { if (!source.IsDisposed) source.RemoveHook(Forward); }
            if (id==0 || source.IsDisposed) return Cancelled;
            if (id>=AppFirst && id<AppFirst+actions.Length) return (int)(id-AppFirst);
            if (id<First || id>Last) return Cancelled;
            string verb=Verb(context,id);
            if (Blocked(verb)) return Cancelled;
            if (verb=="rename") return rename ? Rename : Cancelled;
            if (verb=="properties" && !system) return Properties;
            if (!beginCommand()) return Cancelled;
            const uint noAsync=0x100;
            var command=new Command {
                Size=(uint)Marshal.SizeOf<Command>(),Mask=Unicode|PointInvoke|noAsync|
                    (extended ? ShiftDown : 0)|(request.Control ? ControlDown : 0),
                Owner=owner,Show=1,Point=point,
                Verb=(IntPtr)(id-First),VerbW=(IntPtr)(id-First)
            };
            int hr=context.InvokeCommand(ref command);
            if (hr>=0 && verb is "copy" or "cut") OleFlushClipboard();
            if (hr==unchecked((int)0x800704C7)) return Cancelled;
            return hr<0 ? Failed : Invoked;
        }
        finally
        {
            if (menu!=0) DestroyMenu(menu);
            Marshal.ReleaseComObject(context);
        }
    }
}

namespace DeskZones;

// Use the Windows Shell's recycle operation. Veto a permanent delete if the Shell
// changes the operation (for example because a volume cannot recycle this item).
public static class Recycle
{
    const uint RecycleOnDelete = 0x00080000, AddUndoRecord = 0x20000000, NoConnectedElements = 0x2000;
    const uint Silent = 4, NoErrorUI = 0x400, EarlyFailure = 0x00100000, WantNukeWarning = 0x4000;
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid, out IntPtr item);
    [DllImport("shell32.dll")]
    static extern int SHGetIDListFromObject(IntPtr item, out IntPtr pidl);

    [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileOperation
    {
        void Advise(IntPtr sink, out uint cookie);
        void Unadvise(uint cookie);
        void SetOperationFlags(uint flags);
        void SetProgressMessage(IntPtr message);
        void SetProgressDialog(IntPtr dialog);
        void SetProperties(IntPtr properties);
        void SetOwnerWindow(IntPtr owner);
        void ApplyPropertiesToItem(IntPtr item);
        void ApplyPropertiesToItems(IntPtr items);
        void RenameItem(IntPtr item, IntPtr name, IntPtr sink);
        void RenameItems(IntPtr items, IntPtr name);
        void MoveItem(IntPtr item, IntPtr folder, IntPtr name, [MarshalAs(UnmanagedType.Interface)] IProgressSink sink);
        void MoveItems(IntPtr items, IntPtr folder);
        void CopyItem(IntPtr item, IntPtr folder, IntPtr name, [MarshalAs(UnmanagedType.Interface)] IProgressSink sink);
        void CopyItems(IntPtr items, IntPtr folder);
        void DeleteItem(IntPtr item, [MarshalAs(UnmanagedType.Interface)] IProgressSink sink);
        void DeleteItems(IntPtr items);
        void NewItem(IntPtr folder, uint attributes, IntPtr name, IntPtr template, IntPtr sink);
        void PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }

    [ComVisible(true), Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IProgressSink
    {
        void StartOperations();
        void FinishOperations(int result);
        void PreRenameItem(uint flags, IntPtr item, IntPtr name);
        void PostRenameItem(uint flags, IntPtr item, IntPtr name, int result, IntPtr created);
        void PreMoveItem(uint flags, IntPtr item, IntPtr dest, IntPtr name);
        void PostMoveItem(uint flags, IntPtr item, IntPtr dest, IntPtr name, int result, IntPtr created);
        void PreCopyItem(uint flags, IntPtr item, IntPtr dest, IntPtr name);
        void PostCopyItem(uint flags, IntPtr item, IntPtr dest, IntPtr name, int result, IntPtr created);
        [PreserveSig] int PreDeleteItem(uint flags, IntPtr item);
        void PostDeleteItem(uint flags, IntPtr item, int result, IntPtr created);
        void PreNewItem(uint flags, IntPtr dest, IntPtr name);
        void PostNewItem(uint flags, IntPtr dest, IntPtr name, IntPtr template, uint attributes, int result, IntPtr created);
        void UpdateProgress(uint total, uint done);
        void ResetTimer();
        void PauseTimer();
        void ResumeTimer();
    }
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class Sink(Func<bool> valid, string? targetFolder=null) : IProgressSink
    {
        public bool Completed;
        internal string? Destination;
        void Transferred(int result, IntPtr created)
        {
            if (targetFolder==null || Destination!=null || result < 0 || created == 0 ||
                SHGetIDListFromObject(created,out var pidl) < 0 || pidl == 0) return;
            try
            {
                // Recursive copies report children as well as the top-level folder.
                var path = DesktopPositions.Name(pidl,0x80058000);
                if (path!=null && Guard.Same(Path.GetDirectoryName(path) ?? "",targetFolder)) Destination=path;
            }
            finally { Marshal.FreeCoTaskMem(pidl); }
        }
        public void StartOperations() { }
        public void FinishOperations(int result) { }
        public void PreRenameItem(uint flags, IntPtr item, IntPtr name) { }
        public void PostRenameItem(uint flags, IntPtr item, IntPtr name, int result, IntPtr created) { }
        public void PreMoveItem(uint flags, IntPtr item, IntPtr dest, IntPtr name) { }
        public void PostMoveItem(uint flags, IntPtr item, IntPtr dest, IntPtr name, int result, IntPtr created) => Transferred(result,created);
        public void PreCopyItem(uint flags, IntPtr item, IntPtr dest, IntPtr name) { }
        public void PostCopyItem(uint flags, IntPtr item, IntPtr dest, IntPtr name, int result, IntPtr created) => Transferred(result,created);
        public int PreDeleteItem(uint flags, IntPtr item)
        {
            const uint RecycleIfPossible = 0x80;
            try { if ((flags & RecycleIfPossible) != 0 && valid()) return 0; }
            catch { }
            return unchecked((int)0x80004004); // E_ABORT
        }
        public void PostDeleteItem(uint flags, IntPtr item, int result, IntPtr created) =>
            Completed = result >= 0 && created != IntPtr.Zero;
        public void PreNewItem(uint flags, IntPtr dest, IntPtr name) { }
        public void PostNewItem(uint flags, IntPtr dest, IntPtr name, IntPtr template, uint attributes, int result, IntPtr created) => Transferred(result,created);
        public void UpdateProgress(uint total, uint done) { }
        public void ResetTimer() { }
        public void PauseTimer() { }
        public void ResumeTimer() { }
    }

    static Task<T> Run<T>(Entry entry, IntPtr owner, Func<IFileOperation,IntPtr,T> perform)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var cls = Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09"), true)!;
                var op = (IFileOperation)Activator.CreateInstance(cls)!;
                IntPtr item = IntPtr.Zero;
                try
                {
                    var iid = new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
                    SHCreateItemFromParsingName(entry.Path, IntPtr.Zero, ref iid, out item);
                    op.SetOwnerWindow(owner);
                    result.SetResult(perform(op,item));
                }
                finally
                {
                    if (item != IntPtr.Zero) Marshal.Release(item);
                    Marshal.FinalReleaseComObject(op);
                }
            }
            catch (Exception ex) { result.TrySetException(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task;
    }

    internal static Task<bool> Send(Entry entry, Stamp expected, IntPtr owner) => Run(entry,owner,(op,item) =>
    {
        var sink = new Sink(() => Guard.RecycleStamp(entry) == expected);
        op.SetOperationFlags(RecycleOnDelete | AddUndoRecord | NoConnectedElements |
            EarlyFailure | NoErrorUI | Silent | WantNukeWarning);
        op.DeleteItem(item, sink);
        op.PerformOperations();
        op.GetAnyOperationsAborted(out bool aborted);
        return !aborted && sink.Completed && !Guard.Exists(entry.Path);
    });

    // Let Explorer perform cross-volume transfers and resolve collisions. Use the
    // returned Shell item, not the requested name, to position the resulting icon.
    internal static Task<string?> Transfer(Entry entry, Stamp expected, string destination, (uint,ulong) folderId, bool move, IntPtr owner, bool recordUndo) =>
        Run<string?>(entry,owner,(op,item) =>
        {
            const uint renameOnCollision = 0x8;
            var iid = new Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE");
            SHCreateItemFromParsingName(destination,0,ref iid,out var folder);
            try
            {
                var sink = new Sink(()=>false,destination);
                op.SetOperationFlags((recordUndo ? AddUndoRecord : 0) | NoConnectedElements | renameOnCollision);
                if (move) op.MoveItem(item,folder,0,sink);
                else op.CopyItem(item,folder,0,sink);
                const string changed = "文件已变化，请刷新后重试。";
                Guard.Check(Guard.ItemStamp(entry,changed)==expected,changed);
                Guard.Check(Guard.FolderIdentity(destination)==folderId,"目标已变化");
                op.PerformOperations();
                op.GetAnyOperationsAborted(out bool aborted);
                return !aborted && sink.Destination is string path &&
                    Guard.Same(Path.GetDirectoryName(path) ?? "",destination) && Guard.Exists(path) ? path : null;
            }
            finally { Marshal.Release(folder); }
        });
}

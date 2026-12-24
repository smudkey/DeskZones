namespace DeskZones;

sealed partial class Desktop
{
    const int SearchKeyId = 0x2910, CaptureKeyId = 0x2911;
    HwndSource? quickSource;
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr handle, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr handle, int id);
    IntPtr QuickMessage(IntPtr handle, int msg, IntPtr id, IntPtr param, ref bool handled)
    {
        if (msg != 0x0312 || (id != SearchKeyId && id != CaptureKeyId)) return IntPtr.Zero;
        handled = true;
        Dispatcher.InvokeAsync(() =>
        {
            if (!ready || !IsEnabled || exiting || movingZone || hold || Application.Current.Windows.OfType<Sheet>().Any(s => s.IsVisible)) return;
            Try(id == SearchKeyId ? Search : QuickNote);
        });
        return IntPtr.Zero;
    }
    void StopQuickKeys()
    {
        if (quickSource == null) return;
        UnregisterHotKey(quickSource.Handle, SearchKeyId);
        UnregisterHotKey(quickSource.Handle, CaptureKeyId);
        quickSource.RemoveHook(QuickMessage); quickSource = null;
    }
    bool StartQuickKeys()
    {
        if (!prefs.QuickKeys || shot) return false;
        var source = (HwndSource)PresentationSource.FromVisual(this);
        const uint modifiers = 0x4003; // MOD_NOREPEAT | MOD_CONTROL | MOD_ALT
        bool search = RegisterHotKey(source.Handle, SearchKeyId, modifiers, 'Y');
        if (!search || !RegisterHotKey(source.Handle, CaptureKeyId, modifiers, 'J'))
        {
            if (search) UnregisterHotKey(source.Handle, SearchKeyId);
            prefs.QuickKeys = false; Save(); Flash(L("快捷键被占用，未启用全局快捷键。")); return false;
        }
        quickSource = source; source.AddHook(QuickMessage); return true;
    }
    void CopyPaths(Entry file)
    {
        var entries = !file.Mapped && selection.Contains(file.Key) ? Chosen() : [file];
        Clipboard.SetText(string.Join(Environment.NewLine, entries.Select(e => e.Path)));
        Flash(F("已复制 {0} 条路径", entries.Count));
    }
}

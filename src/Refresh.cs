namespace DeskZones;

sealed partial class Desktop
{
    // Keep an anchor in the content, not just a pixel offset: new files often sort above the viewport.
    sealed record ViewState(string Id, string Folder, string Mode, int Columns, double Slot, List<Entry> Entries)
    {
        internal string Tab = "", Error = "", Focus = "";
        internal Dictionary<string, int>? Differences;
        internal ScrollViewer? Scroller;
        internal (string Key, double Extra)? Anchor;
        public bool SameView(ViewState other) =>
            Tab == other.Tab && Error == other.Error && Folder == other.Folder && Mode == other.Mode && Columns == other.Columns && Slot == other.Slot && Entries.SequenceEqual(other.Entries);
        public void StoreAnchor()
        {
            if (Scroller == null) return;
            if (Keyboard.FocusedElement is Border { DataContext: Entry file } && Scroller.IsKeyboardFocusWithin)
                Focus = file.Key;
            var scroll = Scroller.VerticalOffset;
            int first = (int)Math.Floor(scroll / Slot) * Columns;
            Anchor = scroll > 1 && first < Entries.Count ? (Entries[first].Key, scroll % Slot) : null;
        }
    }
    readonly Dictionary<string, ViewState> drawn = [];
    readonly Dictionary<(string Zone, string Tab), (string Path, (string Key, double Extra)? Anchor, string Focus)> positions = [];
    ViewState StateOf(Zone z, List<Entry> files) => new(z.Id, z.Folder, z.Display + "-" + z.Sort, PerRow(z), Slot(z), files)
        { Tab = z.Page == 0 ? z.FirstId : z.At(z.Page).Id, Error = errors.GetValueOrDefault(z.Folder, "") };
    void Track(ItemsControl list, ViewState state)
    {
        list.Loaded += (_, _) =>
        {
            if (VisualTreeHelper.GetChildrenCount(list) == 0 || VisualTreeHelper.GetChild(list, 0) is not ScrollViewer scroll) return;
            state.Scroller = scroll;
            if (state.Focus != "") Dispatcher.InvokeAsync(() =>
            {
                if (list.IsLoaded && drawn.GetValueOrDefault(state.Id) == state)
                    Descendants<Border>(list).FirstOrDefault(b => b.DataContext is Entry e && e.Key == state.Focus && b.Focusable)?.Focus();
            }, DispatcherPriority.ContextIdle);
            if (state.Anchor is not { } anchor) return;
            var index = state.Entries.FindIndex(e => e.Key == anchor.Key);
            if (index >= 0) scroll.ScrollToVerticalOffset(index / state.Columns * state.Slot + anchor.Extra);
        };
    }
    void Draw(bool incremental = false, Zone? changed = null)
    {
        if (!ready) return;
        if (!incremental)
        {
            board.Children.Clear(); zones.Clear(); zIndex = 0;
        }
        try
        {
            PrepareReturns();
            var active = layout.Hidden ? new List<Zone>() : ResolveLayout(layout.Zones.Where(ActiveZone).ToList());
            var keys = active.Select(z => z.Id).ToHashSet();
            if (floating)
            {
                collecting = true;
                try
                {
                    foreach (var id in floats.Keys.Except(keys).ToList())
                    {
                        var win = floats[id]; floats.Remove(id); win.Content = null; win.Close();
                    }
                }
                finally { collecting = false; }
            }
            foreach (var key in drawn.Keys.Except(keys).ToList())
            {
                drawn.Remove(key);
                foreach (var oldTab in positions.Keys.Where(k => k.Zone == key).ToArray()) positions.Remove(oldTab);
                if (zones.Remove(key, out var old)) board.Children.Remove(old);
            }
            foreach (var z in active)
            {
                if (changed != null && changed != z && zones.TryGetValue(z.Id, out var current) &&
                    current.Width == z.Width && current.Height == Area(z).Height && Canvas.GetLeft(current) == z.X && Canvas.GetTop(current) == z.Y)
                    continue;
                var files = DisplayItems(z);
                var state = StateOf(z, files);
                if (drawn.TryGetValue(z.Id, out var prior))
                {
                    if (incremental && zones.TryGetValue(z.Id, out var existing))
                    {
                        if (changed == null && prior.SameView(state) && existing.Width == z.Width && existing.Height == Area(z).Height &&
                          Canvas.GetLeft(existing) == z.X && Canvas.GetTop(existing) == z.Y) continue;
                        board.Children.Remove(existing);
                    }
                    prior.StoreAnchor();
                    positions[(z.Id, prior.Tab)] = (prior.Folder, prior.Anchor, prior.Focus);
                    if (positions.TryGetValue((z.Id, state.Tab), out var saved) && saved.Path == state.Folder)
                    {
                        state.Anchor = saved.Anchor;
                        if (changed == z || prior.Scroller?.IsKeyboardFocusWithin == true) state.Focus = saved.Focus;
                    }
                }
                if (prior != null && prior.Tab != state.Tab &&
                    !Enumerable.Range(0, z.Tabs.Count + 1).Any(i => z.At(i).Id == prior.Tab))
                    positions.Remove((z.Id, prior.Tab));
                drawn[z.Id] = state;
                DrawZone(z, state);
            }
            UpdateActions(); NativeDrawingFinished();
        }
        catch (Exception e) when (Embedded) { NativeFailure(e); }
    }

    static (string Key, string Name)[] ColumnModes =>
        [("left", L("靠左双列")), ("split", L("两侧分栏")), ("right", L("靠右双列"))];
    void Reflow(string? mode = null)
    {
        if (prefs.LockAll) { Flash(L("请先解除全局锁定")); return; }
        if (layout.Zones.Any(z => z.Builtin && z.Locked))
        {
            Flash(L("请先解锁内置分区，再自动排列")); return;
        }
        Guard.Check(!writeBlocked && !hold, L("请在文件操作结束后重试"));
        store.Save("prior-workspace", CaptureLayout(L("切换前的布局")));
        Snap();
        if (Embedded) { prefs.ManualDock = false; layout.DesktopColumns = mode ?? layout.DesktopColumns; }
        else { layout.ManualPosition = false; layout.PanelColumns = mode ?? layout.PanelColumns; }
        ArrangeColumns(Embedded);
        Draw(); SaveNow();
        Flash(L("已重排内置分区，保留分组和自建分区"));
    }
}

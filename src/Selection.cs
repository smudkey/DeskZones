namespace DeskZones;

sealed partial class Desktop
{
    const string ActionsId = "group-actions";
    string? anchorZone, anchorItem;
    Border? selectionBar;
    Rect barBounds;
    List<Entry> Chosen() => GroupItems().Where(e => selection.Contains(e.Key)).DistinctBy(e => e.Key).ToList();
    static bool PersonalFile(Entry e) => !e.Mapped && e.Source == "个人桌面" && !e.App && !e.Folder;
    void ClearSelection()
    {
        selection.Clear(); anchorItem = anchorZone = null; RefreshSelection();
    }
    void ChooseRange(Zone z, Entry current, ModifierKeys mods)
    {
        bool add = mods.HasFlag(ModifierKeys.Control);
        if (z.Portal || current.Shortcut != null) { ClearSelection(); return; }
        var rows = drawn[z.Id].Entries;
        int start = mods.HasFlag(ModifierKeys.Shift) && anchorZone == z.Id ? rows.FindIndex(e => e.Key == anchorItem) : -1;
        int end = rows.FindIndex(e => e.Key == current.Key);
        if (!add) selection.Clear();
        if (start >= 0 && end >= 0)
        {
            for (int i = Math.Min(start, end); i <= Math.Max(start, end); i++) if (rows[i].Shortcut == null) selection.Add(rows[i].Key);
        }
        else
        {
            if (!selection.Add(current.Key)) selection.Remove(current.Key);
            anchorItem = current.Key; anchorZone = z.Id;
        }
        RefreshSelection();
    }
    void ChooseAll(Zone z)
    {
        if (z.Portal || !drawn.TryGetValue(z.Id, out var v)) return;
        var files = v.Entries.Where(e => e.Shortcut == null);
        selection.Clear(); selection.UnionWith(files.Select(e => e.Key));
        anchorZone = z.Id; anchorItem = files.FirstOrDefault()?.Key;
        RefreshSelection();
    }
    void RefreshSelection()
    {
        foreach (var b in zones.Values) Highlight(b);
        UpdateActions();
    }
    void PinFiles(IEnumerable<Entry> entries, bool pin)
    {
        foreach (var e in entries.Where(PersonalFile))
        {
            if (pin) prefs.Fixed.Add(e.Key); else prefs.Fixed.Remove(e.Key);
        }
        SaveNow(); Draw();
    }
    void AssignGroup(FrameworkElement host, string[] keys)
    {
        var items = layout.Zones.Where(z => !z.Portal && !z.Widget).Select(z => (z.Caption, (Action)(() => Place(keys, z, null)))).ToList();
        items.Add((L("新建分区并移入…"), () =>
        {
            var title = Prompt(this, L("新建分区"), L("本次只更改分组，不会移动磁盘文件。"), "", 24);
            if (title == null || !ValidName(title)) return;
            var z = new Zone { Name = title, Width = 340, Height = 245, X = (W - 340) / 2, Y = 60 };
            AddZone(z); Place(keys, z, null);
        }
        ));
        Menu(host, items.ToArray());
    }
    void UpdateActions()
    {
        if (selectionBar?.Parent == content) content.Children.Remove(selectionBar);
        selectionBar = null;
        if (!ready || exiting || floating || layout.Hidden || selection.Count < 2)
        {
            if (Embedded && shell!.Valid) shell.Retain(zones.Keys.Concat(systemEntries.Keys));
            return;
        }
        var entries = Chosen();
        if (entries.Count < 2) return;
        var files = entries.Where(PersonalFile).ToList();
        var allFixed = files.Count > 0 && files.All(e => prefs.Fixed.Contains(e.Key));
        var title = T(F("已选 {0} 项", entries.Count), 14, Ink, true); title.Margin = Pad(10, 0);
        Button group = null!;
        group = Btn(L("加入分区"), () => AssignGroup(group, entries.Select(e => e.Key).ToArray()), "\uE8B7", Palette.Raised, Ink, 10);
        group.ToolTip = L("只调整分组，不移动原件");
        var pin = Btn(allFixed ? L("取消固定") : L("固定"), () => PinFiles(files, !allFixed), "\uE718", Palette.Raised, Ink, 10);
        pin.IsEnabled = files.Count != 0;
        pin.ToolTip = F("固定后不参与归档。适用于选中的 {0} 个个人桌面文件", files.Count);
        var preview = MainBtn(F("归档预览 ({0})", files.Count), () => OpenPlan(files), "\uE7B8");
        preview.IsEnabled = files.Count is > 0 and <= 200;
        preview.ToolTip = L("仅预览个人桌面文件，每批最多 200 项");
        var cancel = IconAction("\uE8BB", L("清除选择  Esc"), ClearSelection);
        var row = Row(title, group, pin, preview, cancel); row.HorizontalAlignment = HorizontalAlignment.Center;
        var box = Card(row, Palette.Chrome, 14, 9);
        box.BorderBrush = B(Palette.Line); box.BorderThickness = new(1);
        box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = Math.Ceiling(box.DesiredSize.Width) + 2;
        var height = Math.Ceiling(box.DesiredSize.Height);
        selectionBar = box;
        if (Embedded)
        {
            barBounds = new Rect(Math.Round((W - width) / 2), H - height - 22, width, height);
            box.Width = width; box.Height = height;
            box.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Dispatcher.InvokeAsync(ClearSelection); } };
            try { shell!.Set(ActionsId, box, barBounds); } catch (Exception e) { NativeFailure(e); }
        }
        else
        {
            box.HorizontalAlignment = HorizontalAlignment.Center; box.VerticalAlignment = VerticalAlignment.Bottom; box.Margin = new(0, 0, 0, 20);
            Panel.SetZIndex(box, 50); content.Children.Add(box);
        }
    }
}

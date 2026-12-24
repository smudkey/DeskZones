namespace DeskZones;

sealed partial class Desktop
{
    const string OnDesktop = "$desktop";
    bool HasFavorites => layout.Zones.Any(z => z.Id == "fav" && z.HasHome);
    bool CanRemoveZone(Zone z) => !Locked(z) && layout.Zones.Contains(z);
    (string, Action) DeleteZoneCommand(Zone z) =>
        (CanRemoveZone(z) ? L("删除此分区…") : "", () => RemoveZone(z));

    static string GroupIn(Layout state, Entry e)
    {
        if (state.Items.TryGetValue(e.Key, out var item))
        {
            if (item.Group == OnDesktop) return OnDesktop;
            if (state.Zones.Any(z => z.Id == item.Group && z.HasHome && !z.Widget)) return item.Group;
        }
        // An absent built-in category must not swallow current or newly created files.
        string category = e.Default;
        return state.Zones.Any(z => z.Id == category && z.HasHome) ? category : OnDesktop;
    }

    void RemoveZone(Zone z)
    {
        if (!CanRemoveZone(z)) return;
        if (hold || writeBlocked || movingZone) { Flash(L("文件操作暂不可用，请检查记录库")); return; }
        var entries = desktop.Where(e => Group(e) == z.Id).DistinctBy(e => e.Key).ToList();
        var caption = z.Id == "apps" && EmptyFavourites && z.Name == "更多应用" ? L("应用") : z.Caption;
        // Warm the read-only Explorer snapshot while the confirmation is open.
        if (Embedded && EligibleForReturns && (entries.Count > 0 || z.Id == "fav") && !readingSpots)
            ReadSpots();
        var dialog = new Sheet(this, L("删除分区"), 610, 334);
        int folders = z.Tabs.Count + (z.HasHome ? 0 : 1);
        var title = T(F("删除整个分区「{0}」？", caption), 17, Ink, true);
        title.TextWrapping = TextWrapping.Wrap;
        var body = Col(title);
        if (z.Journal) body.Children.Add(Hint(L("待办和速记会保留在记录库中。")));
        else if (!z.Widget)
        {
            if (z.HasHome)
                body.Children.Add(Hint(F("{0} 个桌面项目将回到 Windows 桌面的原位置。不会移动或删除磁盘文件。", entries.Count)));
            int links=layout.Items.Values.Count(p=>p.Group==z.Id && p.Link!=null);
            if (links!=0) body.Children.Add(Hint(F("同时移除 {0} 个分区入口，原件仍保留在原路径。",links)));
            if (z.Id == "fav" && prefs.GroupIcons.Any(id => !prefs.KeepIcons.Contains(id)))
                body.Children.Add(Hint(L("系统入口将单独显示在桌面。")));
            if (folders > 0) body.Children.Add(Hint(F("同时移除 {0} 个文件夹映射。文件夹和其中的文件仍保留在原路径。", folders)));
        }
        body.Children.Add(Hint(L("可在「布局管理」中恢复删除前的布局。")));
        dialog.List(body);
        dialog.Actions.Children.Clear();
        var cancel = Btn(L("取消"), dialog.Close);
        cancel.IsDefault = true;
        dialog.Actions.Children.Add(cancel);
        dialog.Actions.Children.Add(Btn(L("删除分区"), () => dialog.DialogResult = true, "\uE74D", "B42318", "FFFFFF"));
        if (dialog.ShowDialog() != true || !CanRemoveZone(z) || hold || writeBlocked || exiting) return;

        var before = CaptureLayout(L("删除前的布局"));
        store.Snapshot(before.Panel);
        store.Save("prior-workspace", before);
        // Group() is independent of the selected folder tab. Preserve these exclusions
        // in the workspace; a later explicit placement supersedes the exclusion.
        foreach (var e in desktop.Where(e => Group(e) == z.Id).ToArray())
            layout.Items[e.Key] = new(OnDesktop, 0);
        foreach (var key in layout.Items.Where(p => p.Value.Group == z.Id).Select(p => p.Key).ToArray())
            if (layout.Items[key].Link!=null) layout.Items.Remove(key);
            else layout.Items[key] = new(OnDesktop, 0);
        selection.Clear(); anchorZone = anchorItem = null; lastGroup = null;
        layout.Zones.Remove(z); panelLayout.Remove(z.Id); prefs.Dock.Remove(z.Id);
        if (prefs.SettingsZone == z.Id) prefs.SettingsZone = prefs.SettingsTab = "";
        ArrangeAfterEdit(); Draw(); SaveNow(); Schedule(true);
        if (!writeBlocked)
            Flash(z.Journal ? L("记录已保留，可从「待办与速记」重新打开") : L("已删除分区，原文件未移动。可在布局管理中恢复。"));
    }
}

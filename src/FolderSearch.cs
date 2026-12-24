namespace DeskZones;

sealed partial class Desktop
{
    sealed record SearchRoot(Zone Zone, int Index, FolderTab Tab);
    IEnumerable<SearchRoot> Mappings() => layout.Zones.SelectMany(z => Enumerable.Range(0, z.Tabs.Count + 1)
        .Where(i => i != 0 || !z.HasHome).Select(i => new SearchRoot(z, i, z.At(i))));
    sealed record TreeResult(List<Entry> Items, int Skipped, bool Limited, string Error);
    static TreeResult ReadTree(FolderTab tab, CancellationToken token)
    {
        if (Guard.Same(tab.Root, Path.GetPathRoot(tab.Root) ?? "") || tab.Root.StartsWith('\\'))
            return new([], 0, false, L("请选择具体的本地子文件夹，不能搜索整盘"));
        var folders = new Stack<string>();
        folders.Push(tab.Root);
        List<Entry> files = [];
        int skipped = 0, examined = 0;
        while (folders.TryPop(out var dir))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
                { if (dir == tab.Root) return new([], 0, false, L("请选择实际文件夹，搜索不会跟随目录链接")); skipped++; continue; }
                foreach (var item in new DirectoryInfo(dir).EnumerateFileSystemInfos())
                {
                    token.ThrowIfCancellationRequested();
                    if (++examined > 50000) return new(files, skipped, true, "");
                    if ((item.Attributes & FileAttributes.ReparsePoint) != 0) { skipped++; continue; }
                    if (Entry.FromDisk(item, tab.Name, true) is not Entry entry) continue;
                    files.Add(entry);
                    if (entry.Folder) folders.Push(entry.Path);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                if (dir == tab.Root) return new([], 0, false, L("映射目录不可用，请检查连接或重新定位"));
                skipped++;
            }
        }
        return new(files, skipped, false, "");
    }

    SearchRoot? HomeOf(Entry file, SearchRoot? chosen)
    {
        if (file.ArchiveItem != null) return null;
        if (file.Mapped)
            return chosen ?? Mappings().Where(r => Guard.Under(file.Path, r.Tab.Root) && !Guard.Same(file.Path, r.Tab.Root))
                .OrderByDescending(r => r.Tab.Root.Length).FirstOrDefault();
        var z = layout.Zones.FirstOrDefault(z => z.Id == Group(file));
        return z == null ? null : new(z, 0, z.At(0));
    }
    int revealVersion;
    async Task ShowInZone(Entry file, SearchRoot root)
    {
        var zone = root.Zone;
        int version = ++revealVersion;
        if (!layout.Zones.Contains(zone) || zone.At(root.Index).Id != root.Tab.Id) return;
        layout.Hidden = false;
        if (file.Mapped)
        {
            string parent = Path.GetDirectoryName(file.Path)!;
            if (!Guard.Under(parent, root.Tab.Root)) return;
            zone.Replace(root.Index, root.Tab with { Sub = Guard.Same(parent, root.Tab.Root) ? "" : parent });
        }
        ShowTab(zone, root.Index, file.Mapped);
        if (zone.Closed) Fold(zone);
        for (int attempt = 0; attempt < 60; attempt++)
        {
            await Task.Delay(50);
            if (version != revealVersion || exiting || zone.Page != root.Index || !zones.TryGetValue(zone.Id, out var host)) break;
            if (!drawn.TryGetValue(zone.Id, out var view) || view.Scroller == null) continue;
            int index = view.Entries.FindIndex(item => item.Key == file.Key);
            if (index < 0) continue;
            view.Scroller.ScrollToVerticalOffset((index / view.Columns) * view.Slot);
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
            if (version != revealVersion || !host.IsLoaded) continue;
            var tile = Descendants<Border>(host).FirstOrDefault(b => b.Focusable && b.DataContext is Entry e && e.Key == file.Key);
            if (tile == null) continue;
            tile.BringIntoView(); tile.Focus();
            if (!Motion.Enabled) return;
            var glow = new System.Windows.Media.Animation.DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(1800));
            var marker = new Border { BorderBrush = B(Glass ? "9DD5FF" : ZoneSkin.Accent), BorderThickness = new(2), CornerRadius = new(7), IsHitTestVisible = false };
            if (tile.Child is Grid g)
            {
                g.Children.Add(marker);
                glow.Completed += (_, _) => g.Children.Remove(marker);
                marker.BeginAnimation(OpacityProperty, glow);
            }
            return;
        }
        if (!exiting && version == revealVersion) Flash(L("未能定位，请检查文件是否仍在原处或展开分区"));
    }
}

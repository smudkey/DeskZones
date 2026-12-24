namespace DeskZones;

sealed record Workspace(string Name, DateTime Created, Layout Panel, Dictionary<string, Geometry> Dock, double Width, double Height, bool Manual);
sealed partial class Desktop
{
    static Layout CopyLayout(Layout source) => JsonSerializer.Deserialize<Layout>(JsonSerializer.Serialize(source))!;
    Layout PanelCopy()
    {
        var saved = CopyLayout(layout);
        if (Embedded)
        {
            saved.W = board.ActualWidth; saved.H = board.ActualHeight;
            foreach (var z in saved.Zones) if (panelLayout.TryGetValue(z.Id, out var pos)) pos.Apply(z);
        }
        saved.Hidden = false;
        return saved;
    }
    Workspace CaptureLayout(string name)
    {
        SaveDesktopGeometry();
        return new(name, DateTime.UtcNow, PanelCopy(), new(prefs.Dock), prefs.DockWidth, prefs.DockHeight, prefs.ManualDock);
    }
    List<Workspace> Library() => store.Load<List<Workspace>>("workspaces") ?? [];
    Workspace SaveNamed(string name)
    {
        name = name.Trim(); var list = Library();
        Guard.Check(!writeBlocked, L("设置库暂不可写"));
        Guard.Check(name.Length is > 0 and <= 24, L("请输入 1 至 24 个字符"));
        Guard.Check(!list.Any(l => Guard.Same(l.Name, name)), L("布局名称已经存在"));
        var saved = CaptureLayout(name); list.Insert(0, saved);
        store.Save("workspaces", list); return saved;
    }
    void LoadWorkspace(Workspace profile, bool history = false)
    {
        Guard.Check(!prefs.LockAll, L("请先解除全局锁定再切换布局"));
        Guard.Check(!writeBlocked && !hold, L("暂时无法切换布局，请在操作结束后重试"));
        bool docked = Embedded;
        var before = CaptureLayout(L("切换前的布局"));
        store.Save("prior-workspace", before); store.Snapshot(before.Panel);
        var next = CopyLayout(profile.Panel);
        if (docked) ReturnFromDesktop();
        if (floating) Collect();
        selection.Clear(); anchorZone = null; anchorItem = null;
        if (!history)
        {
            prefs.Dock = new(profile.Dock); prefs.DockWidth = profile.Width; prefs.DockHeight = profile.Height;
            prefs.ManualDock = profile.Manual;
        }
        lastGroup = null; positions.Clear(); drawn.Clear();
        layout = next; layout.Hidden = false; Fit(); Draw();
        SaveNow(); Schedule(true);
        if (docked) Embed();
        Flash(L("已应用「") + profile.Name + L("」，磁盘文件未移动"));
    }

    bool ShowInMap(Workspace scene, Zone zone)
    {
        if (zone.HasTabs || !prefs.HideUnused || !zone.Builtin || zone.Id == "inbox" || zone.Locked) return true;
        if (zone.Id == "fav" && GroupedShortcuts) return true;
        if (zone.Id == "fav" && !GroupItems(scene.Panel).Any(e => GroupIn(scene.Panel,e) == "apps")) return true;
        return GroupItems(scene.Panel).Any(e => GroupIn(scene.Panel,e) == zone.Id);
    }
    FrameworkElement LayoutMap(Workspace scene,bool mini=false)
    {
        var state = scene.Panel;
        if (Embedded && scene.Dock.Count > 0)
        {
            state = CopyLayout(scene.Panel); state.W = scene.Width; state.H = scene.Height;
            foreach (var z in state.Zones) if (scene.Dock.TryGetValue(z.Id, out var pos)) pos.Apply(z);
        }
        var width = Math.Max(1, state.W); var height = Math.Max(1, state.H);
        var canvas = new Canvas { Width = width, Height = height, ClipToBounds = true };
        var paper = new Border
        {
            CornerRadius = new(10),
            Background = content.Background,
            Padding = new Thickness(5),
            Child = new Viewbox { Stretch = Stretch.Uniform, Child = canvas }
        };
        foreach (var z in state.Zones.Where(z => mini ? zones.ContainsKey(z.Id) : ShowInMap(scene,z)))
        {
            var shape = new FrostPlate
            {
                Classic = !Glass,
                Width = Math.Max(1, z.Width),
                Height = z.Closed ? 42 : Math.Max(z.Height, 42),
                CornerRadius = new(13),
                BorderThickness = new(2),
                BorderBrush = B(Edge),
                Background = B(ZonePaper(z)),
                ClipToBounds = true
            };
            if (!TransparentZones && !prefs.FollowDesktopWallpaper && !prefs.SpanZoneImage)
                shape.Backdrop = bounds => panelFrost?.FillZone(bounds,Glass,Frosted);
            var strips = Col();
            var cap = T(z.Caption, Math.Min(28, width / 44), ZoneText, true);
            if (Glass) cap.TextAlignment = TextAlignment.Center;
            cap.Height = z.Closed ? 38 : 52; cap.Margin = new(15, 0, 10, 0);
            if (!mini) strips.Children.Add(cap);
            if (!z.Closed)
            {
                var tiles = new WrapPanel { Margin = new Thickness(10, 1, 10, 0) };
                int count = mini ? (z.Widget ? 3 : drawn.GetValueOrDefault(z.Id)?.Entries.Count ?? 0) :
                    z.Clock || z.Calendar ? 1 : z.Journal ? journal.Items.Count(i => !i.Archived && i.Note == z.NotesPage) : z.Portal ? catalog.GetValueOrDefault(z.Folder, []).Count : GroupItems(state).Count(e => GroupIn(state,e) == z.Id);
                bool rows = z.Widget || Lists(z);
                double col = (z.Width - 28) / 4;
                for (int i = 0; i < Math.Min(16, count); i++)
                {
                    tiles.Children.Add(new Border
                    {
                        Width = rows ? Math.Max(12, z.Width - 56) : Math.Max(2, col - 18),
                        Height = rows ? 18 : 42,
                        CornerRadius = new(6),
                        Background = B(Glass ? "70FFFFFF" : ZoneSkin.Dark ? "579BC6F0" : "50225E94"),
                        Margin = new Thickness(8)
                    });
                }
                strips.Children.Add(tiles);
            }
            shape.Child = strips;
            Canvas.SetLeft(shape, z.X); Canvas.SetTop(shape, z.Y); canvas.Children.Add(shape);
        }
        return paper;
    }
    void Restore()
    {
        if (hold || writeBlocked) { Flash(L("文件操作结束后再打开布局")); return; }
        if (floating) Reveal();
        var d = new Sheet(this, L("布局管理"), 884, 590);
        var quick = Row();
        var mode = Embedded ? layout.DesktopColumns : layout.PanelColumns;
        var manual = Embedded ? prefs.ManualDock : layout.ManualPosition;
        foreach (var (key, title) in ColumnModes)
        {
            var button = Btn(title, () => { Reflow(key); d.Close(); }, "", key == mode && !manual ? Palette.Selected : Palette.Raised);
            button.IsEnabled = !prefs.LockAll && !layout.Zones.Any(z => z.Builtin && z.Locked);
            button.ToolTip = button.IsEnabled ? L("立即排列内置分区，自动保存切换前的布局") : L("请先解锁内置分区");
            quick.Children.Add(button);
        }
        var preset = Sides(T(Embedded ? L("桌面快速排列") : L("面板快速排列"), 15, Ink, true), quick);
        preset.Margin = new(0, 0, 0, 14); d.Top(preset);
        var current = CaptureLayout(L("当前布局"));
        var previous = store.Load<Workspace>("prior-workspace");
        var history = store.Snapshots().Select(item => new Workspace(item.Item1, DateTime.MinValue, item.Item2, [], 0, 0, false)).ToList();
        var catalog = Library();
        var selected = current;
        var links = Col();
        var preview = new Grid();
        var scrolling = new ScrollViewer { Content = links, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var detail = Card(preview, Palette.Surface, 11, 18);
        detail.Margin = new Thickness(14, 0, 0, 0);
        d.Body.Children.Add(Columns((-258, scrolling), (1, detail)));
        var apply = MainBtn(L("应用布局"), () => { LoadWorkspace(selected, history.Contains(selected)); d.Close(); });
        var manage = Btn(L("自动排列"), () => { d.Close(); Reflow(); });
        var save = Btn(L("保存为预设"), () =>
        {
            var name = Prompt(d, L("保存布局"), L("保存当前的分区、图标归属和位置，方便随时切换。"), "", 24);
            if (name == null) return;
            var saved = SaveNamed(name); catalog = Library(); selected = catalog.First(w => w.Name == saved.Name); Render();
        }, "\uE710");
        d.Actions.Children.Add(manage); d.Actions.Children.Add(save); d.Actions.Children.Add(apply);
        void Header(string title)
        {
            var t = T(title, 13, Secondary, true); t.Margin = new Thickness(9, 12, 0, 6); links.Children.Add(t);
        }
        void RowFor(Workspace item, string glyph)
        {
            var on = ReferenceEquals(selected, item);
            var btn = Btn(item.Name, () => { selected = item; Render(); }, glyph, on ? Palette.Tint : "00000000", on ? Accent : Ink, 10);
            btn.HorizontalAlignment = HorizontalAlignment.Left; btn.ToolTip = item.Name;
            btn.MaxWidth = 235; btn.ClipToBounds = true;
            var label = ((StackPanel)btn.Content).Children.OfType<TextBlock>().Last(); label.MaxWidth = 186;
            var box = Card(btn,"00000000",8); box.Margin = Pad(0, 1);
            box.MouseLeftButtonUp += (_, _) => { selected = item; Render(); };
            links.Children.Add(box);
        }
        void Render()
        {
            links.Children.Clear(); preview.Children.Clear();
            RowFor(current, "\uE7F4");
            if (previous != null) RowFor(previous, "\uE7A7");
            Header(L("我的布局"));
            foreach (var item in catalog) RowFor(item, "\uE8B7");
            if (catalog.Count == 0) { var text = Hint(L("保存当前布局后，可在这里快速切换。")); text.Margin = new(10, 4, 16, 6); links.Children.Add(text); }
            if (history.Count > 0) { Header(L("自动备份")); foreach (var item in history) RowFor(item, "\uE81C"); }
            var body = new DockPanel(); preview.Children.Add(body);
            var name = T(selected.Name, 18, Ink, true); name.ToolTip = selected.Name;
            var choices = Row();
            if (catalog.Contains(selected))
            {
                choices.Children.Add(IconAction("\uE70F", L("重命名预设"), () =>
                {
                    var next = Prompt(d, L("重命名预设"), L("请输入布局名称"), selected.Name, 24);
                    if (next == null || next.Length == 0) return;
                    if (catalog.Any(w => w != selected && Guard.Same(w.Name, next))) { d.Status.Text = L("已有同名布局"); return; }
                    int i = catalog.IndexOf(selected);
                    selected = selected with { Name = next }; catalog[i] = selected; store.Save("workspaces", catalog); Render();
                }));
                choices.Children.Add(IconAction("\uE74D", L("移除预设"), () =>
                {
                    if (MessageBox.Show(d, L("移除预设「") + selected.Name + L("」？不影响现有分区和文件。"), L("移除布局预设"), MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
                    catalog.Remove(selected); store.Save("workspaces", catalog); selected = current; Render();
                }));
            }
            var visible = selected.Panel.Zones.Where(z => ShowInMap(selected, z)).ToArray();
            var sub = T(F("显示 {0} 个分区      {1} 个已折叠      {2} 个目录映射", visible.Length, visible.Count(z => z.Closed), visible.Sum(z => z.Tabs.Count + (z.HasHome ? 0 : 1))), 13, Secondary);
            sub.Margin = new(0, 7, 0, 16);
            var top = Col(Sides(name, choices), sub); DockPanel.SetDock(top, Dock.Top); body.Children.Add(top);
            var summary = Hint((Embedded && selected.Dock.Count > 0 ? L("桌面") : L("面板")) + L("位置示意。快速排列可通过“切换前的布局”还原。不会移动文件。"));
            summary.Margin = new(0, 13, 0, 0); DockPanel.SetDock(summary, Dock.Bottom); body.Children.Add(summary);
            body.Children.Add(LayoutMap(selected));
            manage.IsEnabled = !prefs.LockAll;
            apply.IsEnabled = !prefs.LockAll && selected != current;
            d.Status.Text = prefs.LockAll ? L("解除全局锁定后可切换布局") : F("{0} 个预设    {1} 份快照", catalog.Count, history.Count);
        }
        Render(); d.ShowDialog();
    }
}

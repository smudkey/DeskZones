namespace DeskZones;

sealed partial class Desktop
{
    sealed record TabHit(int Index);
    // Selection rebuilds the header, so remember the logical tab, not the old button.
    (Zone Zone, int Index)? previousTabClick;
    void CompleteTabClick(Zone z, Button button, int clicks)
    {
        if (button.Tag is not TabHit hit || !layout.Zones.Contains(z)) return;
        if (clicks > 1 && previousTabClick == (z, hit.Index) && z.Page == hit.Index)
        {
            previousTabClick = null;
            Fold(z);
            return;
        }
        if (z.Page != hit.Index) button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        previousTabClick = (z, hit.Index);
    }
    static string LocalTabRoot(string folder)
    {
        string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        Guard.Check(!path.StartsWith('\\') && new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Network &&
            Directory.Exists(path), L("请选择可用的本地文件夹。"));
        return path;
    }
    void ChooseTabs(Zone z)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = L("添加文件夹标签 · 可多选"), Multiselect = true };
        if (dialog.ShowDialog(IsVisible ? this : null) == true) AddTabs(z, dialog.FolderNames);
    }
    void AddTabs(Zone z, IEnumerable<string> folders)
    {
        var roots = folders.Select(LocalTabRoot).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (roots.Length == 0) return;
        ShowTab(z, AppendFolders(z, roots), true);
    }
    static int AppendFolders(Zone z, IEnumerable<string> roots)
    {
        var pages = Enumerable.Range(0, z.Tabs.Count + 1).Select(z.At).ToList();
        int show = -1;
        foreach (var root in roots)
        {
            int existing = pages.FindIndex(t => Guard.Same(t.Root, root));
            if (existing >= 0) { if (show < 0) show = existing; continue; }
            var label = Path.GetFileName(root);
            if (label.Length == 0) label = root;
            var name = label;
            for (int n = 2; pages.Any(t => Guard.Same(t.Name, name)); n++) name = label + " " + n;
            if (pages.Count == z.Tabs.Count + 1) show = pages.Count;
            pages.Add(new(name, root));
        }
        z.Tabs.AddRange(pages.Skip(z.Tabs.Count + 1));
        return show;
    }

    void ShowTab(Zone z, int index, bool foldersChanged = false)
    {
        if (index < 0 || index > z.Tabs.Count || !layout.Zones.Contains(z)) return;
        previousTabClick = null;
        if (selection.Count != 0) ClearSelection();
        bool switched=z.Page!=index;
        z.TabIndex = index; anchorZone = anchorItem = null;
        Draw(true, z); Save();
        if (switched && !z.Closed) RevealContents(z);
        if (foldersChanged) Schedule(true, z.Folder);
        else if (z.Portal && (!catalog.ContainsKey(z.Folder) || errors.ContainsKey(z.Folder))) Schedule(true, z.Folder);
    }
    void RenameTab(Zone z, int i)
    {
        var old = z.At(i);
        var name = Prompt(this, L("重命名标签"), L("仅修改标签名称，不会更改磁盘上的文件夹。"), old.Name, 36);
        if (name == null) return;
        Guard.Check(name.Length > 0 && !Enumerable.Range(0, z.Tabs.Count + 1).Any(k => k != i && Guard.Same(z.At(k).Name, name)), L("请输入不重复的标签名"));
        z.Replace(i, old with { Name = name }); ShowTab(z, z.Page, true);
    }
    void MoveTab(Zone z, int from, int to)
    {
        if (Math.Min(from, to) < (z.HasHome ? 1 : 0) || Math.Max(from, to) > z.Tabs.Count) return;
        var pages = Enumerable.Range(0, z.Tabs.Count + 1).Select(z.At).ToList();
        var current = pages[z.Page]; var moving = pages[from];
        pages.RemoveAt(from); pages.Insert(to, moving);
        for (int i = 0; i < pages.Count; i++) z.Replace(i, pages[i]);
        ShowTab(z, pages.FindIndex(t => t.Id == current.Id)); SaveNow();
    }
    void RemoveTab(Zone z, int i)
    {
        if (z.Tabs.Count == 0 || (i == 0 && z.HasHome)) return;
        positions.Remove((z.Id, z.At(i).Id));
        var selected = z.Page;
        if (i == 0) z.Replace(0, z.Tabs[0]);
        z.Tabs.RemoveAt(Math.Max(0, i - 1));
        ShowTab(z, selected > i ? selected - 1 : Math.Min(selected, z.Tabs.Count), true);
    }

    static (string Name, string Value)[] TabColors => [(L("跟随分区配色"), ""), (L("湖蓝"), "55B3FF"), (L("青绿"), "38C694"), (L("琥珀"), "EBA633"), (L("珊瑚"), "FF8274"), (L("紫藤"), "B49AFF")];
    void TabOptions(FrameworkElement host, Zone z, int i)
    {
        bool home = z.HasHome && i == 0;
        var tab = z.At(i);
        ZoneCommands(host,z, (L("分区设置…"), () => ZoneSettings(z, i)),
            (home ? "" : L("打开所在文件夹"), () => OpenFolder(tab.Folder)),
            (L("添加文件夹标签…"), () => ChooseTabs(z)),
            (L("重命名标签…"), () => RenameTab(z, i)),
            (!home && z.Tabs.Count > 0 ? L("移除标签（保留文件夹）") : "", () => RemoveTab(z, i)), DeleteZoneCommand(z));
    }
    void GoUp(Zone z)
    {
        if (z.CurrentSub.Length == 0) return;
        var parent = Path.GetDirectoryName(z.Folder);
        z.CurrentSub = parent == null || Guard.Same(parent, z.CurrentRoot) || !Guard.Under(parent, z.CurrentRoot) ? "" : parent;
        ShowTab(z, z.Page, true);
    }
    static Button? HitTab(object source)
    {
        for (var v = source as DependencyObject; v is Visual; v = VisualTreeHelper.GetParent(v))
            if (v is Button { Tag: TabHit } b) return b;
        return null;
    }
    FrameworkElement TabHeader(Zone z, Border border)
    {
        const int toolWidth = 25;
        var tools = Row();
        Button Small(string glyph, string tip, Action run)
        {
            var b = Glass ? Tool(glyph, tip, run) : ZoneAction(glyph, tip, run);
            b.Width = toolWidth; b.MinWidth = 0; b.Height = 30; b.MinHeight = 0; b.Padding = Pad(2, 0); b.Margin = new(0);
            return b;
        }
        var add = Small("\uE710", L("添加文件夹标签"), () => ChooseTabs(z));
        // Keep the left slot reserved so the tabs stay under the pointer.
        ShowAddOnHover(border, add);
        if (z.CurrentSub.Length > 0) tools.Children.Add(Small("\uE74A", L("上一级  /  ") + z.Folder, () => GoUp(z)));
        Button more = null!;
        void Options() => ZoneMenu(z, more);
        more = Small("\uE712", L("分区菜单"), Options);
        tools.Children.Add(more);
        tools.Children.Add(Small(z.Closed ? "\uE70D" : "\uE70E", z.Closed ? L("展开分区") : L("折叠分区"), () => Fold(z)));
        int count = z.Tabs.Count + 1;
        double pad = z.Closed && !Locked(z) ? 12 : 5;
        int Capacity() => z.Width < 300 ? 1 : Math.Max(1, (int)((z.Width - 2 * pad - (1 + tools.Children.Count) * toolWidth - 2) / (26+3*TitleSize)));
        int capacity = Capacity();
        if (count > capacity)
        {
            Button list = null!;
            list = Small("\uE8FD", F("全部 {0} 个标签", count), () =>
                Menu(list, Enumerable.Range(0, count).Select(i =>
                    ((i == z.Page ? L("当前 · ") : "") + z.TabCaption(i), (Action)(() => ShowTab(z, i)))).ToArray()));
            tools.Children.Insert(0, list);
            capacity = Capacity();
        }
        var tabs = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
        int visible = Math.Min(capacity, count);
        // Keep a visible tab under the pointer between the first and second clicks.
        int start = Math.Clamp(z.FirstVisibleTab, 0, count - visible);
        if (z.Page < start || z.Page >= start + visible)
            start = Math.Clamp(z.Page - visible / 2, 0, count - visible);
        z.FirstVisibleTab = start;
        for (int i = start; i < start + visible; i++)
        {
            int k = i;
            var tab = z.At(k) with { Name = z.TabCaption(k) }; bool on = k == z.Page;
            var text = TitleText(tab.Name,Glass ? TitleContrast.Ink : ZoneSkin.Ink,on || z.Closed);
            text.TextAlignment = TextAlignment.Center; text.IsHitTestVisible = false;
            if (on) text.FontWeight=FontWeights.Bold;
            var button = Btn(tab.Name, () => ShowTab(z, k), "", "00000000");
            button.Tag = new TabHit(k);
            button.AllowDrop = true;
            var face = new DockPanel();
            var marker = G(tab.Root.Length == 0 ? "\uE80F" : "\uE8B7", 12, tab.Color != "" ? tab.Color : Glass ? "E4EBF3" : ZoneSkin.Accent);
            if (tab.Color.Length>0) marker.Tag=TitleContrast.FixedTabColor;
            marker.Margin = new(0, 0, 4, 0); face.Children.Add(marker);
            if (visible == 1 && count > 1)
            {
                var number = T($"{k + 1}/{count}", 11, ZoneMuted);
                number.Margin = new(4, 0, 0, 0); DockPanel.SetDock(number, Dock.Right); face.Children.Add(number);
            }
            if (tab.Sub != "")
            {
                text.Text = Path.GetFileName(tab.Sub);
                var parent = T(tab.Name,10,Glass ? TitleContrast.Ink : ZoneSkin.Ink);
                parent.FontFamily=text.FontFamily;parent.TextAlignment=TextAlignment.Center;
                face.Children.Add(TitleSize>16 ? text : new Viewbox { Child=Col(parent,text),StretchDirection=StretchDirection.DownOnly });
            }
            else face.Children.Add(text);
            var rail = Card(face, "00000000", 2);
            rail.BorderThickness = new(0, 0, 0, 2);
            button.Content = rail; button.Cursor = Cursors.Hand;
            if (on) UnderlineTab(button,text,tab.Color);
            button.Padding = Pad(4, 0); button.Margin = new(1, 4, 1, 4);
            button.MinHeight = 0; button.VerticalAlignment = VerticalAlignment.Stretch;
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.SizeChanged += (_, _) => rail.Width = Math.Max(1, button.ActualWidth - 10);
            System.Windows.Automation.AutomationProperties.SetHelpText(button,
                (tab.Root == "" ? L("图标页") : L("映射文件夹 ") + tab.Folder) + F("，第 {0} 个，共 {1} 个", k + 1, count) + (on ? L("，已选中") : ""));
            button.PreviewMouseRightButtonUp += (_, e) => { e.Handled = true; TabOptions(button, z, k); };
            button.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is Key.Apps || e.Key == Key.F10 && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                { e.Handled = true; TabOptions(button, z, k); }
                else if (e.Key == Key.Enter && k == z.Page)
                { e.Handled = true; Fold(z); }
                else if (e.Key is Key.Left or Key.Right)
                {
                    e.Handled = true; ShowTab(z, (k + count + (e.Key == Key.Left ? -1 : 1)) % count);
                    Dispatcher.InvokeAsync(() => { if (zones.TryGetValue(z.Id, out var host)) Descendants<Button>(host).FirstOrDefault(b => b.Tag is TabHit t && t.Index == z.Page)?.Focus(); });
                }
            };
            tabs.Children.Add(button);
        }
        var head = Columns((-toolWidth, add), (1, tabs), (-tools.Children.Count * toolWidth, tools)); head.Height = 40; head.Background = Brushes.Transparent;
        head.Margin = Pad(pad, 0);
        head.PreviewMouseWheel += (_, e) =>
        {
            if (count < 2 || e.Delta == 0) return;
            e.Handled = true; ShowTab(z, (z.Page + count + (e.Delta < 0 ? 1 : -1)) % count);
        };
        head.MouseRightButtonUp += (_, e) => { e.Handled = true; Options(); };
        return head;
    }
}

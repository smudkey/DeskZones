namespace DeskZones;

sealed partial class Desktop
{
    // One editor for both the title menu and Settings. Selection uses object identity,
    // so two folders with the same display name never share a settings target.
    void ZonePage(SettingsHost hub)
    {
        var available = layout.Zones.OrderByDescending(x => zones.ContainsKey(x.Id)).ToList();
        if (available.Count == 0)
        {
            hub.List(Col(Hint(L("暂无分区。可新建分区，或在布局管理中恢复。")),
                Row(Btn(L("新建分区"), () => hub.Child(() => NewZone(), L("新建分区"))),
                    Btn(L("管理布局"), () => hub.Child(Restore, L("管理布局"))))));
            return;
        }
        var d = hub.Window;
        var initial = available.FirstOrDefault(z => z.Id == prefs.SettingsZone) ?? available[0];
        int initialTab = Enumerable.Range(0,initial.Tabs.Count+1).FirstOrDefault(i => initial.At(i).Id == prefs.SettingsTab, initial.Page);
        var list = Col();
        var selector = new ComboBox
        {
            ItemsSource = available.Select(z => z.Caption).ToArray(),
            SelectedIndex = available.IndexOf(initial),
            Height = 38, Width = 234, VerticalContentAlignment = VerticalAlignment.Center
        };
        System.Windows.Automation.AutomationProperties.SetName(selector, L("选择分区"));
        var emblem=G("\uECA5",20,"FFFFFF");emblem.HorizontalAlignment=HorizontalAlignment.Center;
        var badge=Card(emblem,Palette.WindowsBlue,10);badge.Width=badge.Height=42;badge.Margin=new(0,0,12,0);
        var summary=T("",13,Secondary);summary.Margin=new(0,3,0,0);
        var title = Row(badge,Col(T(L("选择分区"), 15, Ink, true),summary));
        title.VerticalAlignment = VerticalAlignment.Center;
        var top = Card(Sides(title, selector), Palette.Surface, 11, 14);
        top.BorderBrush=B(Palette.Line);top.BorderThickness=new(1);
        hub.Top(top);
        var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        hub.Body.Children.Add(scroll);
        SettingGroup? group=null;
        void Section(string name)
        {
            group=null;
            var label = T(name, 15, Ink, true);
            label.Margin = new(2, 15, 0, 8);
            list.Children.Add(label);
        }
        void Line(string name, FrameworkElement control)
        {
            if (group==null) list.Children.Add(group=new SettingGroup());
            string glyph=DeskZones.Language.Source(name) switch
            {
                "显示方式"=>"\uE8A9", "排序方式"=>"\uE8CB", "分区底色" or "标签颜色"=>"\uE790",
                "12 小时制"=>"\uE823", _=>"\uE8F1"
            };
            group.Add(glyph,name,control);
        }
        void Choice(string label, string current, (string Key, string Name)[] values, Action<string> change)
        {
            var choice = new ComboBox
            {
                Width = 235, Height = 34, VerticalContentAlignment = VerticalAlignment.Center,
                ItemsSource = values.Select(x => x.Name).ToArray(),
                SelectedIndex = Math.Max(0, Array.FindIndex(values, v => v.Key == current))
            };
            System.Windows.Automation.AutomationProperties.SetName(choice, label);
            choice.SelectionChanged += (_, _) =>
            {
                var index = choice.SelectedIndex;
                if (index >= 0)
                    Try(() => change(values[index].Key));
            };
            Line(label, choice);
        }
        Button Launch(string label, Action action) => Btn(label, () => hub.Child(action, label),
            DeskZones.Language.Source(label) switch
            {
                "添加文件夹标签…"=>"\uE710","重命名" or "重命名标签…"=>"\uE8AC","调整大小…"=>"\uE740",
                "在资源管理器中打开当前位置"=>"\uE8B7", _=>""
            },pad:11);
        Button Leave(string label, Action action) => Btn(label, () => hub.Leave(action), pad: 11);
        void Actions(params Button[] options)
        {
            var row = new WrapPanel { Margin = new(0, group==null?0:8, 0, 2) };
            group=null;
            foreach (var b in options) { b.Margin = new(0, 0, 6, 5); row.Children.Add(b); }
            list.Children.Add(row);
        }
        void Render(int? requestedTab = null)
        {
            list.Children.Clear();
            if (selector.SelectedIndex < 0) return;
            var z = available[selector.SelectedIndex];
            emblem.Text=z.Calendar?"\uE787":z.Clock?"\uE823":z.Journal?"\uE70F":z.Portal?"\uE8B7":"\uECA5";
            badge.Background=B(Finish(ZoneSkin,94,z.Finish));
            summary.Text=z.Widget ? z.Caption : F("{0} 项",DisplayItems(z).Count);
            if (z.HasTabs) summary.Text+="   ·   "+F("全部 {0} 个标签",z.Tabs.Count+1);
            prefs.SettingsZone = z.Id;
            prefs.SettingsTab = z.At(requestedTab ?? z.Page).Id;
            Save();
            d.Status.Text = prefs.LockAll ? L("请先解除全局锁定") : L("更改即时保存");
            Section(L("外观与布局"));
            if (!z.Widget)
            {
                Choice(L("显示方式"), z.Display,
                    [("auto", L("默认视图")), ("grid", L("图标网格")), ("icons", L("仅图标")), ("list", L("文件列表"))],
                    mode => { SetView(z, mode); SaveNow(); hub.Saved(); });
                Choice(L("排序方式"), z.Sort,
                    [("auto", z.Portal ? L("默认顺序") : L("手动排列")), ("name", L("按名称")), ("time", L("最新修改优先"))],
                    mode => { OrderZone(z, mode); SaveNow(); hub.Saved(); });
            }
            if (Glass && !TransparentZones) Choice(L("分区底色"), z.Finish, Finishes, value => { z.Finish = value; Draw(); SaveNow(); hub.Saved(); });
            var edit = new List<Button>();
            if (!Locked(z))
            {
                if (!z.Widget) edit.Add(Launch(L("重命名"), () => RenameZone(z)));
                if (zones.ContainsKey(z.Id)) edit.Add(Launch(L("调整大小…"), () => SizeDialog(z)));
            }
            if (!prefs.LockAll)
                edit.Add(Btn(z.Locked ? L("解锁分区") : L("锁定分区"), () =>
                {
                    ToggleLock(z); SaveNow(); Render(requestedTab); hub.Saved();
                }, z.Locked ? "\uE785" : "\uE72E"));
            if (edit.Count > 0) Actions(edit.ToArray());

            if (z.Clock || z.Calendar)
            {
                Section(z.Caption);
                var hours = Switch(L("12 小时制"), z.TwelveHour);
                hours.Click += (_,_)=> {z.TwelveHour=hours.IsChecked==true; Draw(true,z); SaveNow(); hub.Saved();};
                Line(L("12 小时制"),hours);
            }
            else if (z.Journal)
            {
                Section(L("待办与速记"));
                Actions(Launch(L("记录库"), () => MemoLibrary()), Launch(L("已归档记录"), () => MemoLibrary(true)));
            }
            else
            {
                if (z.HasTabs)
                {
                    Section(L("文件夹标签"));
                    int i = requestedTab != null && requestedTab >= 0 && requestedTab <= z.Tabs.Count ? requestedTab.Value : z.Page;
                    var tab = z.At(i);
                    var tabs = Enumerable.Range(0, z.Tabs.Count + 1).Select(k => (k.ToString(), z.TabCaption(k))).ToArray();
                    Choice(L("切换标签"), i.ToString(), tabs, key =>
                    {
                        ShowTab(z, int.Parse(key)); SaveNow(); Render();
                    });
                    Choice(L("标签颜色"), tab.Color, TabColors.Select(c => (c.Value, c.Name)).ToArray(), color =>
                    {
                        z.Replace(i, z.At(i) with { Color = color }); ShowTab(z, z.Page); SaveNow(); hub.Saved();
                    });
                    var manage = new List<Button> { Launch(L("重命名标签…"), () => RenameTab(z, i)) };
                    if (tab.Root != "")
                    {
                        if (i > (z.HasHome ? 1 : 0)) manage.Add(Btn(L("向左移动"), () => { MoveTab(z, i, i - 1); Render(i - 1); }));
                        if (i < z.Tabs.Count) manage.Add(Btn(L("向右移动"), () => { MoveTab(z, i, i + 1); Render(i + 1); }));
                        manage.Add(Launch(L("重新定位"), () => Map(z, i)));
                        if (z.Tabs.Count > 0) manage.Add(Launch(L("移除标签（保留文件夹）"), () => RemoveTab(z, i)));
                    }
                    Actions(manage.ToArray());
                    if (tab.Root != "")
                    {
                        var folder = new List<Button> {
                            Launch(L("在资源管理器中打开当前位置"), () => OpenFolder(tab.Folder)),
                            Leave(L("搜索此文件夹及子目录…"), () => FindWindow(false, new(z, i, tab))) };
                        if (tab.Sub != "") folder.Add(Launch(L("返回映射根目录"), () =>
                        {
                            z.Replace(i, z.At(i) with { Sub = "" }); ShowTab(z, i, true);
                        }));
                        Actions(folder.ToArray());
                    }
                }
                Section(L("分区操作"));
                var tools = new List<Button> { Launch(L("添加文件夹标签…"), () => ChooseTabs(z)) };
                if (!z.Portal)
                {
                    if (z.Id == "inbox") tools.Add(Leave(L("分类浏览"), BrowseTypes));
                    if (z.Id == "fav" || z.Id == "apps" && HasFavorites) tools.Add(Launch(L("挑选常用应用"), PickFav));
                    if (Members(z).Any(e => e.Source == "个人桌面"))
                        tools.Add(Leave(z.Id == "inbox" ? L("预览收件区归档") : L("预览本区归档"),
                            () => OpenPlan(Members(z).Where(e => e.Source == "个人桌面").ToList())));
                }
                if (lastGroup != null && (lastGroup.Value.Zone==null || layout.Zones.Contains(lastGroup.Value.Zone)))
                    tools.Add(Launch(L("撤销上次分组    Ctrl+Z"), UndoGroup));
                Actions(tools.ToArray());
            }
            if (CanRemoveZone(z))
            {
                var label=L("删除此分区…");
                var remove=Btn(label,()=>hub.Child(()=>RemoveZone(z),label),"\uE74D",
                    Palette.Night?"452730":"FDECEC",Palette.Night?"FFB8B8":"AA2929",11);
                var description=Hint(z.Journal ? L("待办和速记会保留在记录库中。") : z.Widget ?
                    L("可在「布局管理」中恢复删除前的布局。") : L("只移除分区，保留磁盘上的文件。"));
                description.Margin=new(0,0,12,0);
                var strip=Card(Sides(description,remove),"00000000",0);
                strip.Margin=new(0,13,0,6);strip.Padding=new(0,12,0,0);
                strip.BorderThickness=new(0,1,0,0);strip.BorderBrush=B(Palette.Line);
                list.Children.Add(strip);
            }
        }
        selector.SelectionChanged += (_, _) => { Render(); scroll.ScrollToTop(); Motion.Enter(list); };
        Render(initialTab);
        if (Embedded || floating) d.Actions.Children.Add(Leave(L("打开收纳面板"), Reveal));
    }
}

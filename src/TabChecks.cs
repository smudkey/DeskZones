namespace DeskZones;

sealed partial class Desktop
{
    async Task CheckFolderTabs(Action<bool, string> check)
    {
        var root = Path.Combine(paths.Home, "..", "TabSample");
        string Sample(string folder)
        {
            var full = Path.GetFullPath(Path.Combine(root, folder));
            Directory.CreateDirectory(full);
            return full;
        }
        var it = Sample("IT"); var servers = Sample("Servers"); var tickets = Sample("Tickets");
        var sub = Sample(@"Servers\验收资料");
        File.WriteAllText(Path.Combine(sub, "已验收.txt"), "test only");
        foreach (var n in new[] { "操作手册.pdf", "常用链接.docx", "技术支持.pdf", "硬件清单.xlsx", "入职介绍.pptx" })
            File.WriteAllText(Path.Combine(it, n), "test only");
        File.WriteAllText(Path.Combine(servers, "部署清单.xlsx"), "sample");
        File.WriteAllText(Path.Combine(tickets, "工单记录.txt"), "sample");
        var z = new Zone { Name = "IT", Root = it, X = 24, Y = 24, Width = 518, Height = 153, Finish = "iris", Sort = "name" };
        async Task Ready(Func<bool> predicate, string label)
        {
            for (int n = 0; n < 100 && (loading || !predicate()); n++) await Task.Delay(50);
            check(!loading && predicate(), label);
        }
        void Pick(string label)
        {
            var button = Descendants<Button>(zones[z.Id]).Single(b => b.Tag is TabHit && System.Windows.Automation.AutomationProperties.GetName(b) == label);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        AppendFolders(z, [servers, tickets, servers]);
        check(z.Page == 0 && z.Tabs.Count == 2, "multi-folder setup keeps first folder and skips duplicate paths");
        AddZone(z);
        AddTabs(z, [servers]);
        await Ready(() => z.Page == 1 && Members(z).Count == 2 && catalog.ContainsKey(tickets), "multiple local folder tabs, duplicate ignored");
        var initial = Area(z);
        await Task.Delay(180);
        Pick("IT"); await Task.Delay(420);
        check(z.Page == 0 && z.Tabs.Count == 2 && Members(z).Count == 5 && Members(z).All(e => e.Mapped) && shell!.At(z.Id, initial), "existing folder becomes first tab");
        check(Descendants<Button>(zones[z.Id]).Count(b => b.Tag is TabHit && b.ActualWidth > 80) == 3, "three visible clickable tabs");
        async Task CaptureHeader(string name)
        {
            var border = zones[z.Id];
            foreach (bool over in new[] { true, false })
            {
                border.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount)
                {
                    RoutedEvent = over ? Mouse.MouseEnterEvent : Mouse.MouseLeaveEvent
                });
                await Task.Delay(over ? 150 : 300);
                CaptureNative(name + (over ? "-hover" : ""));
            }
        }
        await CaptureHeader("tabs-it");
        TabOptions(zones[z.Id], z, 1);
        await Task.Delay(180);
        if (FluentMenu.Latest == null || !FluentMenu.Latest.TryGetTarget(out var menu)) throw new IOException("Missing tab menu");
        var tabCommands = menu.Items.OfType<MenuItem>().ToArray();
        check(tabCommands.Length <= 7 && System.Windows.Automation.AutomationProperties.GetName(tabCommands.Last()) == L("删除此分区…") && System.Windows.Automation.AutomationProperties.GetName(tabCommands[0]) == L("分区设置…"),
            "short tab menu opens settings first");
        menu.IsOpen = false;
        _ = Dispatcher.BeginInvoke(() => tabCommands[0].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)));
        Sheet? Editor() => Application.Current.Windows.OfType<Sheet>().FirstOrDefault(w => w.IsVisible);
        await Ready(() => Editor() != null, "tab settings opened");
        await Task.Delay(200);
        var editor = Editor()!;
        ComboBox Setting(string name) => Descendants<ComboBox>(editor).Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == name);
        check((string)Setting("切换标签").SelectedItem == "Servers" && z.Page == 0, "inactive tab settings do not navigate");
        Setting("标签颜色").SelectedIndex = 1;
        check(z.At(1).Color == "55B3FF" && z.At(0).Color == "" && z.Page == 0, "color applies only to requested tab");
        var move = Descendants<Button>(editor).Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == "向右移动");
        move.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(z.At(2).Root == servers && (string)Setting("切换标签").SelectedItem == "Servers" && z.Page == 0, "moving a tab keeps settings on it");
        Descendants<Button>(editor).Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == "向左移动")
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Setting("标签颜色").SelectedIndex = 0;
        editor.Close(); await Task.Delay(200);
        async Task TabClick(string label, int clicks)
        {
            var button = Descendants<Button>(zones[z.Id]).Single(b => b.Tag is TabHit && System.Windows.Automation.AutomationProperties.GetName(b) == label);
            CompleteTabClick(z, button, clicks);
            await Task.Delay(100);
        }
        await TabClick("IT", 1); await TabClick("IT", 2);
        check(z.Closed && z.Page == 0 && Area(z).Height == 42 && shell!.At(z.Id, Area(z)), "double-click selected tab collapses its native partition");
        await CaptureHeader("tabs-folded");
        await TabClick("Servers", 1);
        check(z.Closed && z.Page == 1, "single click on inactive tab switches without expanding");
        await TabClick("Servers", 2);
        check(!z.Closed && z.Page == 1 && Area(z) == initial && shell!.At(z.Id, initial), "second click after tab switch expands the chosen folder");
        await TabClick("Servers", 3); await TabClick("Servers", 4);
        check(z.Closed && z.Page == 1, "next double click collapses again");
        await TabClick("IT", 1); await TabClick("Tickets", 2);
        check(z.Closed && z.Page == 2, "fast clicks on different tab names do not toggle");
        await TabClick("Tickets", 1); await TabClick("Tickets", 2);
        check(!z.Closed && Area(z) == initial, "repeated double clicks restore original size");
        Pick("Servers"); await Task.Delay(150);
        OpenEntry(Members(z).Single(e => e.Folder), z);
        await Ready(() => Members(z).Count == 1 && Members(z)[0].Name == "已验收.txt", "navigate inside a single tab");
        await Task.Delay(250);
        CaptureNative("tabs-servers");
        check(Descendants<Button>(zones[z.Id]).Any(b => System.Windows.Automation.AutomationProperties.GetName(b).StartsWith("上一级")) &&
            Descendants<TextBlock>(zones[z.Id]).Any(t => t.Text == "已验收.txt" && t.TranslatePoint(new Point(0,t.ActualHeight), zones[z.Id]).Y < z.Height), "subfolder navigation and filename visible");
        Pick("Tickets"); await Task.Delay(250);
        check(Members(z).Single().Name == "工单记录.txt" && Area(z) == initial, "switch folder in place with unchanged bounds");
        CaptureNative("tabs-tickets");
        Pick("Servers"); await Task.Delay(100);
        check(z.Folder == sub && z.CurrentRoot == servers, "return to independent subdirectory");
        SaveNow();
        var stored = store.Load<Layout>("layout")!.Zones.Single(t => t.Id == z.Id);
        check(stored.Page == z.Page && stored.Folder == sub && stored.At(2).Root == tickets, "selected tab and paths restored from SQLite");
        GoUp(z);
        await Ready(() => z.Folder == servers && Members(z).Count == 2, "up navigates within selected tab");
        z.Width = 245; Draw(); await Task.Delay(130);
        check(Descendants<Button>(zones[z.Id]).Any(b => b.Tag is TabHit t && t.Index == 1 && b.ActualWidth > 65) &&
            Descendants<Button>(zones[z.Id]).Any(b => System.Windows.Automation.AutomationProperties.GetName(b) == "全部 3 个标签"),
            "narrow group shows active tab and overflow list");
        await CaptureHeader("tabs-narrow");
        z.Width = initial.Width;
        MoveTab(z, 1, 0);
        check(z.Page == 0 && z.Folder == servers && z.At(1).Root == it, "reorder mapped tabs");
        RemoveTab(z, 0);
        check(z.Folder == it && z.Tabs.Count == 1 && File.ReadAllText(Path.Combine(sub, "已验收.txt")) == "test only", "remove first tab, keep files");
        var group = layout.Zones.Single(t => t.Id == "inbox");
        var before = Members(group).Select(e => e.Key).ToHashSet();
        AddTabs(group, [it, tickets]);
        check(group.HasHome && group.Portal && before.SetEquals(Inbox().Select(e => e.Key)), "desktop grouping preserved behind folder tab");
        ShowTab(group, 0);
        check(!group.Portal && before.SetEquals(Members(group).Select(e => e.Key)), "original icon page restored");
        RemoveTab(group, 2); RemoveTab(group, 1);
        check(!group.HasTabs && !group.Portal, "last additional tab restores original title");
    }
}

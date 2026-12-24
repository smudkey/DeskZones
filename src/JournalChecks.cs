namespace DeskZones;

sealed partial class Desktop
{
    async Task JournalChecks()
    {
        var log = Path.Combine(paths.Home, "..", "journal.txt");
        void Check(bool success, string label)
        {
            File.AppendAllText(log, (success ? "PASS " : "FAIL ") + label + Environment.NewLine);
            if (!success) throw new IOException(label);
        }
        static string Name(DependencyObject o) => System.Windows.Automation.AutomationProperties.GetName(o);
        static void Click(DependencyObject parent, string name)
        {
            var b = Descendants<Button>(parent).FirstOrDefault(b => b.IsVisible && b.IsEnabled && Name(b) == name)
                ?? throw new IOException("Missing " + name);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        async Task<Sheet> Modal(Action open)
        {
            _ = Dispatcher.BeginInvoke(open);
            for (int i = 0; i < 60; i++)
            {
                await Task.Delay(50);
                if (Application.Current.Windows.OfType<Sheet>().LastOrDefault(w => w.IsVisible) is Sheet d)
                { await Task.Delay(200); return d; }
            }
            throw new IOException("Dialog not opened");
        }
        async Task Command(Action open, string name)
        {
            open(); await Task.Delay(170);
            if (FluentMenu.Latest == null || !FluentMenu.Latest.TryGetTarget(out var menu)) throw new IOException("Menu missing");
            var item = menu.Items.OfType<MenuItem>().Single(m => Name(m) == name);
            menu.IsOpen = false; item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        }
        var original = SaveNamed("文件工作区");
        var pathsBefore = Inbox().Select(e => e.Path).ToArray();
        var inbox = layout.Zones.Single(z => z.Id == "inbox");
        var file = Inbox().First(e => e.Name == "预算表.xlsx");
        await Task.Delay(280);
        Check(JournalZone == null && !prefs.QuickKeys, "existing profile stays opt-in");
        Click(content, "待办与速记"); await Task.Delay(260);
        var zone = JournalZone!;
        Border Host() => zones[zone.Id];
        Check(Host().ActualHeight >= 112 && !zone.Closed && !layout.Zones.Any(z => z != zone && zones.ContainsKey(z.Id) && Area(z).IntersectsWith(Area(zone))), "journal uses free space without overlap");
        Check(ReadDrop(zone, new DataObject(DataFormats.FileDrop, new[] { file.Path }), DragDropEffects.Link) == null, "not a file move target");
        var fileTile = Descendants<Border>(zones[inbox.Id]).First(b => b.Focusable && b.DataContext is Entry e && e.Key == file.Key);
        var edit = await Modal(() => _ = Command(() => AppFileMenu(fileTile, file, inbox), "为此文件建待办"));
        var input = Descendants<TextBox>(edit).Single(t => Name(t) == "记录内容");
        input.Text = ""; Click(edit, "保存");
        Check(edit.IsVisible && !journal.Items.Any(), "empty task rejected");
        input.Text = "核对客户版预算表";
        Click(edit, "今天"); await Task.Delay(150); Capture((FrameworkElement)edit.Content, "task-editor");
        Click(edit, "保存"); await Task.Delay(180);
        var task = journal.Items.Single();
        Check(task.Link == file.Path && task.Due == DateTime.Today && !task.Note && File.Exists(file.Path), "link and date persisted without moving the file");
        journal.Write(new Memo("a", "整理项目交付清单", false, DateTime.UtcNow, Due: DateTime.Today.AddDays(1)));
        journal.Write(new Memo("b", "同步本周设计评审记录", false, DateTime.UtcNow));
        journal.Write(new Memo("c", "汇总上周反馈", false, DateTime.UtcNow, Done: true));
        journal.Write(new Memo("d", "周三评审要点\n确认封面与附件，保留一份内部副本。", true, DateTime.UtcNow, Pinned: true));
        Draw(true, zone); await Task.Delay(220);
        Click(Host(), "标记完成 · 核对客户版预算表"); await Task.Delay(150);
        Check(new JournalStore(store).Items.Single(m => m.Id == task.Id).Done, "checkmark survives database reopen");
        Click(Host(), "重新打开待办 · 核对客户版预算表"); await Task.Delay(180);
        Check(Descendants<TextBlock>(Host()).Any(t => t.Text == "已完成 1/4"), "progress reflects active tasks only");
        var apps = layout.Zones.First(z => z.Id == "fav");
        SetView(apps, "icons"); await Task.Delay(440);
        Check(Descendants<Border>(zones[apps.Id]).Any(b => b.DataContext is Entry && b.ToolTip != null && !Descendants<TextBlock>(b).Any()), "icon-only items retain tooltips");
        Capture(content, "tasks");
        var note = await Modal(QuickNote);
        Descendants<TextBox>(note).Single(t => Name(t) == "记录内容").Text = "客户回访\n下次演示时补充离线使用说明。";
        Click(note, "保存"); await Task.Delay(230);
        Check(zone.NotesPage && journal.List(true, false).Count == 2, "quick capture opens notes");
        Capture(content, "notes");
        var entry = journal.Items.Single(m => m.Title == "客户回访");
        var more = Descendants<Button>(Host()).Last(b => Name(b) == "更多操作");
        await Command(() => more.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)), "转为待办"); await Task.Delay(230);
        Check(!zone.NotesPage && journal.List(false, false).Any(m => m.Id == entry.Id && m.Text == entry.Text), "note to task preserves text");
        await Command(() => JournalMenu(zone, Host()), "归档已完成待办");
        Check(new JournalStore(store).List(null, true).Single().Id == "c" && journal.List(false, false).Count == 4, "archive completed only");
        UpdateMemo(journal.Items.Single(m => m.Id == "c") with { Archived = false });
        UpdateMemo(task with { Archived = true });
        var history = await Modal(() => MemoLibrary(true));
        var query = Descendants<TextBox>(history).First(); query.Text = "预算表.xlsx";
        await Task.Delay(180);
        Check(history.Status.Text == "1 条记录", "find archived entry by linked path");
        Capture((FrameworkElement)history.Content, "library");
        await Command(() => Click(history, "更多操作"), "恢复记录"); await Task.Delay(130);
        Check(journal.List(false, false).Any(m => m.Id == task.Id), "restore archived task");
        history.Close();
        var search = await Modal(Search);
        var field = Descendants<TextBox>(search).First(); var list = Descendants<ListBox>(search).Single();
        field.Text = "收件区"; await Task.Delay(410);
        Check(list.Items.Count == Inbox().Count, "find items by zone");
        field.Text = Path.GetDirectoryName(file.Path)!; await Task.Delay(400);
        Check(list.Items.OfType<ListBoxItem>().Any(row => row.Tag is Entry e && e.Path == file.Path), "find items by path");
        search.Close();
        LoadWorkspace(original); await Task.Delay(450);
        Check(JournalZone == null && new JournalStore(store).Items.Count() == 6, "layout rollback does not roll back records");
        ShowJournal(); await Task.Delay(280);
        Check(layout.Zones.Count(z => z.Journal) == 1 && journal.List(false, false).Count == 5, "single journal after restore");
        SetLanguage("en"); await Task.Delay(200); Capture(content, "tasks-en");
        Check(Descendants<Button>(content).Any(b => Name(b) == "Tasks") && journal.Items.Any(m => m.Title == "客户回访"), "language independent content");
        SetLanguage("zh-CN");
        Embed(); await Task.Delay(420);
        Check(Embedded && shell!.At(zone.Id, Area(JournalZone!)), "journal embedded in Explorer");
        CaptureNative("journal-native");
        Click(Host(), "速记"); await Task.Delay(180);
        Check(JournalZone!.NotesPage && shell!.Valid, "native notes switch");
        Reveal();
        await Task.Delay(150);
        var settings = await Modal(() => _ = Command(() => JournalMenu(JournalZone!, Host()), "分区设置…"));
        Check(!Descendants<ComboBox>(settings).Any(b => Name(b) == "排序方式") &&
            Descendants<Button>(settings).Any(b => Name(b) == "已归档记录"), "journal editor keeps history without file-only options");
        var confirm = await Modal(()=>Click(settings, "删除此分区…"));
        Check(confirm != settings && Descendants<TextBlock>(confirm).Any(t => t.Text.Contains("待办和速记会保留")), "journal removal explains record retention");
        Click(confirm, "删除分区"); await Task.Delay(180);
        settings.Close(); await Task.Delay(120);
        Check(JournalZone == null && new JournalStore(store).Items.Count() == 6, "removing the zone preserves all entries");
        Check(pathsBefore.All(File.Exists) && pathsBefore.ToHashSet().SetEquals(Inbox().Select(e => e.Path)), "files unchanged after all operations");
        File.AppendAllText(log, "OK" + Environment.NewLine);
    }
}

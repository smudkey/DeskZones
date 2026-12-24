namespace DeskZones;

sealed partial class Desktop
{
    // This entry point only runs with --check-release, against an isolated sample profile.
    async Task ReleaseChecks()
    {
        var log = Path.Combine(paths.Home, "..", "release.txt");
        void Log(string message) => File.AppendAllText(log, message + Environment.NewLine);
        void Check(bool success, string label)
        {
            Log((success ? "PASS " : "FAIL ") + label);
            if (!success) throw new IOException(label);
        }
        var primary = new DisplayTarget("primary", true, 0, 0, 1920, 1040, 1);
        var left = new DisplayTarget("left", false, -2560, -180, 2560, 1380, 1.5);
        Check(DisplayTarget.Choose([primary, left], "left").Pixels(new(100, 40, 260, 112)) == new Rect(-2410, -120, 390, 168),
            "simulated negative-origin display at 150%");
        Check(DisplayTarget.Choose([primary], "left") == primary && DisplayTarget.Choose([primary, left], "left") == left, "simulated disconnect and return");
        foreach (var target in DisplayTarget.Screens()) Log("LIVE " + target.Label);
        var inbox = layout.Zones.Single(z => z.Id == "inbox");
        var first = Inbox().First();
        Place([first.Key], layout.Zones.Single(z => z.Id == "dirs"), null);
        Check(undoLink.Visibility == Visibility.Visible, "undo action offered immediately");
        undoLink.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(Group(first) == "inbox" && File.Exists(first.Path) && lastGroup == null, "undo grouping leaves source intact");
        layout.ManualPosition = true;
        var zone = new Zone { Name = "溪岸项目", X = 458, Y = 20, Width = 406, Height = 248, Sort = "name" };
        string Folder(string name) => Directory.CreateDirectory(Path.GetFullPath(Path.Combine(paths.Home, "..", name))).FullName;
        string client = Folder("客户交付"), drafts = Folder("内部草稿");
        string sub = Directory.CreateDirectory(Path.Combine(client, "验收资料")).FullName;
        string proof = Path.Combine(sub, "签收凭证.txt");
        File.WriteAllText(proof, "溪岸项目 · 验收通过");
        foreach (var label in new[] { "内部评审版", "客户确认版" })
            File.WriteAllText(Path.Combine(client, "溪岸项目-交付清单-" + label + ".docx"), "sample");
        AppendFolders(zone, [client,drafts]);
        zone.Replace(1, zone.At(1) with { Color = "38C694" });
        zone.TabIndex = 1; layout.Zones.Add(zone);
        await Reload(); Draw(); await Task.Delay(250);
        var host = zones[zone.Id];
        var titles = Descendants<FileCaption>(host).Where(c=>c.DataContext is Entry {Folder:false})
            .Select(c=>(TextBlock)c.Child).ToList();
        Log("Rendered documents: "+string.Join(" | ",titles.Select(t=>t.Text)));
        Check(titles.Count==2 && titles.Any(t=>t.Text.Contains("内部")) && titles.Any(t=>t.Text.Contains("客户")) &&
            titles.All(t=>t.Text.Contains('…') && t.Text.EndsWith(".docx") && t.ActualHeight<2*t.FontSize &&
                t.TranslatePoint(new Point(0,t.ActualHeight),host).Y<zone.Height),
            "distinct versions remain identifiable on one line with their extension");
        Capture(content, "versions");
        var data = new DataObject(DataFormats.FileDrop, new[] { first.Path });
        Check(RouteDrop(host, data, DragDrop.PreviewDragEnterEvent) == DragDropEffects.Copy &&
            dropHint?.Contains("客户交付")==true && Descendants<Button>(host).Any(t=>t.Tag is TabHit && t.IsVisible),
            "active folder is targeted without hiding other tabs");
        await Task.Delay(120); Capture(content, "folder-ready"); RouteDrop(host, data, DragDrop.PreviewDragLeaveEvent);
        zone.Width = 245; zone.Height = 112; Draw(); await Task.Delay(180);
        host = zones[zone.Id];
        var visible = Descendants<Border>(host).First(b => b.Focusable && b.DataContext is Entry);
        Check(Lists(zone) && visible.TranslatePoint(new Point(0,visible.ActualHeight),host).Y <= zone.Height &&
            Descendants<TextBlock>(visible).Any(t => t.Text.Contains("客户确认版") && t.Text.EndsWith(".docx") && t.ActualWidth > 70 && t.IsVisible), "245 x 112 contains full list row and filename");
        Capture(content, "narrow");
        zone.Width = 406; zone.Height = 248; Draw();
        var root = Mappings().First(m => m.Tab.Root == client);
        foreach (int i in Enumerable.Range(0,4))
        {
            if (i == 1) zone.Replace(1, root.Tab with { Sub = sub });
            if (i == 3) zone.Replace(1, root.Tab);
            ShowTab(zone, i == 2 ? 2 : 1);
            var tree = await Task.Run(() => ReadTree(zone.At(1), default));
            var hits = Find(tree.Items, "签收凭证", 0, prefs, [], default);
            Check(hits.Count == 1 && hits[0].Path == proof, "recursive search state " + i);
        }
        Check(ReadTree(new("missing", Path.Combine(client,"missing")), default).Error != "", "unavailable root reported");
        using (var stop = new CancellationTokenSource())
        {
            stop.Cancel(); bool cancelled = false;
            try { ReadTree(root.Tab, stop.Token); } catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "cancel traversal");
        }
        _ = Dispatcher.BeginInvoke(() => FindWindow(false, root));
        await Task.Delay(240);
        var find = Application.Current.Windows.OfType<Sheet>().Single(d => d.IsVisible);
        try
        {
            var field = Descendants<TextBox>(find).First();
            field.Text = "内部"; field.Text = "签收凭证";
            var list = Descendants<ListBox>(find).Single();
            for (int i = 0; i < 80 && (list.Items.Count != 1 || !list.IsEnabled); i++) await Task.Delay(50);
            Check((list.SelectedItem as ListBoxItem)?.Tag is Entry hit && hit.Path == proof, "latest search wins in live WPF dialog");
            await Task.Delay(200); Capture((FrameworkElement)find.Content, "deep-search");
            Descendants<Button>(find).Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == "在分区中显示")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        finally { if (find.IsVisible) find.Close(); }
        await Task.Delay(650);
        Check(zone.Folder == sub && drawn[zone.Id].Entries.Single().Path == proof &&
            Descendants<Border>(zones[zone.Id]).Any(b => b.DataContext is Entry entry && entry.Path == proof && b.ActualHeight > 0),
            "search jumps to correct tab and subfolder");
        Capture(content, "located");
        var focused = Descendants<Border>(zones[zone.Id]).First(b => b.Focusable && b.DataContext is Entry);
        focused.Focus();
        ShowTab(zone, 2); await Task.Delay(100); ShowTab(zone, 1); await Task.Delay(180);
        Check(drawn[zone.Id].Focus == Entry.Identity(proof), "file focus key retained per tab");
        var tabId = zone.At(1).Id;
        MoveTab(zone, 1, 2);
        var saved = store.Load<Layout>("layout")!.Zones.Single(z => z.Id == zone.Id);
        Check(saved.Page == 2 && saved.At(2).Id == tabId && saved.At(2).Color == "38C694" && saved.Folder == sub, "identity, colour, location persist through reorder");
        await MeasureTabs(zone, Log, Check);
        Log("OK");
    }

    async Task MeasureTabs(Zone zone, Action<string> log, Action<bool,string> check)
    {
        async Task Frame()
        {
            var next = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Render(object? sender, EventArgs args) => next.TrySetResult();
            CompositionTarget.Rendering += Render;
            try { await next.Task.WaitAsync(TimeSpan.FromSeconds(2)); }
            finally { CompositionTarget.Rendering -= Render; }
        }
        // Generated directory entries isolate switch cost from disk enumeration.
        foreach (int count in new[] { 3, 10, 30 })
        foreach (int n in new[] { 200, 2000 })
        {
            zone.Tabs.Clear(); zone.TabIndex = 0;
            var roots = Enumerable.Range(1, count - 1).Select(i => Path.GetFullPath(Path.Combine(paths.Home, "..", $"项目{i}"))).ToArray();
            AppendFolders(zone, roots);
            foreach (var dir in roots.Take(2))
                catalog[dir] = Enumerable.Range(1,n).Select(i => new Entry(Path.Combine(dir,$"清单-{i:D4}.txt"), "项目", false, DateTime.UnixEpoch, true)).ToList();
            ShowTab(zone, 1); await Frame();
            var scroll = drawn[zone.Id].Scroller!;
            scroll.ScrollToVerticalOffset(420); await Task.Delay(130);
            ShowTab(zone, 2); await Frame(); ShowTab(zone, 1); await Task.Delay(130);
            check(Math.Abs(drawn[zone.Id].Scroller!.VerticalOffset - 420) < 2, $"scroll restored {count}/{n}");
            var initial = zones["inbox"]; int rebuilt = 0;
            int writes = settingsCommits;
            var times = new List<double>();
            for (int i = 0; i < 16; i++)
            {
                var timer = Stopwatch.StartNew();
                ShowTab(zone, i % 2 == 0 ? 2 : 1);
                await Frame();
                times.Add(timer.Elapsed.TotalMilliseconds);
                if (initial != zones["inbox"]) rebuilt++;
            }
            await Task.Delay(560);
            times.Sort();
            log($"WPF tabs={count} items={n} switches=16 P50={times[7]:F2}ms P95={times[15]:F2}ms private={Process.GetCurrentProcess().PrivateMemorySize64 / 1048576d:F1}MiB settingsCommits={settingsCommits-writes} inboxRebuilt={rebuilt}");
            check(rebuilt == 0 && settingsCommits - writes is > 0 and < 16, $"reuse inbox and coalesce settings {count}/{n}");
        }
    }
}

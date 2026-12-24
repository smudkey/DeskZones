namespace DeskZones;

sealed partial class Desktop
{
    async Task ReviewViews()
    {
        var log = Path.Combine(paths.Home, "..", "views.txt");
        void Check(bool good, string label)
        {
            File.AppendAllText(log, (good ? "PASS " : "FAIL ") + label + Environment.NewLine);
            if (!good) throw new IOException(label);
        }
        void Visit(Action show, string name, Func<Sheet, Task>? check = null)
        {
            Exception? failure = null;
            bool visited = false;
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(async () =>
            {
                var sheet = Application.Current.Windows.OfType<Sheet>().Single();
                try
                {
                    await Task.Delay(170); if (check != null) await check(sheet); await Task.Delay(260);
                    Capture((FrameworkElement)sheet.Content, name); visited = true;
                }
                catch (Exception e) { failure = e; }
                finally { sheet.Close(); }
            }));
            show(); if (failure != null) throw failure;
            Check(visited, name + " render");
        }
        async Task Query(Sheet s)
        {
            var field = Descendants<TextBox>(s).First();
            var list = Descendants<ListBox>(s).First();
            field.Text = "ysb"; await Task.Delay(180);
            Check(list.Items.Count == 1 && ((list.SelectedItem as ListBoxItem)?.Tag as Entry)?.Name == "预算表.xlsx", "initials search result");
            field.Text = "no-match-search-test"; await Task.Delay(140);
            Check(list.Items.Count == 0 && list.SelectedIndex == -1, "unmatched query clears results");
            field.Clear(); await Task.Delay(160);
            var filter = Descendants<Button>(s).Single(x => System.Windows.Automation.AutomationProperties.GetName(x) == "收件区");
            filter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(170);
            Check(list.Items.Count == 8, "inbox scope");
            list.SelectedItem = list.Items.OfType<ListBoxItem>().First(i => (i.Tag as Entry)?.Name == "湖畔.jpg");
            await Task.Delay(310);
            Check(Descendants<Image>(s).Any(i => i.Source is BitmapSource bmp && bmp.PixelWidth > 320), "inline preview");
        }
        var all = Candidates();
        var inbox = Inbox().Select(e => e.Key).ToHashSet();
        var file = Inbound();
        Entry Inbound() => Inbox().First(e => e.Name == "预算表.xlsx");
        prefs.Aliases[file.Key] = "本周费用"; prefs.Recent[file.Key] = DateTime.UtcNow.Ticks;
        Check(Find(all, "本周费用", 4, prefs, inbox, default).Single().Key == file.Key, "recent plus alias");
        Check(Find(all, "", 5, prefs, inbox, default).Count == 1 && Find(all, "", 3, prefs, inbox, default).Count == 6, "fixed and folders");
        var zone = layout.Zones.Single(z => z.Id == "inbox");
        var entries = Members(zone);
        ChooseRange(zone, entries[0], ModifierKeys.None); ChooseRange(zone, entries[2], ModifierKeys.Shift);
        Check(selection.SetEquals(entries.Take(3).Select(x => x.Key)) && selectionBar != null, "shift range selection");
        ChooseRange(zone, entries[1], ModifierKeys.Control);
        Check(selection.Count == 2 && !selection.Contains(entries[1].Key), "control removes one");
        ChooseAll(zone);
        Check(selection.Count == 8 && Chosen().All(PersonalFile), "select only current zone");
        var priorFixed = new HashSet<string>(prefs.Fixed);
        PinFiles(Chosen(), true); Check(archive.Suggest(Chosen(), prefs).Rows.All(r => !r.Valid), "bulk pin protects files");
        PinFiles(Chosen(), false); prefs.Fixed = priorFixed; SaveNow(); Draw(); ClearSelection();
        Check(selectionBar == null, "batch bar dismissed");
        ChooseRange(zone, entries[0], ModifierKeys.None); ChooseRange(zone, entries[2], ModifierKeys.Shift);
        await Task.Delay(220); Capture(content, "batch-light"); ClearSelection();
        var ws = SaveNamed("日常办公");
        bool duplicate = false; try { SaveNamed(" 日常办公  "); } catch (IOException) { duplicate = true; }
        Check(duplicate && Library().Count == 1, "unique layout name");
        var place = layout.Zones.First(v => v.Id == "dirs");
        Place([file.Key], place, null);
        var second = SaveNamed("项目交付");
        Check(Group(file) == "dirs" && File.Exists(file.Path), "group only, no disk move");
        LoadWorkspace(ws); await Task.Delay(180);
        Check(Group(file) == "inbox" && store.Load<Workspace>("prior-workspace")!.Panel.Items[file.Key].Group == "dirs", "recover previous workspace");
        Check(Library().Single(w => w.Name == second.Name).Panel.Items[file.Key].Group == "dirs", "layout library persisted independently");
        Check(prefs.Fixed.SetEquals(priorFixed) && Inbox().Count == 8, "pinned state survives layout switch");
        Visit(Restore, "layouts-light");
        Visit(Search, "search-light", Query);
        ApplyAppearance(true);
        var root = prefs.Target;
        prefs.Target = @"C:\Users\Demo\Documents\桌面归档";
        Visit(Settings, "settings-dark");
        prefs.Target = root;
        Visit(Search, "search-dark", Query);
        Visit(Rules, "rules-dark");
        Visit(Restore, "layouts-dark");
        var z = layout.Zones.First(v => v.Id == "inbox");
        SetView(z, "grid"); SaveNow(); Check(!Lists(z) && store.Load<Layout>("layout")!.Zones.First(v => v.Id == z.Id).Display == "grid", "grid view and layout saved");
        SetView(z, "list"); OrderZone(z, "name"); SaveNow();
        Check(store.Load<Layout>("layout")!.Zones.First(v => v.Id == "inbox").Sort == "name" && Members(z).First().Key == Inbox().OrderBy(x => x.Label, StringComparer.CurrentCultureIgnoreCase).First().Key, "per-zone sorting persisted");
        var extra = Enumerable.Range(0, 70).Select(i => new Entry(Path.Combine(paths.Desktop, $"A{i:000}.txt"), "个人桌面", false, DateTime.UtcNow)).ToList();
        desktop.AddRange(extra); Draw(); await Task.Delay(180);
        var old = zones["fav"]; var sc = drawn["inbox"].Scroller!;
        sc.ScrollToVerticalOffset(430); await Task.Delay(180);
        var anchor = drawn["inbox"].Entries[10];
        selection.Add(anchor.Key);
        desktop.Add(new Entry(Path.Combine(paths.Desktop, "A000-first.txt"), "个人桌面", false, DateTime.UtcNow)); Draw(true); await Task.Delay(270);
        var state = drawn["inbox"];
        Check(ReferenceEquals(old, zones["fav"]), "unaffected zone reused");
        Check(state.Entries[(int)(state.Scroller!.VerticalOffset / Slot(z))].Key == anchor.Key && selection.Contains(anchor.Key), "visible item and selection retained");
        prefs.Compact = true; ArrangeAfterEdit(); Draw(); await Task.Delay(190);
        Check(Slot(z) == 36 && layout.Zones.Where(ActiveZone).All(a => layout.Zones.Where(ActiveZone).All(b => a == b || !Area(a).IntersectsWith(Area(b)))), "compact spacing and overlap");
        SaveNow(); Check(store.Load<Prefs>("prefs")!.Compact, "density persisted");
    }
}

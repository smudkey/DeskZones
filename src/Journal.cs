namespace DeskZones;

// The library belongs to the profile. A workspace only stores the view and its geometry.
sealed record Memo(string Id, string Text, bool Note, DateTime Updated, string Link = "",
    DateTime? Due = null, bool Done = false, bool Pinned = false, bool Archived = false, DateTime? ArchivedAt = null)
{
    internal string Title => Text.Split(['\r', '\n'], 2)[0];
}

sealed class JournalStore
{
    readonly Store store;
    readonly Dictionary<string, Memo> records = [];
    internal IEnumerable<Memo> Items => records.Values;
    internal JournalStore(Store db)
    {
        store = db;
        using var conn = db.Open();
        using var query = Store.Query(conn, "SELECT entry FROM journal");
        using var reader = query.ExecuteReader();
        while (reader.Read())
        {
            var memo = JsonSerializer.Deserialize<Memo>(reader.GetString(0))!;
            records.Add(memo.Id, memo);
        }
    }
    internal void Write(Memo item)
    {
        Guard.Check(item.Text.Trim().Length is > 0 and <= 8000, L("请输入内容，最多 8000 字。"));
        var now = DateTime.UtcNow;
        var next = item with
        {
            Updated = now,
            Text = item.Text.Trim(),
            ArchivedAt = item.Archived ? records.GetValueOrDefault(item.Id)?.ArchivedAt ?? now : null
        };
        store.Run("INSERT OR REPLACE INTO journal(id,entry) VALUES(@p0,@p1)", next.Id, JsonSerializer.Serialize(next));
        records[next.Id] = next;
    }
    internal int ArchiveCompleted()
    {
        var now = DateTime.UtcNow;
        var batch = Items.Where(m => !m.Archived && !m.Note && m.Done)
            .Select(m => m with { Archived = true, ArchivedAt = now, Updated = now }).ToArray();
        using var conn = store.Open();
        using var tx = conn.BeginTransaction();
        foreach (var entry in batch)
        {
            using var update = Store.Query(conn, "UPDATE journal SET entry=@p0 WHERE id=@p1", JsonSerializer.Serialize(entry), entry.Id);
            update.Transaction = tx;
            Guard.Check(update.ExecuteNonQuery() == 1, L("记录已变化，请重新打开记录库。"));
        }
        tx.Commit();
        foreach (var entry in batch) records[entry.Id] = entry;
        return batch.Length;
    }
    internal void Delete(Memo item)
    {
        Guard.Check(records.TryGetValue(item.Id, out var current) && current.Archived, L("请先归档此条记录"));
        store.Run("DELETE FROM journal WHERE id=@p0", item.Id);
        records.Remove(item.Id);
    }
    internal List<Memo> List(bool? notes, bool archived, string term = "") => Items
        .Where(m => m.Archived == archived && (notes == null || m.Note == notes) &&
            (m.Text.Contains(term, StringComparison.OrdinalIgnoreCase) || m.Link.Contains(term, StringComparison.OrdinalIgnoreCase)))
        .OrderBy(m => !archived && m.Done)
        .ThenByDescending(m => !archived && m.Pinned)
        .ThenBy(m => !archived && !m.Done ? m.Due ?? DateTime.MaxValue : DateTime.MaxValue)
        .ThenByDescending(m => archived ? m.ArchivedAt ?? m.Updated : m.Updated).ToList();
}

sealed partial class Desktop
{
    const double JournalHeight = 356;
    readonly JournalStore journal;
    readonly DispatcherTimer dateRefresh = new();
    void StartDateRefresh()
    {
        void ScheduleDate()
        {
            var now = DateTime.Now;
            dateRefresh.Interval = now.Date.AddDays(1).AddSeconds(1) - now;
        }
        dateRefresh.Tick += (_, _) =>
        {
            ScheduleDate();
            if (ready && !exiting && JournalZone is Zone z && !z.Closed && !z.NotesPage) RefreshJournal(z);
        };
        ScheduleDate(); dateRefresh.Start();
    }
    Zone? JournalZone => layout.Zones.FirstOrDefault(z => z.Journal);
    void ShowJournal() => OpenJournal(null);
    void QuickNote() => EditMemo(true);
    // Saving a record is a content change. Keep the existing desktop HWNDs,
    // layout and icon lease intact, even when the journal is folded or hidden.
    sealed class JournalView : DockPanel
    {
        internal Action? RefreshHeader, RefreshBody;
    }
    void RefreshJournal(Zone z, bool? notes = null)
    {
        bool page = notes ?? z.NotesPage;
        bool switchPage = z.NotesPage != page;
        if (switchPage) { z.NotesPage = page; Save(); }
        if (layout.Hidden || !zones.TryGetValue(z.Id, out var host) || host.Child is not JournalView view) return;
        if (switchPage) view.RefreshHeader?.Invoke();
        if (!z.Closed) view.RefreshBody?.Invoke();
    }
    void OpenJournal(bool? notes)
    {
        if (!Embedded && !floating && (!IsVisible || WindowState == WindowState.Minimized)) Reveal();
        var z = JournalZone;
        if (z == null)
        {
            var inbox = layout.Zones.FirstOrDefault(v => v.Id == "inbox");
            double width = Math.Min(390, W - 24);
            double y = inbox == null ? 16 : Area(inbox).Bottom + 18;
            z = new Zone
            {
                Id = "journal-zone",
                Name = "待办与速记",
                NotesPage = notes ?? false,
                X = inbox?.X ?? W - width - 18,
                Y = y + JournalHeight <= H ? y : 18,
                Width = width,
                Height = JournalHeight
            };
            if (Embedded) panelLayout[z.Id] = Geometry.Of(z);
            AddZone(z);
        }
        else
        {
            if (notes.HasValue) z.NotesPage = notes.Value;
            bool needLayout = layout.Hidden || !zones.ContainsKey(z.Id);
            layout.Hidden = false;
            if (needLayout) { expanded = z; Draw(); }
            if (z.Closed) Fold(z); else Draw(true, z);
        }
        SaveNow();
        if (!zones.ContainsKey(z.Id)) Flash(L("空间不足，请从托盘打开记录库"));
    }
    void UpdateMemo(Memo item)
    {
        journal.Write(item);
        if (JournalZone is Zone z) RefreshJournal(z);
    }
    void JournalMenu(Zone z, FrameworkElement host)
    {
        ZoneCommands(host,z, (L("分区设置…"), () => ZoneSettings(z)), (L("新建待办"), () => EditMemo(false)), (L("快速记事"), QuickNote),
            (L("记录库"), () => MemoLibrary()),
            (journal.Items.Any(m => !m.Note && !m.Archived && m.Done) ? L("归档已完成待办") : "", () =>
            {
                int count = journal.ArchiveCompleted();
                RefreshJournal(z); Flash(F("已归档 {0} 条待办，可从记录库恢复", count));
            }
        ),
            (prefs.LockAll ? "" : z.Locked ? L("解锁分区") : L("锁定分区"), () => ToggleLock(z)),
            (floating ? L("收回至面板") : "", Reveal), DeleteZoneCommand(z));
    }
    FrameworkElement JournalHead(Zone z, Border border, JournalView view)
    {
        Button ToolButton(string glyph, string tip, Action run)
        {
            var b = Glass ? Tool(glyph, tip, run) : ZoneAction(glyph, tip, run);
            b.Width = 26; b.Height = 30; b.MinWidth = b.MinHeight = 0; b.Padding = new(2); b.Margin = new(0);
            return b;
        }
        var add = ToolButton("\uE710", z.NotesPage ? L("快速记事") : L("新建待办"), () => EditMemo(z.NotesPage));
        view.RefreshHeader = () => {
            string tip = z.NotesPage ? L("快速记事") : L("新建待办");
            add.ToolTip = tip;
            System.Windows.Automation.AutomationProperties.SetName(add,tip);
        };
        ShowAddOnHover(border, add);
        var tabs = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
        foreach (bool note in new[] { false, true })
        {
            string label = note ? L("速记") : L("待办");
            var tab = Btn(label, () => { if (z.NotesPage != note) RefreshJournal(z,note); },
                z.Width >= 310 ? (note ? "\uE70F" : "\uE73E") : "", "00000000",
                Glass ? TitleContrast.Ink : ZoneSkin.Ink, 4);
            var caption=((StackPanel)tab.Content).Children.OfType<TextBlock>().Last();
            caption.FontSize=TitleSize;caption.FontFamily=ResolveTitleFont(prefs.TitleFont);
            var underline = UnderlineTab(tab,caption);
            view.RefreshHeader += () => {
                bool active = z.NotesPage == note;
                caption.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
                underline.Visibility = active ? Visibility.Visible : Visibility.Hidden;
            };
            tab.Margin = new(2, 5, 2, 5); tab.Padding = Pad(2, 1); tab.MinHeight = 0;
            tab.HorizontalAlignment = HorizontalAlignment.Stretch; tab.VerticalAlignment = VerticalAlignment.Stretch;
            tab.PreviewMouseDoubleClick += (_, e) => { e.Handled = true; Fold(z); };
            tabs.Children.Add(tab);
        }
        view.RefreshHeader();
        Button more = null!;
        more = ToolButton("\uE712", L("分区菜单"), () => JournalMenu(z, more));
        var end = Row(more, ToolButton(z.Closed ? "\uE70D" : "\uE70E", z.Closed ? L("展开分区") : L("折叠分区"), () => Fold(z)));
        var grip = G("\uE76F", 12, ZoneMuted);
        grip.TextAlignment = TextAlignment.Center; grip.IsHitTestVisible = false;
        var head = z.Width >= 300 ? Columns((-26, add), (1, tabs), (-30, grip), (-52, end)) : Columns((-26, add), (1, tabs), (-52, end));
        head.Margin = Pad(z.Closed && !Locked(z) ? 12 : 5, 0);
        head.Height = 40; head.Background = Brushes.Transparent;
        head.MouseRightButtonUp += (_, e) => { e.Handled = true; JournalMenu(z, head); };
        return head;
    }
    FrameworkElement JournalBody(Zone z,Brush ink)
    {
        var box = new DockPanel { Margin = new(7, 0, 9, 0) };
        var rows = journal.List(z.NotesPage, false);
        if (z.Height >= 180)
        {
            var summary = Row();
            if (!z.NotesPage)
            {
                int done = rows.Count(m => m.Done);
                var count = T(F("已完成 {0}/{1}", done, rows.Count), 12, ZoneMuted, true);
                ZoneInk(count,ink);
                summary.Children.Add(count);
                if (rows.Count > 0 && z.Width >= 290)
                {
                    var track = Card(new Border
                    {
                        Background = B(Glass ? "88EDD4" : ZoneSkin.Accent),
                        Width = 70d * done / rows.Count,
                        HorizontalAlignment = HorizontalAlignment.Left,
                        CornerRadius = new(2)
                    }, Glass ? "32FFFFFF" : ZoneSkin.Raised, 2);
                    ZoneInk((Border)track.Child,ink);
                    track.Width = 70; track.Height = 4; track.Margin = Pad(10, 0); summary.Children.Add(track);
                }
            }
            else
            {
                var count=T(F("{0} 条速记", rows.Count),12,ZoneMuted,true);
                ZoneInk(count,ink);summary.Children.Add(count);
            }
            var all = Btn(L("记录库"), () => MemoLibrary(), "\uE721", "00000000", ZoneMuted, 5);
            all.MinHeight = 28; all.Padding = Pad(4, 1);
            ZoneInk(all,ink);
            var strip = Sides(summary, all); strip.Margin = new(10, 1, 1, 2);
            DockPanel.SetDock(strip, Dock.Top); box.Children.Add(strip);
        }
        var list = Col();
        foreach (var m in rows.Take(80)) list.Children.Add(MemoLine(m, true,ink:ink));
        if (rows.Count>80)
        {
            var more=Btn(L("查看全部记录"),()=>MemoLibrary(),bg:"00000000");
            ZoneInk(more,ink);
            list.Children.Add(more);
        }
        var add = Btn(z.NotesPage ? L("快速记事") : L("新建待办"), () => EditMemo(z.NotesPage), "\uE710", "00000000", ZoneText, 9);
        add.Margin = new(3, 4, 3, 2); add.HorizontalAlignment = HorizontalAlignment.Stretch;
        ZoneInk(add,ink);
        if (rows.Count > 0 && z.Height >= 177)
        {
            DockPanel.SetDock(add, Dock.Bottom); box.Children.Add(add);
        }
        else if (rows.Count == 0) list.Children.Add(add);
        var viewer = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        box.Children.Add(viewer);
        return box;
    }
}

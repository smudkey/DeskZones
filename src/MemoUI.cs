namespace DeskZones;

sealed partial class Desktop
{
    // Only the two list lines are abbreviated. Editing, search and copy use Memo.Text.
    static string MemoPreview(ReadOnlySpan<char> text, int limit = 160)
    {
        if (text.Length <= limit) return text.ToString();
        int end = 0;
        while (end < limit)
        {
            int next = end + System.Globalization.StringInfo.GetNextTextElementLength(text[end..]);
            if (next > limit) break;
            end = next;
        }
        return text[..end].ToString() + "…";
    }
    static string DueLabel(DateTime day) => day.Date == DateTime.Today ? L("今天") :
        day.Date == DateTime.Today.AddDays(1) ? L("明天") : day.ToString(day.Year == DateTime.Today.Year ? "MM-dd" : "yyyy-MM-dd");
    void LocateMemo(Memo item)
    {
        Guard.Check(File.Exists(item.Link) || Directory.Exists(item.Link), L("原路径已失效，请重新关联文件。"));
        Locate(item.Link);
    }
    FrameworkElement MemoLine(Memo m, bool desktopView, Sheet? owner = null, Action? refreshList = null, Brush? ink=null)
    {
        string fg = desktopView ? ZoneText : Ink;
        string muted = desktopView ? ZoneMuted : Secondary;
        bool glass = desktopView && Glass;
        var skin = desktopView ? ZoneSkin : Palette.Current;
        string accent = glass ? "9AE9DE" : skin.Accent;
        void Change(Memo next) { UpdateMemo(next); refreshList?.Invoke(); }
        void Edit() { EditMemo(m.Note, m, owner: owner); refreshList?.Invoke(); }
        void Remove()
        {
            if (owner == null || !m.Archived || MessageBox.Show(owner, L("永久删除此记录？关联文件不会被删除。"),
                L("永久删除"), MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
            journal.Delete(m); refreshList?.Invoke();
        }
        var row = new DockPanel();
        var bg = Card(row,"00000000",6); bg.Margin=new(1);bg.MinHeight=38;
        var firstLine = m.Title;
        var title=T(MemoPreview(firstLine),desktopView ? 15 : 14,fg,(desktopView || m.Pinned) && !m.Done);
        title.HorizontalAlignment=HorizontalAlignment.Left;
        if (ink!=null) title.Foreground=ink;
        var lines = Col(title); lines.VerticalAlignment = VerticalAlignment.Center; lines.Margin = new(3, 5, 4, 5);
        var extra = m.Link.Length > 0 ? "↗  " + Path.GetFileName(m.Link) :
            MemoPreview(m.Text.AsSpan(firstLine.Length).Trim()).ReplaceLineEndings("  ");
        if (extra.Length == 0 && m.Note) extra = m.Updated.ToLocalTime().ToString("MM-dd  HH:mm");
        if (m.Archived && m.ArchivedAt is DateTime saved)
            extra = L("归档时间") + "  " + saved.ToLocalTime().ToString("yyyy-MM-dd HH:mm") + (extra == "" ? "" : "    /    " + extra);
        if (extra.Length > 0)
        {
            var detail=T(extra,12,muted);
            detail.HorizontalAlignment=HorizontalAlignment.Left;
            if (ink!=null) ZoneInk(detail,ink);
            lines.Children.Add(detail);
        }
        var toggle = Btn("", () => Change(m.Note ? m with { Pinned = !m.Pinned } : m with { Done = !m.Done }),
            m.Note ? (m.Pinned ? "\uE718" : "\uE70F") : (m.Done ? "\uE73E" : "\uECCA"),
            "00000000", m.Done || m.Pinned ? accent : muted, 5);
        toggle.Width = 30; toggle.Margin = new(0); toggle.IsEnabled = !m.Archived;
        if (ink!=null) ZoneInk(toggle,ink);
        toggle.ToolTip = m.Note ? (m.Pinned ? L("取消置顶") : L("置顶")) : (m.Done ? L("重新打开待办") : L("标记完成"));
        System.Windows.Automation.AutomationProperties.SetName(toggle, toggle.ToolTip + " · " + title.Text);
        row.Children.Add(toggle);
        Button more = null!;
        void Options() => Menu(more,
            (L("编辑"), Edit),
            (m.Link == "" ? "" : L("定位关联文件"), () => LocateMemo(m)),
            (L("复制内容"), () => Clipboard.SetText(m.Text)),
            (m.Archived ? "" : m.Pinned ? L("取消置顶") : L("置顶"), () => Change(m with { Pinned = !m.Pinned })),
            (m.Archived ? "" : m.Note ? L("转为待办") : L("转为速记"), () =>
            {
                Change(m with { Note = !m.Note, Done = false, Due = null });
                if (desktopView) OpenJournal(!m.Note);
            }
        ),
            (m.Archived ? L("恢复记录") : L("归档记录项"), () => Change(m with { Archived = !m.Archived })),
            (m.Archived ? L("永久删除") : "", Remove));
        more = Btn("", Options, "\uE712", "00000000", muted, 4);
        if (ink!=null) ZoneInk(more,ink);
        more.Width = 26; more.ToolTip = L("更多操作"); System.Windows.Automation.AutomationProperties.SetName(more, L("更多操作"));
        DockPanel.SetDock(more, Dock.Right); row.Children.Add(more);
        if (!m.Archived && m.Due is DateTime due && !m.Done)
        {
            bool overdue = due.Date < DateTime.Today;
            var chip = T(DueLabel(due), 12, overdue ? (glass ? "FFCAAD" : skin.Warn) : accent, true);
            chip.ToolTip = due.ToString("yyyy-MM-dd");
            if (ink!=null) ZoneInk(chip,ink);
            chip.Margin = Pad(4, 0); DockPanel.SetDock(chip, Dock.Right); row.Children.Add(chip);
        }
        if (m.Pinned && !m.Note)
        {
            var pin = G("\uE718", 12, accent); pin.Margin = Pad(3, 0);
            if (ink!=null) ZoneInk(pin,ink);
            DockPanel.SetDock(pin, Dock.Right); row.Children.Add(pin);
        }
        lines.Background = Brushes.Transparent; lines.Cursor = Cursors.Hand;
        lines.ToolTip = MemoPreview(m.Text,260);
        lines.MouseLeftButtonUp += (_, e) => { e.Handled = true; Try(Edit); };
        row.Children.Add(lines);
        lines.MouseEnter+=(_,_)=>title.TextDecorations=TextDecorations.Underline;
        lines.MouseLeave+=(_,_)=>title.TextDecorations=null;
        bg.MouseRightButtonUp += (_, e) => { e.Handled = true; Options(); };
        bg.PreviewKeyDown += (_, e) => { if (e.Key == Key.Apps) { e.Handled = true; Options(); } };
        return bg;
    }
    void EditMemo(bool note, Memo? current = null, string link = "", Sheet? owner = null)
    {
        var d = new Sheet(owner ?? (Window)this, current != null ? L("编辑记录") : note ? L("快速记事") : L("新建待办"), 630, 480);
        string file = current?.Link ?? link;
        var input = Box(current?.Text ?? (file == "" ? "" : Path.GetFileName(file)));
        input.AcceptsReturn = true; input.MaxLength = 8000; input.TextWrapping = TextWrapping.Wrap;
        input.VerticalContentAlignment = VerticalAlignment.Top; input.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        input.FontSize = 16; input.Padding = new(14, 12, 14, 12);
        System.Windows.Automation.AutomationProperties.SetName(input, L("记录内容"));
        var taskButton = Btn(L("待办")); var noteButton = Btn(L("速记"));
        var pin = new CheckBox { Content = L("置顶"), IsChecked = current?.Pinned == true, VerticalAlignment = VerticalAlignment.Center };
        var tabs = Sides(Row(taskButton, noteButton), pin); tabs.Margin = new(0, 0, 4, 10); d.Top(tabs);
        var date = new DatePicker { SelectedDate = current?.Due, Width = 154, Margin = new(8, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(date, L("截止日期"));
        var due = Row(T(L("截止日期"), 14, Secondary), date,
            Btn(L("今天"), () => date.SelectedDate = DateTime.Today), Btn(L("明天"), () => date.SelectedDate = DateTime.Today.AddDays(1)),
            Btn(L("无日期"), () => date.SelectedDate = null));
        due.Margin = Pad(0, 6); DockPanel.SetDock(due, Dock.Bottom); d.Body.Children.Add(due);
        void Mode(bool isNote)
        {
            note = isNote;
            if (current == null)
            {
                var caption = note ? L("快速记事") : L("新建待办");
                d.Title = L("DeskZones   /   ") + caption;
                d.Heading.Text = caption; d.Heading.ToolTip = caption;
            }
            taskButton.BorderBrush = B(note ? Palette.Line : Palette.Accent);
            noteButton.BorderBrush = B(note ? Palette.Accent : Palette.Line);
            due.Visibility = note ? Visibility.Collapsed : Visibility.Visible;
        }
        taskButton.Click += (_, _) => Mode(false); noteButton.Click += (_, _) => Mode(true); Mode(note);
        var path = T("", 13, Secondary);
        var detach = Btn(L("解除关联"), null, "\uE711");
        void Link(string next)
        {
            file = next; path.Text = Path.GetFileName(file); path.ToolTip = file;
            detach.Visibility = file == "" ? Visibility.Collapsed : Visibility.Visible;
        }
        detach.Click += (_, _) => Link("");
        var attach = Btn(L("关联文件"), () =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { CheckFileExists = true };
            if (dialog.ShowDialog(d) == true) Link(dialog.FileName);
        }, "\uE723", Palette.Tint, Accent);
        Link(file);
        var attachment = Sides(path, Row(attach, detach)); attachment.Margin = new(0, 8, 0, 0);
        DockPanel.SetDock(attachment, Dock.Bottom); d.Body.Children.Add(attachment); d.Body.Children.Add(input);
        d.Status.Text = L("首行作为标题 · Ctrl+Enter 保存");
        input.TextChanged += (_, _) => d.Status.Text = L("首行作为标题 · Ctrl+Enter 保存");
        var save = MainBtn(L("保存"), () =>
        {
            if (input.Text.Trim().Length == 0) { d.Status.Text = L("请输入内容，最多 8000 字。"); input.Focus(); return; }
            var item = new Memo(current?.Id ?? Guid.NewGuid().ToString("N"), input.Text, note, DateTime.UtcNow, file,
                note ? null : date.SelectedDate?.Date, !note && current?.Done == true, pin.IsChecked == true, current?.Archived == true);
            try { journal.Write(item); }
            catch (Exception e) { d.Status.Text = L("保存失败：") + e.Message; return; }
            d.Close();
            if (JournalZone is Zone zone) RefreshJournal(zone, owner == null ? note : null);
            else if (owner == null && !layout.Hidden && (!Embedded || !HasIconSurface || iconsActive)) OpenJournal(note);
        }, "\uE74E");
        d.Actions.Children.Add(save);
        d.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
            { e.Handled = true; save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
        };
        d.Loaded += (_, _) => { input.Focus(); input.CaretIndex = input.Text.Length; };
        d.ShowDialog();
    }
    void MemoLibrary(bool archived = false)
    {
        var d = new Sheet(this, L("记录库"), 800, 610);
        var field = Box(); field.ToolTip = L("搜索记录或关联路径");
        System.Windows.Automation.AutomationProperties.SetName(field, L("搜索记录或关联路径"));
        var placeholder = T(L("搜索记录或关联路径"), 14, Secondary);
        placeholder.IsHitTestVisible = false; placeholder.Margin = Pad(13, 0);
        var search = new Grid(); search.Children.Add(field); search.Children.Add(placeholder); d.Top(search);
        var filters = Row(); filters.Margin = Pad(0, 10); d.Top(filters);
        var stack = Col(); d.List(stack);
        int page = archived ? 3 : 0, limit = 60;
        void Render()
        {
            placeholder.Visibility = field.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
            filters.Children.Clear(); stack.Children.Clear();
            int idx = 0;
            foreach (string label in new[] { L("全部"), L("待办"), L("速记"), L("已归档记录") })
            {
                int k = idx++;
                filters.Children.Add(Btn(label, () => { page = k; limit = 60; Render(); }, "", page == k ? Palette.Selected : Palette.Raised));
            }
            var matches = journal.List(page is 1 or 2 ? page == 2 : null, page == 3, field.Text.Trim());
            foreach (var m in matches.Take(limit)) stack.Children.Add(MemoLine(m, false, d, Render));
            if (matches.Count > limit) stack.Children.Add(Btn(L("显示更多"), () => { limit += 60; Render(); }));
            if (matches.Count == 0) stack.Children.Add(Hint(L("暂无匹配记录")));
            d.Status.Text = F("{0} 条记录", matches.Count);
        }
        field.TextChanged += (_, _) => { limit = 60; Render(); };
        d.Actions.Children.Add(Btn(L("新建待办"), () => { d.Close(); EditMemo(false); }));
        d.Actions.Children.Add(MainBtn(L("快速记事"), () => { d.Close(); QuickNote(); }));
        Render(); d.ShowDialog();
    }
}

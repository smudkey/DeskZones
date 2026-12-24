namespace DeskZones;

sealed partial class Desktop
{
    void Rules()
    {
        var draft = prefs.Rules.ToList();
        var d = new Sheet(Application.Current.Windows.OfType<Sheet>().FirstOrDefault(w => w.IsActive) as Window ?? this, L("分类规则"), 920, 548);
        d.Top(Hint(L("项目名优先于通用规则。同组内数字大的优先。多个条件须同时满足；同级不同目标将留给你选择。")));
        var items = Col(); d.List(items);
        void Edit(int index)
        {
            var r = index < 0 ? new Rule("", "", 0, "", 10) : draft[index];
            var w = new Sheet(d, index < 0 ? L("新增规则") : L("编辑规则"), 555, 615);
            var a = Box(r.Match); var b = Box(r.Extensions); var c = Box(r.Days.ToString()); var dst = Box(r.Dest); var rank = Box(r.Priority.ToString());
            w.Body.Children.Add(Col(Hint(L("文件名包含（可留空）")), a, Hint(L("扩展名，用空格分隔。不填表示所有可归档类型")), b,
             Hint(L("超过多少整天未修改（0 表示不限）")), c, Hint(L("归档子目录，如 项目资料\\溪岸")), dst, Hint(L("优先级（0 至 999）")), rank));
            w.Actions.Children.Add(MainBtn(L("完成"), () =>
            {
                if (!int.TryParse(c.Text, out var days) || days is < 0 or > 99999 || !int.TryParse(rank.Text, out var pri) || pri is < 0 or > 999) { w.Status.Text = L("请检查天数与优先级"); return; }
                var types = string.Join(' ', b.Text.ToLowerInvariant().Replace(".", "").Split([' ', ',', '，', ';'], StringSplitOptions.RemoveEmptyEntries));
                if (a.Text.Trim() == "" && types == "" && days == 0) { w.Status.Text = L("至少设置一个匹配条件"); return; }
                if (!Guard.Relative(dst.Text.Trim())) { w.Status.Text = L("请填写有效的相对子目录"); return; }
                if (types.Length > 0 && types.Split(' ').Any(t => !Guard.Types.Contains("." + t))) { w.Status.Text = L("仅支持文档、图片和压缩包"); return; }
                var updated = new Rule(a.Text.Trim(), types, days, dst.Text.Trim(), pri, r.Enabled);
                if (index < 0) draft.Add(updated); else draft[index] = updated; w.Close(); Render();
            })); w.ShowDialog();
        }
        void Render()
        {
            items.Children.Clear(); int index = 0;
            foreach (var r in draft)
            {
                int i = index++; var enabled = new CheckBox { IsChecked = r.Enabled, VerticalAlignment = VerticalAlignment.Center, Margin = Pad(10, 0) };
                enabled.Click += (_, _) => draft[i] = draft[i] with { Enabled = enabled.IsChecked == true };
                var line = new DockPanel(); line.Children.Add(enabled);
                var actions = Row(Btn(L("编辑"), () => Edit(i)), Btn(L("移除"), () => { draft.RemoveAt(i); Render(); })); DockPanel.SetDock(actions, Dock.Right); line.Children.Add(actions);
                var details = string.Join("    ", new[] { r.Match == "" ? "" : L("名称含「") + r.Match + "」", r.Extensions, r.Days == 0 ? "" : r.Days + L(" 天前") }.Where(v => v.Length > 0));
                line.Children.Add(Col(T(r.Dest + L("    /    优先级 ") + r.Priority, 15, Palette.Ink, true), Hint(details)));
                var card = Card(line, Palette.Surface, 8, 10); card.Margin = Pad(0, 4); items.Children.Add(card);
            }
            d.Status.Text = draft.Count + L(" 条规则，保存不会移动文件");
        }
        d.Actions.Children.Add(Btn(L("新增规则"), () => Edit(-1)));
        d.Actions.Children.Add(Btn(L("试算"), () =>
        {
            var copy = new Prefs { Target = prefs.Target, Fixed = prefs.Fixed, Rules = draft };
            var plan = archive.Suggest(Inbox(), copy);
            var test = new Sheet(d, L("收件区试算"), 790, 510); var l = Col(); test.List(l);
            foreach (var row in plan.Rows) l.Children.Add(Hint(row.File + "   /   " + L(row.Note) + "   →   " + (row.Valid ? row.Sub : L(row.Error))));
            test.Status.Text = F("共 {0} 项，建议移动 {1} 项。试算不会移动文件。", plan.Rows.Count, plan.Rows.Count(x => x.Valid)); test.ShowDialog();
        }));
        d.Actions.Children.Add(MainBtn(L("保存规则"), () => { if (!draft.SequenceEqual(prefs.Rules)) { prefs.Rules = draft; prefs.Revision++; SaveNow(); } d.Close(); })); Render(); d.ShowDialog();
    }
    async void OpenPlan(List<Entry> files, Batch? batch = null, string? only = null)
    {
        if (floating) Reveal();
        if (writeBlocked || hold) { Flash(L("文件操作暂不可用，请检查记录库")); return; }
        if (files.Count == 0 && batch == null) { Flash(L("没有待归档的个人桌面文件")); return; }
        if (files.Count > 200) { Flash(L("请用 Ctrl 多选后右键归档，每批最多 200 项")); return; }
        hold = true;
        Plan? plan = null;
        try
        {
            plan = await Task.Run(() => batch == null ? archive.Suggest(files, prefs) : archive.Reverse(batch, prefs, only));
            if (exiting) return;
            if (only != null) SingleRestore(plan, batch!);
            else plan = ShowPlan(plan, files, batch);
        }
        catch (Exception e)
        {
            if (shot) File.WriteAllText(Path.Combine(paths.Home, "..", "error.txt"), e.ToString());
            else MessageBox.Show(this, L(Archive.Describe(e)), L("文件操作"));
        }
        finally { hold = false; if (dirty) Schedule(true); }
        if (!exiting && plan?.Completed != null) Try(() => Receipt(plan));
    }

    void BindExecution(Sheet d, Button ok, Func<Plan> current, Func<bool> blocked)
    {
        ok.Click += async (_, _) =>
        {
            if (d.Busy || writeBlocked || blocked() || !ok.IsEnabled) return;
            var plan = current();
            d.Busy = true; d.Body.IsEnabled = false; d.Actions.Children.Clear();
            using var cts = new CancellationTokenSource();
            d.Actions.Children.Add(Btn(L("停止后续"), () => cts.Cancel()));
            try
            {
                int total = plan.Rows.Count(x => x.Selected && x.Valid);
                var result = await Task.Run(() => archive.Execute(plan, prefs, cts.Token, n => Dispatcher.InvokeAsync(() => d.Status.Text = F("已处理 {0} / {1} 项", n, total))));
                plan.Completed = result;
                foreach (var item in result.Where(o => o.State == "moved"))
                {
                    var from = Entry.Identity(item.Src); var to = Entry.Identity(item.Dst);
                    layout.Items.Remove(from);
                    if (plan.Undo) layout.KnownDesktop?.Add(to);
                    if (prefs.Recent.Remove(from, out var time)) prefs.Recent[to] = time;
                    if (prefs.Aliases.Remove(from, out var alias)) prefs.Aliases[to] = alias;
                }
                SaveNow();
            }
            catch (Exception ex)
            {
                if (ex is SqliteException) writeBlocked = true;
                MessageBox.Show(d, L(Archive.Describe(ex)) + L("。请检查记录或重启后核对。"), L("未完成"));
            }
            finally { d.Busy = false; d.Close(); dirty = true; }
        };
    }
    static Grid Columns(params (double W, FrameworkElement Element)[] fields)
    {
        var g = new Grid(); foreach (var (w, item) in fields) { g.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new(-w, GridUnitType.Pixel) : new(w, GridUnitType.Star) }); Grid.SetColumn(item, g.ColumnDefinitions.Count - 1); g.Children.Add(item); }
        return g;
    }
    Plan ShowPlan(Plan plan, List<Entry> files, Batch? batch)
    {
        bool undo = plan.Undo;
        var d = new Sheet(this, undo ? L("批量恢复") : L("归档预览"), 1100, 822); d.MinWidth = Math.Min(740, d.Width);
        string TitleForPath() => undo ? L("恢复到  ") + paths.Desktop : shot ? L("演示桌面   →   桌面归档") : L("桌面   →   ") + plan.Root;
        var dest = T(TitleForPath(), 14, Palette.Accent); dest.ToolTip = undo ? paths.Desktop : plan.Root;
        dest.TextWrapping = TextWrapping.Wrap; dest.MaxHeight = 74; dest.Cursor = Cursors.Hand;
        dest.MouseLeftButtonUp += (_, _) => Try(() => { Clipboard.SetText(undo ? paths.Desktop : plan.Root); d.Status.Text = L("已复制完整目录路径"); });
        var links = Row(); var top = Sides(dest, links); d.Top(top);
        links.Children.Add(IconAction("\uE8C8", L("复制完整目录路径"), () => { Clipboard.SetText(undo ? paths.Desktop : plan.Root); d.Status.Text = L("已复制完整目录路径"); }));
        var details = Hint(undo ? L("请选择要移回桌面的文件。确认时将重新核对文件和原路径。") : L("点击目标文件夹可更改本次去向。确认移动后，原链接可能失效。"));
        d.Top(details);
        var area = Col();
        int filter = 0;
        var filters = Row(); filters.Margin = new Thickness(0, 0, 0, 10);
        var query = Box("", 202); query.ToolTip = L("按文件名筛选，不改变勾选");
        var hint = T(L("筛选文件名"), 13, Secondary);
        hint.IsHitTestVisible = false; hint.Margin = Pad(12, 0);
        var field = new Grid(); field.Children.Add(query); field.Children.Add(hint); field.VerticalAlignment = VerticalAlignment.Top;
        d.Top(Sides(filters, field));
        bool Filtered() => filter != 0 || query.Text.Trim().Length != 0;
        bool Match(Line line) => line.File.Contains(query.Text.Trim(), StringComparison.OrdinalIgnoreCase) && (filter switch
        {
            1 => line.Valid && line.Selected,
            2 => !line.Valid,
            _ => true
        });
        var filterLabels = new[] { L("全部"), L("已选"), L("跳过") };
        var totals = new List<TextBlock>();
        var options = new List<Button>();
        var select = new CheckBox { IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
        d.Top(Card(Columns((-32, select), (2.3, T(L("文件名"))), (1.4, T(undo ? L("当前位置") : L("分类依据"))), (2, T(undo ? L("恢复到") : L("目标文件夹"))), (1.8, T(L("处理方式")))), Palette.Base, 6, 12));
        System.Windows.Automation.AutomationProperties.SetName(select, undo ? L("全选可恢复项") : L("全选可移动项"));
        d.List(area);
        var ok = MainBtn(undo ? L("确认恢复") : L("确认移动")); ok.Width = 152; d.Actions.Children.Add(ok);
        Button reset = null!, review = null!;
        for (int i = 0; i < filterLabels.Length; i++)
        {
            int index = i;
            var t = T("", 13, Secondary); t.Margin = new Thickness(8, 0, 0, 0); totals.Add(t);
            var b = Btn(filterLabels[i], () => { filter = index; Render(); }, "", "00000000", Ink, 10);
            ((StackPanel)b.Content).Children.Add(t); options.Add(b); filters.Children.Add(b);
        }
        reset = Btn(L("清除筛选"), () => { filter = 0; query.Clear(); Render(); }, "\uE894", Palette.Tint, Accent, 9);
        filters.Children.Add(reset);
        review = Btn(L("返回核对"), () => { filter = 0; query.Clear(); Render(); }, "", Palette.Tint, Accent);
        d.Actions.Children.Insert(0, review);
        void Count()
        {
            int n = plan.Rows.Count(x => x.Selected && x.Valid), v = plan.Rows.Count(x => x.Valid);
            d.Status.Text = F("已选择 {0} 项     未选 {1} 项     跳过 {2} 项", n, v - n, plan.Rows.Count - v);
            int manual = plan.Rows.Count(x => x.Manual);
            if (manual > 0) d.Status.Text += F("     手动指定 {0} 项", manual);
            select.IsChecked = v == 0 || n == 0 ? false : n == v ? true : null;
            select.IsEnabled = !Filtered() && v > 0;
            totals[0].Text = plan.Rows.Count.ToString(); totals[1].Text = n.ToString(); totals[2].Text = (plan.Rows.Count - v).ToString();
            for (int i = 0; i < options.Count; i++) options[i].BorderBrush = B(filter == i ? Palette.Accent : Palette.Line);
            hint.Visibility = query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            reset.Visibility = Filtered() ? Visibility.Visible : Visibility.Collapsed;
            review.Visibility = reset.Visibility;
            review.Content = F("清除筛选，核对 {0} 项", n);
            if (Filtered()) d.Status.Text = F("筛选中 · 共选 {0} 项，返回全部后可确认", n);
            ok.BorderBrush = B(Palette.Accent);
            ok.Content = (undo ? L("确认恢复 ") : L("确认移动 ")) + n + L(" 项"); ok.Foreground = B(Palette.Accent); ok.IsEnabled = !Filtered() && n > 0 && n <= 200;
            System.Windows.Automation.AutomationProperties.SetName(ok, ok.Content.ToString()!);
        }
        void Render()
        {
            area.Children.Clear();
            foreach (var l in plan.Rows.Where(Match).OrderByDescending(l => l.Manual).ThenByDescending(l => l.Previous != null).ThenByDescending(l => l.Valid))
            {
                var check = new CheckBox { IsChecked = l.Selected && l.Valid, IsEnabled = l.Valid, VerticalAlignment = VerticalAlignment.Center };
                System.Windows.Automation.AutomationProperties.SetName(check, l.File);
                var file = T(l.File); file.ToolTip = l.Src;
                var reason = undo ? Path.GetRelativePath(plan.Root, Path.GetDirectoryName(l.Src)!) : l.Manual ? L("手动指定 · 仅本次") : l.Previous != null ? L("去向已变更") : L(l.Note);
                var rule = T(reason, 13, l.Manual ? Accent : Secondary, l.Manual); rule.ToolTip = undo ? l.Src : l.Previous != null ? F("原建议：{0}   →   {1}", l.Previous, l.Sub) : reason;
                if (l.Previous != null) rule.Foreground = B(Palette.Warn);
                FrameworkElement sub;
                if (undo) sub = T(L("个人桌面"));
                else if (l.Note == "已固定") sub = T(L("保留在桌面"), 14, Secondary);
                else
                {
                    var button = Btn(l.Sub.Length == 0 ? L("选择…") : l.Sub, () =>
                    {
                        var value = Prompt(d, L("更改本次归档位置"), L("输入子目录，如 文档 或 项目资料\\溪岸。此操作不更改规则。"), l.Sub, 100);
                        if (value == null) return; if (!Guard.Relative(value)) { d.Status.Text = L("子目录无效"); return; }
                        l.Sub = value; l.Note = L("手动指定"); l.Manual = true; l.Previous = null;
                        archive.CheckRows(plan, prefs); Render();
                        Dispatcher.InvokeAsync(() =>
                        {
                            var updated = area.Children.OfType<Border>().FirstOrDefault(card => card.Tag == l);
                            updated?.BringIntoView();
                            if (updated != null) Descendants<Button>(updated).FirstOrDefault()?.Focus();
                        }, DispatcherPriority.Loaded);
                    }, "\uE8B7", Palette.Tint, Palette.Accent, 6);
                    button.HorizontalAlignment = HorizontalAlignment.Left; button.MaxWidth = l.Manual ? 126 : 162; button.ClipToBounds = true;
                    button.ToolTip = l.Dst;
                    sub = l.Manual ? Sides(button, IconAction("\uE7A7", L("恢复规则建议"), () => Rebuild(l))) : button;
                }
                sub.ToolTip = l.Dst;
                var state = T(l.Valid ? undo ? L("移回桌面") : L("移动") : L(l.Error), 13, l.Valid ? Palette.Good : Palette.Warn); state.ToolTip = state.Text;
                void SetStatus()
                {
                    state.Text = l.Valid ? (l.Selected ? (undo ? L("移回桌面") : L("移动")) : L("未勾选")) : L(l.Error);
                    state.Foreground = B(!l.Valid ? Palette.Warn : l.Selected ? Palette.Good : Secondary); state.ToolTip = state.Text;
                }
                SetStatus();
                check.Click += (_, _) => { l.Selected = check.IsChecked == true; if (filter == 1) Render(); else { SetStatus(); Count(); } };
                var identity = new DockPanel();
                var ico = Icons.Get(new Entry(l.Src, "", false, DateTime.MinValue), 21); ico.Margin = new(0, 0, 8, 0); identity.Children.Add(ico);
                file.Margin = new Thickness(0, 0, 8, 0); identity.Children.Add(file);
                var r = Card(Columns((-32, check), (2.3, identity), (1.4, rule), (2, sub), (1.8, state)), Palette.Base, 2, 9);
                r.Tag = l; r.MinHeight = 48; r.Margin = new Thickness(0, 0, 0, 2); area.Children.Add(r);
            }
            if (area.Children.Count == 0) area.Children.Add(Hint(filter == 2 ? L("没有符合条件的跳过项") : L("没有符合条件的文件")));
            Count();
        }
        query.TextChanged += (_, _) => Render();
        select.Click += (_, _) => { foreach (var l in plan.Rows.Where(l => l.Valid)) l.Selected = select.IsChecked == true; Render(); };
        void Rebuild(Line? resetLine = null)
        {
            var wasRoot = plan.Root;
            plan = archive.Suggest(files, prefs, plan, resetLine);
            var changes = plan.Rows.Where(r => r.Previous != null).ToList();
            details.Text = wasRoot != plan.Root ? L("归档根目录已更改，请再次核对所有目标位置。") :
                changes.Count > 0 ? F("已更新 {0} 项建议，变更行已排在手动项之后，请核对目标位置。", changes.Count) :
                L("已保留本次手动指定和勾选状态。确认移动后，原链接可能失效。");
            dest.Text = TitleForPath(); dest.ToolTip = plan.Root; Render();
        }
        if (!undo)
        {
            links.Children.Add(Btn(L("更改位置"), () =>
            {
                var target = SelectFolder(d, L("选择归档根目录"), plan.Root); if (target == null) return;
                Guard.Root(paths, target); prefs.Target = target; prefs.Revision++; SaveNow(); Rebuild();
            }));
            links.Children.Add(Btn(L("分类规则"), () => { var revision = prefs.Revision; Rules(); if (prefs.Revision != revision) Rebuild(); }));
        }
        BindExecution(d, ok, () => plan, Filtered);
        Render();
#if DESKZONES_CHECKS
        if (shot && Environment.GetCommandLineArgs().Contains("--capture")) d.Loaded += async (_, _) =>
        {
            try
            {
                await Task.Delay(350);
                Capture((FrameworkElement)d.Content, "preview");
                var picked = plan.Rows.Where(l => l.Selected && l.Valid).Select(l => l.Id).ToArray();
                options[2].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (area.Children.Count != 2 || select.IsEnabled || !Filtered()) throw new IOException("skip filter");
                query.Text = "报价"; if (area.Children.Count != 1) throw new IOException("name filter");
                if (ok.IsEnabled || reset.Visibility != Visibility.Visible) throw new IOException("unexpected enabled action"); reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (Filtered() || area.Children.Count != 8 || !plan.Rows.Where(l => l.Selected && l.Valid).Select(l => l.Id).SequenceEqual(picked)) throw new IOException("filtered review");
                File.AppendAllText(Path.Combine(paths.Home, "..", "smoke.txt"), "PASS skip scope and filename filter\nPASS return to all preserves selection\n");
            }
            catch (Exception e) { File.WriteAllText(Path.Combine(paths.Home, "..", "error.txt"), e.ToString()); }
            finally { d.Close(); }
        };
#endif
        d.ShowDialog();
        return plan;
    }
    void History() => HistoryFor(null);
    void HistoryFor(string? batchId)
    {
        var batches = archive.History();
        var d = new Sheet(this, L("归档记录"), 910, 600);
        var choice = new ComboBox { Height = 38, Padding = Pad(10, 6) };
        foreach (var b in batches) choice.Items.Add($"{b.When:yyyy-MM-dd HH:mm:ss}     " + (b.Undo ? L("恢复") : L("归档")) + "    " + b.Count + L(" 项"));
        d.Top(choice); d.Top(Hint(L("记录默认保留 30 天。恢复前会检查原路径，不覆盖同名文件。可从单行恢复一份文件，或选择批量恢复。")));
        var l = Col(); d.List(l);
        var reverse = MainBtn(L("批量恢复"), () => { var b = batches[choice.SelectedIndex]; d.Close(); OpenPlan([], b); });
        reverse.IsEnabled = false; d.Actions.Children.Add(reverse);
        choice.SelectionChanged += (_, _) =>
        {
            l.Children.Clear(); var b = batches[choice.SelectedIndex]; var ops = archive.Ops(b.Id);
            reverse.IsEnabled = !b.Undo && ops.Any(o => o.State == "moved" && !o.Taken);
            int success = ops.Count(o => o.State == "moved"), skipped = b.Skips + ops.Count(o => o.State != "moved");
            d.Status.Text = F("成功 {0} 项     跳过或未选 {1} 项", success, skipped);
            var excluded = archive.Omissions(b.Id);
            if (excluded.Count == 0 && b.Skips > 0) l.Children.Add(Hint(F("旧版记录：跳过或未选 {0} 项，未记录逐项原因。", b.Skips)));
            foreach (var row in excluded) l.Children.Add(ReasonRow(row.Name, L(row.Reason)));
            foreach (var o in ops)
            {
                var state = o.State switch { "moved" => o.Taken ? L("已有恢复记录") : b.Undo ? L("已恢复") : L("已归档"), "review" => L("待核对"), "skipped" => L("已跳过"), "failed" => L("失败"), _ => L("未完成") };
                var label = T(Path.GetFileName(o.Src), 15, Palette.Ink, true);
                var dir = Hint(o.Src + "\n→  " + o.Dst);
                var actions = Row();
                if (o.State == "moved" && !o.Taken && !b.Undo)
                    actions.Children.Add(Btn(L("恢复此文件…"), () => { d.Close(); OpenPlan([], b, o.Id); }, "\uE7A7", Palette.Tint, Accent));
                actions.Children.Add(Btn(L("定位"), () =>
                {
                    if (File.Exists(o.Dst) && Guard.Stat(o.Dst) == o.Stamp) Locate(o.Dst);
                    else if (File.Exists(o.Src) && Guard.Stat(o.Src) == o.Stamp) Locate(o.Src);
                    else throw new IOException(L("原文件已变化或未找到，请核对两端路径。"));
                }));
                l.Children.Add(Block(Col(Sides(label, T(state + "   " + L(o.Reason), 13, o.State == "moved" ? Palette.Good : Palette.Warn)), Sides(dir, actions)), 12));
            }
        };
        if (batches.Count > 0) choice.SelectedIndex = Math.Max(0, batches.FindIndex(b => b.Id == batchId)); else l.Children.Add(Hint(L("暂无操作记录。确认归档后，可在这里查看详情和恢复文件。"))); d.ShowDialog();
    }
}

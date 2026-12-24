namespace DeskZones;

sealed partial class Desktop
{
    string DisplayPath(string path)
    {
        if (!demo) return path;
        if (Guard.Under(path, prefs.Target)) return Path.Combine(L("演示归档"), Path.GetRelativePath(prefs.Target, path));
        if (Guard.Under(path, paths.Desktop)) return Path.Combine(L("演示桌面"), Path.GetRelativePath(paths.Desktop, path));
        return path;
    }
    static Border Block(FrameworkElement child, int inset = 16)
    {
        var card = Card(child, Palette.Surface, 10, inset);
        card.Margin = new(0, 0, 0, 8);
        return card;
    }
    void SingleRestore(Plan plan, Batch batch)
    {
        var l = plan.Rows.Single();
        var d = new Sheet(this, L("恢复此文件"), 865, 530);
        var title = T(l.File, 20, Ink, true); title.ToolTip = l.File;
        var state = T(l.Valid ? L("可以恢复") : L("暂不可恢复"), 15, l.Valid ? Palette.Good : Palette.Warn, true);
        var pathsView = Col(Sides(title, state), Hint(F("归档时间   {0:yyyy-MM-dd HH:mm}", batch.When)),
            Columns((-110, T(L("当前位置"), 14, Secondary)), (1, Hint(DisplayPath(l.Src)))),
            Columns((-110, T(L("恢复到"), 14, Secondary)), (1, Hint(DisplayPath(l.Dst)))));
        var note = Hint(l.Valid ? L("已核对原文件，桌面上没有同名文件。确认时将再检查一次。") : L(l.Error) + L("。没有移动文件，原路径已有文件时不会覆盖。"));
        note.Foreground = B(l.Valid ? Palette.Good : Palette.Warn);
        pathsView.Children.Add(Card(note, Palette.Base, 7, 10));
        int others = archive.Ops(batch.Id).Count(o => o.State == "moved" && !o.Taken && o.Id != l.Parent);
        d.List(Col(Block(pathsView, 24), T(others > 0 ? F("本次只恢复此文件，同批次另外 {0} 项不会移动。", others) : L("本次只恢复此文件。"), 15, Ink, true),
            Hint(L("如需恢复多份文件，请在归档记录中选择“批量恢复”。"))));
        d.Actions.Children.Clear();
        d.Actions.Children.Add(Btn(L("取消"), d.Close));
        var ok = MainBtn(L("确认恢复 1 项")); ok.IsEnabled = l.Valid;
        d.Actions.Children.Add(ok);
        BindExecution(d, ok, () => plan, () => !l.Valid);
        d.ShowDialog();
    }
    void Receipt(Plan plan)
    {
        var all = plan.Completed!;
        var moved = all.Where(o => o.State == "moved").ToList();
        var other = all.Where(o => o.State != "moved").ToList();
        var excluded = archive.Omissions(plan.Id);
        string verb = plan.Undo ? L("恢复") : L("移动");
        var d = new Sheet(this, other.Count > 0 ? L("操作结果") : plan.Undo ? L("恢复完成") : L("归档完成"), 996, 784);
        var body = Col(); d.List(body);
        body.Children.Add(T(F("已{0} {1} 项", verb, moved.Count), 26, Ink, true));
        body.Children.Add(Hint(F("未选或跳过 {0} 项", excluded.Count) + (other.Count == 0 ? "" : F("    执行未完成 {0} 项", other.Count))));
        if (moved.Count > 0) body.Children.Add(Hint(plan.Undo ? L("恢复位置") : L("归档位置")));
        var manual = plan.Rows.Where(l => l.Manual).Select(l => l.Id).ToHashSet();
        foreach (var group in moved.OrderByDescending(o => manual.Contains(o.Id)).GroupBy(o => Path.GetDirectoryName(o.Dst)!, StringComparer.OrdinalIgnoreCase))
        {
            string folder = group.Key;
            var summary = T(string.Join("、", group.Take(3).Select(o => Path.GetFileName(o.Dst))) + (group.Count() > 3 ? F(" 等 {0} 项", group.Count()) : ""), 14, Secondary);
            summary.Margin = new Thickness(0, 6, 8, 0);
            var title = T((plan.Undo ? L("个人桌面") : Path.GetRelativePath(plan.Root, folder)) + F("    /    {0} 项", group.Count()), 16, Ink, true);
            title.ToolTip = folder;
            var face = new DockPanel();
            var icon = G("\uE8B7", 25, Accent); icon.Margin = new(6, 0, 16, 0);
            face.Children.Add(icon); face.Children.Add(Col(title, summary));
            body.Children.Add(Block(Sides(face, Btn(L("打开文件夹"), () => OpenFolder(folder), "\uE8B7", Palette.Tint, Accent)), 10));
        }
        if (excluded.Count > 0) body.Children.Add(Hint(plan.Undo ? L("未参与恢复") : L("保留在桌面")));
        foreach (var row in excluded) body.Children.Add(ReasonRow(row.Name, L(row.Reason)));
        if (other.Count > 0) body.Children.Add(Hint(L("需要核对")));
        foreach (var o in other) body.Children.Add(ReasonRow(Path.GetFileName(o.Src), o.Reason.Length == 0 ? L("未完成，请查看记录") : L(o.Reason)));
        d.Status.Text = plan.Undo ? L("可在归档记录中核对恢复结果") : L("可搜索最近 30 天归档的文件");
        bool history = false;
        d.Actions.Children.Clear();
        d.Actions.Children.Add(Btn(L("查看归档记录"), () => { history = true; d.Close(); }));
        d.Actions.Children.Add(MainBtn(L("完成"), d.Close));
        d.ShowDialog();
        if (history) HistoryFor(plan.Id);
    }
    static void OpenFolder(string folder)
    {
        Guard.Check(Directory.Exists(folder), L("原目录已不可用，请核对位置。"));
        Start(folder);
    }
    static Border ReasonRow(string name, string reason)
    {
        var t = T(name, 14, Palette.Ink, true); t.ToolTip = name;
        var why = T(reason, 14, Palette.Warn); why.TextWrapping = TextWrapping.Wrap;
        return Block(Columns((1, t), (1.3, why)), 12);
    }
}

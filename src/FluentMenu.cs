namespace DeskZones;

public sealed class MenuShell : Border
{
    internal bool HasBackdrop { get; private set; }
    public MenuShell()
    {
        Margin = new(2); Padding = new(5); CornerRadius = new(11);
        UseLayoutRounding = true; BorderThickness = new(1); MinWidth = 205;
        MaxHeight = Math.Max(150, SystemParameters.WorkArea.Height - 84);
        BorderBrush = B(Palette.Night ? "38FFFFFF" : "240E233A");
        Background = B(Palette.Surface);
        Loaded += (_,_) => Dispatcher.InvokeAsync(Refresh,DispatcherPriority.Loaded);
        SizeChanged += (_,_) => { if (IsLoaded) Refresh(); };
    }
    void Refresh()
    {
        if (!IsLoaded || !Desktop.TransparencyEnabled()) return;
        var paper = (Application.Current.MainWindow as Desktop)?.MenuPaper(this);
        HasBackdrop = paper != null;
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            var rect = new Rect(0,0,1,1);
            if (paper != null) dc.DrawRectangle(paper,null,rect);
            dc.DrawRectangle(B((paper == null ? "F5" : "DA") + Palette.Surface),null,rect);
        }
        group.Freeze(); Background = new DrawingBrush(group) { Stretch = Stretch.Fill };
    }
}

static class FluentMenu
{
    static readonly ResourceDictionary templates = new() { Source = new Uri("/DeskZones;component/FluentMenu.xaml",UriKind.Relative) };
    static string Icon(string command) => command switch
    {
        "删除此分区…" or "从 DeskZones 移除…" or "回收快捷方式…" or "移到回收站…" => "\uE74D",
        "快速记事" or "速记" or "记录库" => "\uE70F",
        "为此文件建待办" or "新建待办" or "待办与速记" => "\uE73E",
        "定位关联文件" => "\uE723", "置顶" => "\uE718", "复制内容" => "\uE8C8",
        "打开" => "\uE8E5", "文件夹分区 · 映射本地目录，可多选" or "打开所在位置" or "打开所在文件夹" or "打开文件夹" or "映射文件夹" or "映射文件夹…" => "\uE8B7",
        "复制路径" => "\uE8C8", "预览" => "\uE890", "搜索" or "搜索别名" or "搜索此文件夹及子目录…" => "\uE721",
        "日历与时间" => "\uE787", "时钟" => "\uE823",
        "属性" => "\uE946",
        "增加分区" or "图标分区 · 仅分组，不移动文件" or "新建分区" or "新建分区…" or "添加文件夹标签…" or "作为本区文件夹标签打开" => "\uE710",
        "主题与背景" or "分区底色" or "标签颜色…" => "\uE790",
        "锁定全部分区" or "锁定分区" => "\uE72E", "解除全局锁定" or "解锁分区" => "\uE785",
        "设置" or "分区设置…" or "管理当前标签…" => "\uE713",
        "调整大小…" => "\uE740", "展开" => "\uE70D", "折叠" => "\uE70E",
        "显示方式" or "切换标签" or "分类浏览" => "\uE8FD", "排序方式" => "\uE8CB",
        "归档记录" => "\uE81C", "退出 DeskZones" => "\uE7E8", "重命名" or "重命名标签…" => "\uE8AC",
        "移除分区" or "移除标签（保留文件夹）" => "\uE711", "向左移动" => "\uE72B", "向右移动" => "\uE72A",
        "撤销上次分组" or "回到默认分组" => "\uE7A7", "全选本区" => "\uE8B3",
        "重试恢复原图标" or "桌面图标设置" or "临时显示原图标" or "继续自动收纳" or "嵌入 Windows 桌面" or "桌面显示器…" => "\uE7F4", "刷新" => "\uE72C",
        "布局管理" or "分区排列" or "加入分区（不移动文件）…" => "\uECA5",
        "使用方式" => "\uE897", "挑选常用应用" => "\uE734", "切换至浅色" or "切换至深色" => "\uE706",
        "更多操作" => "\uE712", "显示收纳面板" or "收回所有分区" or "打开面板 / 收回分区" or "打开收纳面板" => "\uE73F",
        "显示其他分区" or "隐藏或显示分区" => "\uE890", "找回所有分区" or "恢复桌面排列" => "\uE777",
        "重新定位" => "\uE707", "返回映射根目录" => "\uE80F", "在资源管理器中打开当前位置" or "映射文件夹（可多选）" => "\uE8B7",
        _ when command.StartsWith("Pin in place") => "\uE718",
        _ when command.StartsWith("Unpin") => "\uE77A",
        _ when command.StartsWith("Archive preview") || command.Contains("封存") => "\uE7B8",
        _ when command.Contains("归档") => "\uE7B8",
        _ when command.StartsWith("固定") => "\uE718",
        _ when command.StartsWith("取消固定") => "\uE77A",
        _ => ""
    };
    static void Style(ItemsControl menu)
    {
        foreach (var control in menu.Items)
        {
            if (control is Separator line)
            {
                line.Template = (ControlTemplate)templates["Divider"]; line.Background = B(Palette.Line); continue;
            }
            if (control is not MenuItem item || item.Header is not string raw) continue;
            var command = Language.Source(raw);
            var key = raw.EndsWith("   Ctrl+Shift+C") || command is "预览   Space" or "属性   Alt+Enter" or "全选本区   Ctrl+A" or "撤销上次分组    Ctrl+Z" ? raw.Split("   ",2) : [raw];
            string label = key[0].TrimEnd();
            item.Template = (ControlTemplate)templates["Command"];
            item.Background = Brushes.Transparent; item.BorderBrush = B(Palette.Accent);
            var glyph = G(raw.StartsWith(L("桌面图标") + " · ") ? "\uE7F4" : item.IsChecked ? "\uE73E" : item.IsCheckable ? "" : Icon(raw.EndsWith("   Ctrl+Shift+C") ? "复制路径" : command.Split("   ",2)[0].TrimEnd()),15,item.IsChecked ? Palette.Accent : Palette.Ink);
            glyph.Width = 22;
            var text = T(label,14); text.Margin = new(7,0,18,0); text.MaxWidth = 350;
            if (command == "删除此分区…") glyph.Foreground = text.Foreground = B(Palette.Night ? "FFAAA3" : "AE251B");
            var row = new DockPanel { LastChildFill = true };
            row.Children.Add(glyph);
            if (item.HasItems || key.Length > 1)
            {
                var end = item.HasItems ? G("\uE76C",11,Palette.Muted) : T(key[1].Trim(),12,Palette.Muted);
                DockPanel.SetDock(end,Dock.Right); row.Children.Add(end);
            }
            row.Children.Add(text); item.Header = row;
            System.Windows.Automation.AutomationProperties.SetName(item,label);
            if (item.HasItems) Style(item);
        }
    }
    internal static WeakReference<ContextMenu>? Latest;
    internal static void Show(ContextMenu menu)
    {
        if (!SystemParameters.HighContrast)
        {
            for (int i = menu.Items.Count-1; i > 0; --i)
            {
                if (menu.Items[i] is MenuItem { Header: string name } && menu.Items[i-1] is MenuItem &&
                    Language.Source(name) is "属性   Alt+Enter" or "折叠" or "展开" or "删除此分区…" or "从 DeskZones 移除…" or "回收快捷方式…" or "移到回收站…" or "移除分区" or "移除标签（保留文件夹）" or "退出 DeskZones" or "分区底色" or "加入分区（不移动文件）…" or "主题与背景")
                    menu.Items.Insert(i,new Separator());
            }
            menu.Template = (ControlTemplate)templates["Flyout"];
            menu.HasDropShadow = false; menu.Background = Brushes.Transparent;
            menu.FontFamily = new("Segoe UI, Microsoft YaHei UI"); menu.SnapsToDevicePixels = true;
            menu.HorizontalOffset = 0; menu.VerticalOffset = 1;
            Style(menu);
        }
        Latest = new(menu);
        menu.IsOpen = true;
    }
}

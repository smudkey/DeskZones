namespace DeskZones;

static class UI
{
    internal static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T t) yield return t;
            foreach (var x in Descendants<T>(child)) yield return x;
        }
    }
    internal static string L(string key) => Language.Text(key);
    internal static string F(string key, params object?[] values) => string.Format(L(key),values);
    static readonly Dictionary<string, Brush> brushes = [];
    public static Brush B(string hex)
    {
        if (!brushes.TryGetValue(hex, out var b)) { b = (Brush)new BrushConverter().ConvertFromString("#" + hex)!; b.Freeze(); brushes[hex] = b; }
        return b;
    }
    public static Thickness Pad(double x, double y) => new(x, y, x, y);
    public static StackPanel Row(params UIElement[] es) { var s = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var e in es) s.Children.Add(e); return s; }
    public static StackPanel Col(params UIElement[] es) { var s = new StackPanel(); foreach (var e in es) s.Children.Add(e); return s; }
    public static TextBlock T(string str, double size = 14, string? color = null, bool bold = false) => new() { Text = str, Foreground = B(color ?? Palette.Ink), FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    public static TextBlock G(string code, double size = 16, string color = "FFFFFF")
    {
        var t = T(code, size, color); t.FontFamily = new("Segoe Fluent Icons, Segoe MDL2 Assets"); return t;
    }
    static readonly ControlTemplate Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
 <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
 <Grid><Border Background="Transparent" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="7"/>
 <Border Name="h" CornerRadius="7"/><ContentPresenter Name="label" HorizontalAlignment="Center" VerticalAlignment="Center" Margin="{TemplateBinding Padding}"/></Grid>
 <ControlTemplate.Triggers>
 <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="h" Property="BorderBrush" Value="#7895AE"/><Setter TargetName="h" Property="BorderThickness" Value="1"/></Trigger>
 <Trigger Property="IsPressed" Value="True"><Setter TargetName="h" Property="BorderBrush" Value="#5CA9EC"/><Setter TargetName="h" Property="BorderThickness" Value="2"/><Setter TargetName="label" Property="Opacity" Value=".75"/></Trigger>
 <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="h" Property="BorderBrush" Value="#5CA9EC"/><Setter TargetName="h" Property="BorderThickness" Value="2"/></Trigger>
 <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.44"/></Trigger>
 </ControlTemplate.Triggers></ControlTemplate>
 """);
    public static Button Btn(string name, Action? click = null, string icon = "", string? bg = null, string? fg = null, double pad = 14)
    {
        bg ??= Palette.Raised; fg ??= Palette.Ink;
        bool primary=bg==Palette.WindowsBlue;
        if (primary && fg==Palette.OnBlue) fg=Palette.Accent;
        var content = Row();
        if (icon != "") content.Children.Add(G(icon, 15, fg));
        if (name != "") { var label = T(name, 14, fg); if (icon != "") label.Margin = new Thickness(8, 0, 0, 0); content.Children.Add(label); }
        var b = new Button { Cursor = Cursors.Arrow, Template = Template, Background = Brushes.Transparent, BorderThickness=new(bg=="00000000" ? 0 : 1), BorderBrush=B(primary || bg==Palette.Selected ? Palette.Accent : Palette.Line), Content = content, Padding = Pad(pad, 8), VerticalAlignment = VerticalAlignment.Center, Margin = Pad(2, 0), MinHeight = 34 };
        if (name.Length != 0) System.Windows.Automation.AutomationProperties.SetName(b, name);
        if (click != null) b.Click += (_, _) => Try(click);
        return b;
    }
    public static Button MainBtn(string name, Action? click = null, string icon = "") => Btn(name, click, icon, Palette.WindowsBlue, Palette.OnBlue, 17);
    public static Button Tool(string icon, string tip, Action? click = null, string name = "")
    {
        var b = Btn(name, click, icon, "00000000", "FFFFFF", name == "" ? 8 : 11); b.ToolTip = tip;
        System.Windows.Automation.AutomationProperties.SetName(b, tip); return b;
    }
    public static void Try(Action a) { try { a(); } catch (Exception e) { MessageBox.Show(L(Archive.Describe(e)), L("DeskZones")); } }
    public static Border Card(UIElement e, string? bg = null, double radius = 12, double pad = 0) => new() { Child = e, Background = B(bg ?? Palette.Surface), CornerRadius = new(radius), Padding = new(pad) };
    public static Grid Sides(FrameworkElement left, FrameworkElement right)
    {
        var g = new Grid(); g.ColumnDefinitions.Add(new()); g.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        Grid.SetColumn(right, 1); g.Children.Add(left); g.Children.Add(right); return g;
    }
    public static TextBox Box(string text = "", double w = double.NaN) => new() { Text = text, Width = w, Padding = Pad(10, 8), MinHeight = 36, Background = B(Palette.Surface), BorderBrush = B(Palette.Line), CaretBrush = B(Palette.Ink), VerticalContentAlignment = VerticalAlignment.Center, Foreground = B(Palette.Ink), FontSize = 14 };
    public static TextBlock Hint(string name) { var t = T(name, 13, Palette.Muted); t.TextWrapping = TextWrapping.Wrap; t.Margin = Pad(0, 7); return t; }
    public static void Menu(FrameworkElement host, params (string Name, Action Action)[] items)
    {
        PopulateMenu(host, null, items);
    }
    public static void PopulateMenu(FrameworkElement host, Action<ContextMenu>? first, params (string Name, Action Action)[] items)
    {
        var m = new ContextMenu { PlacementTarget = host, FontFamily = new("Microsoft YaHei UI"), FontSize = 14, Padding = new(4), MinWidth = 178 };
        first?.Invoke(m);
        foreach (var pair in items)
        {
            if (pair.Name == "") continue;
            var i = new MenuItem { Header = pair.Name, Padding = Pad(8, 6) }; i.Click += (_, _) => Try(pair.Action); m.Items.Add(i);
        }
        FluentMenu.Show(m);
    }
    public static string? SelectFolder(Window w, string title, string dir = "")
    {
        var f = new Microsoft.Win32.OpenFolderDialog { Title = title, Multiselect = false };
        if (Directory.Exists(dir)) f.InitialDirectory = dir;
        return f.ShowDialog(w) == true ? f.FolderName : null;
    }
    public static string? Prompt(Window w, string title, string hint, string value, int max = 100)
    {
        var d = new Sheet(w, title, 515, 284); var input = Box(value); input.MaxLength = max;
        d.Body.Children.Add(Col(Hint(hint), input)); string? result = null;
        var ok = MainBtn(L("确定"), () => { result = input.Text.Trim(); d.Close(); }); ok.IsDefault = true;
        d.Actions.Children.Add(ok); d.Loaded += (_, _) => { input.Focus(); input.SelectAll(); }; d.ShowDialog(); return result;
    }
    public static void Start(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    public static void Locate(string path) => Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = true });
}
sealed class Sheet : Window
{
    public readonly DockPanel Body = new();
    public readonly WrapPanel Actions = new() { HorizontalAlignment=HorizontalAlignment.Right };
    internal readonly TextBlock Heading;
    public readonly TextBlock Status = T("", 13, Palette.Muted);
    public bool Busy;
    readonly Border head, foot;
    readonly TextBlock headIcon;
    readonly FrameworkElement? captionButtons;
    internal void RefreshPalette()
    {
        Background = ((DockPanel)Content).Background = B(Palette.Base);
        Foreground = Heading.Foreground = B(Palette.Ink);
        headIcon.Foreground = B(Palette.Accent);
        head.Background = foot.Background = B(Palette.Chrome);
        head.BorderBrush = foot.BorderBrush = B(Palette.Line);
        if (captionButtons!=null)
            foreach (var glyph in Descendants<TextBlock>(captionButtons)) glyph.Foreground=B(Palette.Ink);
        WindowDesign.Finish(this);
    }
    public Sheet(Window? owner, string title, double w = 900, double h = 620)
    {
        Title = L("DeskZones   /   ") + title;
        if (owner is Desktop && Application.Current.Windows.OfType<Sheet>().FirstOrDefault(s => s.IsActive && s.IsVisible) is Sheet active)
            owner = active;
        if (owner?.IsVisible == true) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; }
        else { WindowStartupLocation = WindowStartupLocation.CenterScreen; ShowInTaskbar = true; }
        Width = Math.Min(w, SystemParameters.WorkArea.Width - 24); Height = Math.Min(h, SystemParameters.WorkArea.Height - 30);
        Background = B(Palette.Base); MinWidth = Math.Min(Width, 650); MinHeight = Math.Min(Height, 320);
        ResizeMode = ResizeMode.CanResizeWithGrip; FontFamily = new("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI"); FontSize = 14;
        var root = new DockPanel { Background = B(Palette.Base) };
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        Foreground = B(Palette.Ink);
        var glyph = DeskZones.Language.Source(title) switch
        {
            "快速记事" or "编辑记录" or "记录库" => "\uE70F",
            "新建待办" => "\uE73E",
            "桌面图标设置" => "\uE7F4",
            "主题与背景" => "\uE790",
            "分类浏览" => "\uE8FD",
            "删除分区" or "移除图标" or "移到回收站" => "\uE74D",
            "尚有未应用的更改" => "\uE7BA",
            "调整分区大小" => "\uE740",
            "布局管理" => "\uE91B",
            "设置" or "分区设置" => "\uE713",
            "搜索" => "\uE721",
            "归档完成" or "恢复完成" => "\uE73E",
            "恢复此文件" or "批量恢复" => "\uE7A7",
            "归档预览" or "操作结果" => "\uE7B8",
            "归档记录" => "\uE81C",
            "分类规则" or "编辑规则" or "新增规则" => "\uE8FD",
            "布局与快照" => "\uE91B",
            "挑选常用应用" => "\uE734",
            _ => "\uE8A5"
        };
        var titleText = Heading = T(title, 16, Palette.Ink, true);
        titleText.Margin = new Thickness(10, 0, 10, 0);
        var heading = new DockPanel { Margin = new Thickness(19,0,0,0),Height=49 };
        if (!SystemParameters.HighContrast)
        {
            captionButtons=WindowDesign.Caption(this);
            DockPanel.SetDock(captionButtons,Dock.Right);
            heading.Children.Add(captionButtons);
        }
        headIcon=G(glyph,18,Palette.Accent);
        heading.Children.Add(DeskZones.Language.Source(title)=="设置" ? WindowDesign.Mark(25) : headIcon);
        heading.Children.Add(titleText);
        head = Card(heading, Palette.Chrome, 0); head.BorderThickness = new Thickness(0, 0, 0, 1); head.BorderBrush = B(Palette.Line);
        DockPanel.SetDock(head, Dock.Top); root.Children.Add(head);
        Status.Margin = new(6,0,10,0);
        root.SizeChanged+=(_,_)=>Actions.MaxWidth=Math.Max(220,root.ActualWidth-(Status.Text.Length==0?30:116));
        foot = Card(Sides(Status, Actions), Palette.Chrome, 0, 13); foot.BorderBrush = B(Palette.Line); foot.BorderThickness = new Thickness(0, 1, 0, 0); DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);
        Actions.Children.Add(Btn(L("关闭"), Close)); Body.Margin = new Thickness(22, 14, 22, 16); root.Children.Add(Body);
        Content = root; PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && !Busy && Keyboard.FocusedElement is not ComboBox { IsDropDownOpen: true }) { e.Handled = true; Close(); } };
        Closing += (_, e) => { if (Busy) e.Cancel = true; };
        Loaded+=(_,_)=>Motion.Enter(Body);
    }
    public new void Top(UIElement node) { DockPanel.SetDock(node, Dock.Top); Body.Children.Add(node); }
    public void List(UIElement node) => Body.Children.Add(new ScrollViewer { Content = node, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
}

namespace DeskZones;

sealed partial class Desktop
{
    static (string Id, string Title, string Glyph)[] Pages => [
        ("icons", L("桌面图标"), "\uE7F4"), ("zones", L("分区与标签"), "\uECA5"),
        ("layout", L("布局与吸附"), "\uE8FD"), ("theme", L("主题与背景"), "\uE790"),
        ("archive", L("归档与恢复"), "\uE7B8"), ("general", L("通用"), "\uE713")];

    SettingsHost? currentSettings;
    void Settings() => OpenSettings(prefs.SettingsPage);
    void DesktopIconSettings() => OpenSettings("icons");
    void ZoneSettings(Zone? initial = null, int? initialTab = null) => OpenSettings("zones", initial, initialTab);
    void Appearance() => OpenSettings("theme");

    void OpenSettings(string page, Zone? zone = null, int? tab = null)
    {
        if (currentSettings != null) { currentSettings.Window.Activate(); return; }
        if (zone != null)
        {
            prefs.SettingsZone = zone.Id;
            prefs.SettingsTab = zone.At(tab ?? zone.Page).Id;
        }
        var host = currentSettings = new SettingsHost(this);
        try { host.Show(Pages.Any(p => p.Id == page) ? page : "icons"); }
        finally { currentSettings = null; }
    }

    sealed class SettingsHost
    {
        readonly Desktop app;
        public readonly Sheet Window;
        public readonly DockPanel Body = new();
        public WrapPanel Actions => Window.Actions;
        public TextBlock Status => Window.Status;
        readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromSeconds(1) };
        readonly Dictionary<string, double> offsets = [];
        readonly Dictionary<string, string> focus = [];
        public string Page { get; private set; } = "";
        public bool TypographyPage;
        public bool AppThemePage,FocusAppearanceTab;
        public Skin? PendingApp;
        public ZoneDraft? PendingZone;
        public Action? Stash;
        public bool OtherDraft => Page=="theme" && (AppThemePage ? PendingZone!=null : PendingApp!=null);
        string ViewKey => Page=="theme" && AppThemePage ? "theme-app" : Page;
        public void SwitchAppearance(bool software)
        {
            if (Window.Busy || switching || closed || AppThemePage==software) return;
            Remember();
            if (Dirty?.Invoke()==true) Stash?.Invoke();
            FocusAppearanceTab=Keyboard.FocusedElement is Button {IsKeyboardFocused:true};
            AppThemePage=software;
            Render(Page);
        }
        public Func<bool>? Dirty;
        public Func<Task<bool>>? Apply;
        public Action? UpdateState;
        Action? adapt;
        bool switching, closed;

        public SettingsHost(Desktop desktop)
        {
            app = desktop;
            Window = new Sheet(app, L("设置"), 1000, 756);
            Window.Body.Margin = new(0);
            Window.SizeChanged += (_,_) => { adapt?.Invoke(); };
            tick.Tick += (_,_) => UpdateState?.Invoke();
            Window.Closing += (_, e) =>
            {
                if (closed || app.exiting) return;
                if (switching || Window.Busy || OtherDraft || Dirty?.Invoke() == true)
                {
                    e.Cancel = true;
                    if (!switching && !Window.Busy) Window.Dispatcher.InvokeAsync(() => Navigate(null));
                }
            };
            Window.Closed += (_,_) => { closed = true; tick.Stop(); };
        }
        public void Show(string page)
        {
            Render(page);
            tick.Start();
            try { Window.ShowDialog(); }
            finally { tick.Stop(); }
        }
        public void List(UIElement content) => Body.Children.Add(new ScrollViewer
        {
            Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        });
        public void Top(UIElement element) { DockPanel.SetDock(element, Dock.Top); Body.Children.Add(element); }
        ScrollViewer? Scroller => Body.Children.OfType<ScrollViewer>().FirstOrDefault();

        void Remember()
        {
            if (Scroller is { } scroller) offsets[ViewKey] = scroller.VerticalOffset;
            if (Keyboard.FocusedElement is FrameworkElement element && Body.IsAncestorOf(element))
                focus[ViewKey] = System.Windows.Automation.AutomationProperties.GetName(element);
        }
        public void Refresh(string? target = null, bool saved = false)
        {
            Remember();
            if (target != null) focus[ViewKey] = target;
            Render(Page);
            if (saved) Saved();
        }
        public void Saved()
        {
            Status.Text = app.writeBlocked ? L("设置未写入，请检查本地记录") : L("已保存");
            Status.Foreground = B(app.writeBlocked ? Palette.Warn : Palette.Good);
            Motion.Enter(Status,0,125);
        }
        public void Child(Action action, string label)
        {
            Remember();
            action();
            if (!app.exiting && !closed) { focus[ViewKey] = label; Render(Page); }
        }
        public void Leave(Action action)
        {
            closed = true;
            Window.Close();
            Window.Dispatcher.InvokeAsync(() => Try(action));
        }
        public void ExecuteApply() => Navigate(Page, true);

        // Navigation and window close share a single pending-change decision.
        async void Navigate(string? target, bool applyNow = false)
        {
            if (switching || Window.Busy || closed || (target == Page && !applyNow)) return;
            switching = true;
            try
            {
                Remember();
                // Resolve each appearance draft separately. An explicit Apply only
                // commits the visible editor, never the other tab's pending changes.
                while (true)
                {
                    bool commit = applyNow;
                    if (!applyNow && Dirty?.Invoke() == true)
                    {
                        var q = new Sheet(Window, L("尚有未应用的更改"), 584, 246);
                        var question=L("应用更改后再离开，或放弃本页的更改。");
                        if (Page=="theme") question=L(AppThemePage ? "软件主题" : "分区外观")+" · "+question;
                        q.List(Hint(question));
                        q.Actions.Children.Clear();
                        int choice = 0;
                        var keep = Btn(L("继续编辑"), q.Close);
                        keep.IsDefault = true;
                        q.Actions.Children.Add(keep);
                        q.Actions.Children.Add(Btn(L("放弃更改"), () => { choice = 1; q.Close(); }));
                        q.Actions.Children.Add(MainBtn(L("应用更改"), () => { choice = 2; q.Close(); }));
                        q.ShowDialog();
                        if (choice == 0) return;
                        commit = choice == 2;
                    }
                    if (commit && Apply != null)
                    {
                        Window.Busy = true;
                        Window.Actions.IsEnabled = Window.Body.IsEnabled = false;
                        try { if (!await Apply()) return; }
                        finally { Window.Busy = false; Window.Actions.IsEnabled = Window.Body.IsEnabled = true; }
                    }
                    if (applyNow || !OtherDraft) break;
                    AppThemePage=!AppThemePage;
                    Render(Page);
                }
                Dirty = null;
                if (target == null) { closed = true; Window.Close(); return; }
                Render(target);
                if (applyNow) Saved();
            }
            catch (Exception ex) { Status.Text = L("未完成：") + ex.Message; Status.ToolTip = Status.Text; }
            finally { switching = false; }
        }

        void Render(string page)
        {
            string previous = Page;
            Page = page;
            Dirty = null; Apply = null; UpdateState = null; Stash=null;
            var d = Window;
            var pages = Pages;
            var current = pages.First(p => p.Id == page);
            if (app.prefs.SettingsPage != page) { app.prefs.SettingsPage = page; app.Save(); }
            d.Title = L("DeskZones   /   ") + current.Title;
            d.Heading.Text = L("DeskZones") + "  ·  " + L("设置");
            d.Heading.ToolTip = null;
            d.RefreshPalette();
            d.Actions.Children.Clear();
            d.Actions.Children.Add(Btn(L("关闭"), () => Navigate(null)));
            Status.Foreground = B(Palette.Muted);
            Status.Text = L("更改即时保存");
            Status.ToolTip = null;
            Status.TextWrapping = TextWrapping.Wrap;
            if (Body.Parent is Panel old) old.Children.Remove(Body);
            d.Body.Children.Clear(); Body.Children.Clear();
            var rail = Col();
            var compact = new ComboBox
            {
                ItemsSource = pages.Select(p => p.Title).ToArray(),
                SelectedIndex = Array.FindIndex(pages, p => p.Id == page),
                VerticalContentAlignment = VerticalAlignment.Center, Height = 36, Margin = new(0,0,0,10)
            };
            System.Windows.Automation.AutomationProperties.SetName(compact, L("设置分类"));
            compact.SelectionChanged += (_,_) =>
            {
                if (compact.SelectedIndex < 0 || !compact.IsLoaded) return;
                int next = compact.SelectedIndex;
                if (pages[next].Id == page) return;
                compact.SelectedIndex = Array.FindIndex(pages, p => p.Id == page);
                Navigate(pages[next].Id);
            };
            int oldIndex = Array.FindIndex(pages,p=>p.Id==previous);
            int index = compact.SelectedIndex;
            bool animate = d.IsVisible && oldIndex>=0 && oldIndex!=index;
            var marker = new Border { Background=B(Palette.WindowsBlue),CornerRadius=new(2),
                Width=3, Height=21,HorizontalAlignment=HorizontalAlignment.Left,
                VerticalAlignment=VerticalAlignment.Top, Margin=new(2,index*48+11,0,0), IsHitTestVisible=false };
            foreach (var p in pages)
            {
                bool on = page == p.Id;
                var tone = on ? Palette.Accent : Palette.Ink;
                var b = Btn(p.Title, () => Navigate(p.Id), "", "00000000", tone, 0);
                b.HorizontalAlignment = HorizontalAlignment.Stretch;
                b.Margin = new(0, 0, 0, 4); b.Height = 44; b.Padding = new(0);
                var glyph = G(p.Glyph, 17, tone); glyph.Width = 22;
                var text = T(p.Title, 14, tone, on); text.Margin = new(11,0,0,0);
                var row = Row(glyph, text); row.Width = 152;
                b.Content = row;
                System.Windows.Automation.AutomationProperties.SetHelpText(b, on ? L("当前页") : L("切换设置页"));
                rail.Children.Add(b);
            }
            var nav = new Grid();
            nav.Children.Add(rail); nav.Children.Add(marker);
            if (animate) Motion.SlideMarker(marker,(oldIndex-index)*48);
            var aside = new DockPanel { Margin = new(12,16,12,12) };
            var version = T("v1.4.39", 12, Palette.Muted);
            var legend = Sides(T(L("当前布局"),13,Palette.Muted,true),version);
            legend.Margin=new(1,0,1,7);
            var map=app.LayoutMap(new("",default,app.layout,[],0,0,false),mini:true);
            map.Width=174;map.Height=98;
            var mapButton=Btn(L("当前布局"),()=>Navigate("layout"),bg:"00000000",pad:0);
            mapButton.Content=Col(legend,map);mapButton.Padding=new(0);mapButton.ToolTip=L("布局与吸附");
            mapButton.HorizontalAlignment=HorizontalAlignment.Center;mapButton.Margin=new(0,0,0,6);
            DockPanel.SetDock(mapButton,Dock.Bottom); aside.Children.Add(mapButton);
            aside.Children.Add(new ScrollViewer { Content=nav, HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled, VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
            var side = Card(aside, Palette.Chrome, 0);
            side.Width = 212; side.BorderBrush = B(Palette.Line); side.BorderThickness = new(0,0,1,0);
            DockPanel.SetDock(side, Dock.Left); d.Body.Children.Add(side);
            var pane = new DockPanel { Margin = new(24,18,24,12) };
            var heading = T(current.Title, 23, Palette.Ink, true);
            var pageName=new Grid();
            pageName.Children.Add(heading);pageName.Children.Add(compact);
            compact.Margin=new(0);
            FrameworkElement header=page=="theme" ? Sides(pageName,AppearanceTabs(this)) : pageName;
            if (page=="theme") pageName.Margin=new(0,0,16,0);
            header.Margin=new(0,0,0,16);
            DockPanel.SetDock(header,Dock.Top);pane.Children.Add(header);
            pane.Children.Add(Body); d.Body.Children.Add(pane);
            adapt = () =>
            {
                bool small = (d.ActualWidth > 0 ? d.ActualWidth : d.Width) < 880;
                side.Visibility = heading.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
                mapButton.Visibility = d.ActualHeight is > 0 and < 585 ? Visibility.Collapsed : Visibility.Visible;
                compact.Visibility = small ? Visibility.Visible : Visibility.Collapsed;
            };
            adapt();
            switch (page)
            {
                case "icons": app.IconPage(this); break;
                case "zones": app.ZonePage(this); break;
                case "theme": app.AppearancePage(this); break;
                default: app.OptionsPage(this); break;
            }
            if (app.writeBlocked) Saved();
            if (animate) Motion.Enter(pane,index>oldIndex ? 7 : -7);
            var view = Scroller;
            bool focusTab=FocusAppearanceTab;
            d.Dispatcher.InvokeAsync(() =>
            {
                if (closed || page != Page || view != Scroller) return;
                var name = focus.GetValueOrDefault(ViewKey);
                if (!focusTab && !string.IsNullOrEmpty(name))
                    Descendants<Control>(Body).FirstOrDefault(c => c.Focusable && c.IsVisible &&
                        System.Windows.Automation.AutomationProperties.GetName(c) == name)?.Focus();
                view?.ScrollToVerticalOffset(offsets.GetValueOrDefault(ViewKey));
            }, DispatcherPriority.ContextIdle);
        }
    }

    static ControlTemplate? switchTemplate;
    sealed class SettingGroup : Border
    {
        readonly StackPanel rows = Col();
        public SettingGroup()
        {
            Child=rows; Background=B(Palette.Surface); CornerRadius=new(11);
            BorderThickness=new(1); BorderBrush=B(Palette.Line);
        }
        public void Add(string glyph,string label,FrameworkElement control,string? detail=null)
        {
            if (rows.Children.Count!=0)
                rows.Children.Add(new Border { Background=B(Palette.Line),Height=1, Margin=new(49,0,0,0),Opacity=.7 });
            var name=T(label,14,Palette.Ink,true);
            var info=Col(name);
            if (!string.IsNullOrEmpty(detail))
            {
                var description=Hint(detail);description.Margin=new(0,4,0,0);
                info.Children.Add(description);
            }
            info.VerticalAlignment=VerticalAlignment.Center;
            info.Margin=new(0,0,14,0);
            var symbol=G(glyph,17,Palette.Accent);symbol.Width=21;
            var row=Sides(Columns((-34,symbol),(1,info)),control);
            row.Margin=new(15,detail==null?9:13,13,detail==null?9:13);
            rows.Children.Add(row);
        }
    }
    static CheckBox Switch(string label, bool value)
    {
        var box = new CheckBox { IsChecked = value, VerticalAlignment = VerticalAlignment.Center, Margin = Pad(4,0) };
        System.Windows.Automation.AutomationProperties.SetName(box,label);
        if (SystemParameters.HighContrast) return box;
        switchTemplate ??= (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="CheckBox">
              <Border Name="ring" CornerRadius="16" BorderThickness="2" Padding="2" Background="Transparent">
                <Border Name="track" Width="42" Height="22" CornerRadius="11" Background="{TemplateBinding Background}">
                  <Ellipse Name="dot" Width="14" Height="14" Margin="4" Fill="White" HorizontalAlignment="Left"/>
                </Border>
              </Border>
              <ControlTemplate.Triggers>
                <Trigger Property="IsChecked" Value="True"><Setter TargetName="dot" Property="HorizontalAlignment" Value="Right"/><Setter TargetName="track" Property="Background" Value="{Binding Foreground, RelativeSource={RelativeSource TemplatedParent}}"/></Trigger>
                <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="track" Property="Opacity" Value=".86"/></Trigger>
                <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="ring" Property="BorderBrush" Value="#438FDD"/></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate>
            """);
        box.Template = switchTemplate;
        box.Width=box.MinWidth=52;
        box.HorizontalAlignment=HorizontalAlignment.Right;
        box.Background = B(Palette.Muted); box.Foreground = B(Palette.WindowsBlue);
        box.Loaded+=(_,_)=>{
            if (box.Template.FindName("dot",box) is System.Windows.Shapes.Ellipse dot)
                dot.Fill=B(box.IsChecked==true ? Palette.OnBlue : "FFFFFF");
        };
        box.Click+=(_,_)=>Motion.Toggle(box);
        return box;
    }
    void OptionsPage(SettingsHost hub)
    {
        var list = Col();
        hub.List(list);
        var d = hub.Window;
        SettingGroup? group=null;
        void Section(string title)
        {
            group=null;
            var label = T(title,15,Ink,true);
            label.Margin = new(2, 18, 0, 9);
            list.Children.Add(label);
        }
        void Item(string symbol, string title, string desc, FrameworkElement control)
        {
            if (group==null) list.Children.Add(group=new SettingGroup());
            group.Add(symbol,title,control,desc);
        }
        void Toggle(string symbol, string label, string desc, bool value, Action<bool> update)
        {
            var control = Switch(label, value);
            control.Click += (_,_) => Try(() =>
            {
                update(control.IsChecked == true);
                SaveNow(); hub.Saved();
            });
            Item(symbol,label,desc,control);
        }
        Button Child(string label, Action action) => Btn(label, () => hub.Child(action, label));
        if (hub.Page == "layout")
        {
            Toggle("\uE7C4",L("边缘吸附"),L("同列分区自动对齐左右边缘，也可吸附到桌面边缘。按住 Alt 暂停吸附。"),
                prefs.SnapEdges, value => prefs.SnapEdges = value);
            Toggle("\uE8B0",L("拖动时自动让位"),L("拖到已有分区上时，未锁定的分区会让出位置。移开可复原，松手后保存。"),
                prefs.AutoYield, value => prefs.AutoYield = value);
            Toggle("\uE72E",L("锁定全部分区"),L("禁止移动和缩放。解除后保留原来单独锁定的分区。"),
                prefs.LockAll, value => { if (value != prefs.LockAll) ToggleLocks(); });
            Toggle("\uE8C4",L("隐藏空分区"),L("面板中自动隐藏没有内容的内置分区。"),prefs.HideUnused,
                value => { prefs.HideUnused = value; ArrangeAfterEdit(); Draw(); });
            Section(L("布局管理"));
            Item("\uE7F4",L("桌面显示器"),MonitorLabel(),Child(L("选择显示器"), ChooseMonitor));
            Item("\uE91B",L("布局管理"),L("排列分区、切换布局或恢复快照。"),Child(L("管理布局"), Restore));
            Item("\uE8FD",L("桌面排列"),L("只重排嵌入桌面的分区，不移动文件。"),Btn(L("重置排列"), () =>
            {
                if (prefs.LockAll) { d.Status.Text = L("请先解除全局锁定"); return; }
                if (MessageBox.Show(d,L("重置桌面分区的位置和尺寸？可从布局管理恢复切换前的布局。"), L("重置排列"),
                    MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
                store.Save("prior-workspace",CaptureLayout(L("切换前的布局")));
                ResetNative(); SaveNow(); hub.Saved();
            }));
        }
        else if (hub.Page == "archive")
        {
            Item("\uE8B7", L("归档位置"), prefs.Target, Btn(L("选择文件夹"), () =>
            {
                var t = SelectFolder(d,L("选择与桌面相同磁盘的本地目录"),prefs.Target);
                if (t == null) return;
                Guard.Root(paths,t); prefs.Target = t; prefs.Revision++; SaveNow(); hub.Refresh(L("选择文件夹"), true);
            }));
            Item("\uE8FD",L("分类规则"),L("按名称、修改时间和类型建议子目录。"),Child(L("管理规则"),Rules));
            Item("\uE81C",L("归档记录与恢复"),L("查看已移动的文件，按记录恢复原件。"),Btn(L("归档记录"),() => hub.Leave(History)));
            hub.Status.Text = L("文件移动前需预览并确认");
        }
        else
        {
            var language = Btn(DeskZones.Language.Label);
            language.Click += (_,_) => Menu(language,DeskZones.Language.Choices.Select(choice => ((choice.Code == prefs.Language ? "✓  " : "") + choice.Label,
                (Action)(() => { SetLanguage(choice.Code); hub.Refresh(choice.Label, true); }))).ToArray());
            Item("\uE774", L("语言 / Language"), L("更改界面语言，无需重新启动。"),language);
            StartupOption(hub,Item);
            Toggle("\uE768",L("界面动画"),Motion.SystemEnabled ?
                L("窗口、切页和分区展开时使用短动画。遵循 Windows 动画设置。") :
                L("当前系统未启用动画。Windows 恢复动画后，此设置生效。"),
                prefs.Animations,value=>Motion.Allowed=prefs.Animations=value);
            var keys = Switch(L("全局快捷键"),prefs.QuickKeys);
            keys.Click += (_,_) =>
            {
                if (shot) { keys.IsChecked = prefs.QuickKeys; return; }
                prefs.QuickKeys = keys.IsChecked == true;
                if (!prefs.QuickKeys) StopQuickKeys();
                else if (!StartQuickKeys())
                {
                    keys.IsChecked = false; d.Status.Text = L("快捷键被占用，未启用全局快捷键。"); return;
                }
                SaveNow(); hub.Saved();
            };
            Item("\uE765", L("全局快捷键"), L("Ctrl+Alt+Y 搜索文件，Ctrl+Alt+J 快速记事。"),keys);
            Item("\uE81C", L("最近打开"), L("只清除搜索中的最近记录，保留文件及归档历史。"),Btn(L("清空记录"), () =>
            {
                if (MessageBox.Show(d,L("清空在 DeskZones 中最近打开的记录？"),L("清空记录"),MessageBoxButton.OKCancel,
                    MessageBoxImage.Question,MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
                prefs.Recent.Clear(); SaveNow(); hub.Saved();
            }));
            Item("\uE73F", L("独立浮窗"), L("将各分区显示为可单独移动的窗口。"), Btn(L("独立浮窗"), () => hub.Leave(() =>
                { if (Embedded) Reveal(); Detach(); })));
            Section(L("关于 DeskZones"));
            var logo = WindowDesign.Mark(42); logo.Margin=new(0,0,14,0);
            var identity = Col(T(L("DeskZones") + "   v1.4.39",16,Ink,true), T(F("开发者：{0}", "Dong Kuifeng"),14,Ink), T("© 2026 Dong Kuifeng   ·   Windows 11 x64",13,Secondary));
            var actions = new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right, VerticalAlignment=VerticalAlignment.Center };
            actions.Children.Add(Child(L("许可与声明"),()=>LicenseCenter.Show(d)));
            actions.Children.Add(Btn(L("使用方式"), () => hub.Leave(Welcome)));
            var about = Sides(Row(logo,identity), actions);
            list.Children.Add(Card(about,Palette.Surface,8,16));
        }
    }
}

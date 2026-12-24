namespace DeskZones;

sealed partial class Desktop
{
    async Task SettingsChecks()
    {
        var log = Path.Combine(paths.Home,"..","settings.txt");
        void Check(bool ok,string name)
        {
            File.AppendAllText(log,(ok ? "PASS " : "FAIL ")+name+Environment.NewLine);
            if (!ok) throw new IOException(name);
        }
        static string Name(DependencyObject o)=>System.Windows.Automation.AutomationProperties.GetName(o);
        static void Click(DependencyObject root,string name)
        {
            var b=Descendants<Button>(root).FirstOrDefault(b=>b.IsVisible && b.IsEnabled && Name(b)==name)
                ?? throw new IOException("Missing button: "+name);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        async Task<Sheet> Modal(Action open)
        {
            var old=Application.Current.Windows.OfType<Sheet>().ToList();
            _ = Dispatcher.BeginInvoke(open);
            for(int i=0;i<80;i++)
            {
                await Task.Delay(45);
                if(Application.Current.Windows.OfType<Sheet>().Except(old).FirstOrDefault(s=>s.IsVisible) is Sheet d)
                { await Task.Delay(210); return d; }
            }
            throw new IOException("No dialog");
        }
        var editor=await Modal(Settings);
        void Shot(string name)=>Capture((FrameworkElement)editor.Content,name);
        ComboBox Pick(string label)=>Descendants<ComboBox>(editor).Single(b=>Name(b)==label);
        void ToggleBox(string label)
        {
            var b=Descendants<CheckBox>(editor).Single(s=>Name(s)==label);
            b.IsChecked=b.IsChecked!=true;
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        Check(currentSettings?.Page=="icons" && (string)Pick("回收站").SelectedItem=="常用应用","first page and existing icon location");
        Shot("icons-default");
        Pick("回收站").SelectedIndex=1; await Task.Delay(140);
        Shot("icons-pending");
        Check(editor.Status.Text.Contains("1 项") && !prefs.KeepIcons.Contains("bin"),"draft not yet written");
        var q=await Modal(()=>Click(editor,"布局与吸附"));
        Capture((FrameworkElement)q.Content,"pending-confirm");
        Click(q,"继续编辑"); await Task.Delay(100);
        Check(currentSettings!.Page=="icons" && Pick("回收站").SelectedIndex==1,"keep editing retains draft");
        q=await Modal(editor.Close);
        Click(q,"放弃更改"); await Task.Delay(150);
        Check(!editor.IsVisible && !prefs.KeepIcons.Contains("bin"),"discard during close");
        editor=await Modal(Settings);
        Pick("回收站").SelectedIndex=1;
        q=await Modal(()=>Click(editor,"布局与吸附"));
        Click(q,"应用更改"); await Task.Delay(180);
        Check(currentSettings!.Page=="layout" && store.Load<Prefs>("prefs")!.KeepIcons.Contains("bin"),"apply before leaving for layout");
        ToggleBox("边缘吸附"); ToggleBox("隐藏空分区"); ToggleBox("拖动时自动让位");
        var saved=store.Load<Prefs>("prefs")!;
        Check(!saved.SnapEdges && !saved.HideUnused && !saved.AutoYield && editor.IsVisible && currentSettings.Page=="layout","continuous toggles persisted without dismissal");
        ToggleBox("拖动时自动让位");
        ToggleBox("锁定全部分区");
        Check(prefs.LockAll && editor.IsVisible,"global lock kept settings open");
        ToggleBox("锁定全部分区"); await Task.Delay(180); Shot("layout");
        Click(editor,"分区与标签"); await Task.Delay(130);
        Pick("选择分区").SelectedItem="收件区"; await Task.Delay(120);
        Pick("排序方式").SelectedIndex=1;
        var zone=layout.Zones.Single(z=>z.Id=="inbox");
        var before=Geometry.Of(zone);
        var wasManual = layout.ManualPosition;
        var size=await Modal(()=>Click(editor,"调整大小…"));
        size.Close(); await Task.Delay(220);
        Check(editor.IsVisible && (string)Pick("选择分区").SelectedItem=="收件区" && zone.Sort=="name" && Geometry.Of(zone)==before,"cancel resize keeps zone, sort, geometry");
        Check(Keyboard.FocusedElement is Button focus && Name(focus)=="调整大小…","restore focus to resize action");
        size=await Modal(()=>Click(editor,"调整大小…"));
        Click(size,"应用尺寸"); await Task.Delay(180);
        Check(editor.IsVisible && (string)Pick("选择分区").SelectedItem=="收件区" && wasManual==layout.ManualPosition,"unchanged dimensions preserve target and layout mode");
        Click(editor,"归档与恢复"); await Task.Delay(140); Shot("archive");
        Click(editor,"分区与标签"); await Task.Delay(150);
        Check((string)Pick("选择分区").SelectedItem=="收件区","switching page preserves target");
        editor.Close(); await Task.Delay(110);
        editor=await Modal(Settings);
        Check((string)Pick("选择分区").SelectedItem=="收件区","reopening settings restores page and target");
        editor.Width=710; editor.Height=595; await Task.Delay(260);
        Check(Pick("设置分类").IsVisible && !Descendants<Button>(editor).Any(b=>b.IsVisible && Name(b)=="布局与吸附"),"narrow category picker replaces rail");
        Pick("设置分类").SelectedIndex=2; await Task.Delay(220);
        Check(currentSettings!.Page=="layout" && Pick("设置分类").SelectedIndex==2,"compact picker navigation");
        Shot("compact-layout");
        var scroller = currentSettings.Body.Children.OfType<ScrollViewer>().Single();
        scroller.ScrollToBottom(); await Task.Delay(100);
        var lastOffset = scroller.VerticalOffset;
        var monitor = await Modal(()=>Click(editor,"选择显示器"));
        monitor.Close(); await Task.Delay(180);
        Check(lastOffset>0 && Math.Abs(currentSettings.Body.Children.OfType<ScrollViewer>().Single().VerticalOffset-lastOffset)<2, "return to previous scroll offset");
        editor.Close(); await Task.Delay(150);
        foreach (var lang in new[]{"zh-CN","zh-TW","en"})
        {
            SetLanguage(lang);
            Check(Title.StartsWith("DeskZones") && tray.Text=="DeskZones" &&
                Descendants<TextBlock>(frame.Children[0]).Any(t=>t.Text.StartsWith("DeskZones")),lang+" window and tray identity");
            foreach (var width in new[]{820,870,945,1060,1255,1350})
            {
                Width=width; Height=680; await Task.Delay(140);
                var buttons=Descendants<Button>(frame.Children[0]).Where(b=>b.IsVisible).ToArray();
                var create=buttons.Where(b=>Name(b)==L("新建分区  Ctrl+N")).ToArray();
                Check(create.Length==1 && create[0].Focusable && buttons.All(b=>
                {
                    var x=b.TranslatePoint(new Point(),this).X;
                    return x>=0 && x+b.ActualWidth<=ActualWidth+1;
                }),lang+" "+width+" DIP: create available, toolbar in bounds");
                if (width==820 || width==1350) Capture(content,"panel-"+lang+width);
            }
        }
        SetLanguage("zh-CN");
        TrayMenu(); await Task.Delay(220);
        if(FluentMenu.Latest==null || !FluentMenu.Latest.TryGetTarget(out var menu))throw new IOException("Missing tray");
        var labels=menu.Items.OfType<MenuItem>().Select(Name).ToArray();
        Check(labels[0].Contains("演示模式") && !labels.Contains("继续自动收纳") && labels.Last()=="退出 DeskZones","tray status and scoped actions");
        Capture(menu,"tray"); menu.IsOpen=false;
        await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
        Check(!menu.IsOpen && !menu.IsMouseCaptureWithin,"tray releases mouse before shutdown");
        File.AppendAllText(log,"OK"+Environment.NewLine);
    }
}

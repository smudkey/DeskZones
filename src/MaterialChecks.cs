namespace DeskZones;

sealed partial class Desktop
{
    async Task MaterialChecks()
    {
        var log = Path.Combine(paths.Home,"..","material.txt");
        void Check(bool success,string label)
        {
            File.AppendAllText(log,(success ? "PASS " : "FAIL ") + label + Environment.NewLine);
            if (!success) throw new IOException(label);
        }
        static string Name(DependencyObject o) => System.Windows.Automation.AutomationProperties.GetName(o);
        async Task<Sheet> Modal(Action open)
        {
            _ = Dispatcher.BeginInvoke(open);
            for (int i=0;i<60;i++)
            {
                await Task.Delay(60);
                if (Application.Current.Windows.OfType<Sheet>().FirstOrDefault(w=>w.IsVisible) is Sheet d)
                { await Task.Delay(280); return d; }
            }
            throw new IOException("Dialog not opened");
        }
        async Task<ContextMenu> OpenMenu(Action open,string name)
        {
            open(); await Task.Delay(350);
            if (FluentMenu.Latest == null || !FluentMenu.Latest.TryGetTarget(out var menu)) throw new IOException("Missing menu");
            var plate = Descendants<MenuShell>(menu).Single();
            Check(menu.IsOpen && menu.ActualWidth > 200 && plate.ActualHeight > 30 && plate.CornerRadius.TopLeft > 0 && plate.Effect==null && !menu.HasDropShadow, name+" rounded menu without shadow");
            Check(!TransparencyEnabled() || plate.HasBackdrop, name+" menu backdrop");
            Capture(menu,name);
            return menu;
        }
        void Click(DependencyObject parent,string name) =>
            Descendants<Button>(parent).First(b => b.IsVisible && Name(b)==name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var screen = Forms.Screen.PrimaryScreen!.Bounds;
        var source = await Task.Run(() => WallpaperProvider.Load(screen));
        File.AppendAllText(log,source == null ? "LIVE desktop uses fallback material\n" : "LIVE wallpaper decoded in memory\n");
        Check(source == null || source.Value.Item1.IsFrozen,"Windows wallpaper API available");
        var inbox = layout.Zones.Single(z=>z.Id=="inbox");
        var before = Inbox().Select(e=>e.Path).ToArray();
        var originalRules = prefs.Rules.ToArray();
        await Task.Delay(250);
        prefs.GlassStrength=52; prefs.Frosted=false; Draw();
        await Task.Delay(260); Capture(content,"tint");
        var picker=await Modal(Appearance);
        Click(picker,"毛玻璃"); await Task.Delay(250); Capture((FrameworkElement)picker.Content,"frost-settings");
        Click(picker,"应用分区外观"); await Task.Delay(400);
        Check(prefs.Frosted && store.Load<Prefs>("prefs")!.Frosted,"frost selection persisted");
        picker.Close(); await Task.Delay(130);
        var host=(FrostPlate)zones[inbox.Id];
        Check(!TransparencyEnabled() || host.Backdrop?.Invoke(new Rect(host.RenderSize))?.ImageSource is BitmapSource,"blur bitmap bound to zone");
        Capture(content,"frost");
        var menu=await OpenMenu(()=>ZoneMenu(inbox,host),"zone-menu");
        var commands = menu.Items.OfType<MenuItem>().ToArray();
        Check(commands.Length <= 8 && Name(commands[1]) == "增加分区" && commands[1].Items.Count == 5 && Name(commands[^1]) == "删除此分区…" && Name(commands[0]) == "分区设置…" &&
            commands.Any(i => Name(i) == "预览收件区归档") && !commands.Any(i => i.HasItems && Name(i) != "增加分区" || Name(i) == "主题与背景"),
            "short inbox menu contains local actions, no global or nested settings");
        menu.IsOpen = false;
        var editor = await Modal(() => commands[0].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)));
        ComboBox Pick(Sheet d, string label) => Descendants<ComboBox>(d).Single(b => Name(b) == label);
        Check((string)Pick(editor,"选择分区").SelectedItem == inbox.Caption, "title menu selects its own zone");
        Capture((FrameworkElement)editor.Content, "zone-settings");
        var oldSort = inbox.Sort;
        Pick(editor, "排序方式").SelectedIndex = 1;
        Check(store.Load<Layout>("layout")!.Zones.Single(z => z.Id == "inbox").Sort == "name", "sort change saved in zone editor");
        Pick(editor, "排序方式").SelectedIndex = 0;
        var fav = layout.Zones.Single(z => z.Id == "fav");
        Pick(editor,"选择分区").SelectedItem = fav.Caption;
        await Task.Delay(150);
        Check(Descendants<Button>(editor).Any(b => Name(b) == "挑选常用应用") && inbox.Sort == oldSort, "switching zone updates actions");
        Click(editor,"锁定分区"); await Task.Delay(130);
        Check(fav.Locked && !Descendants<Button>(editor).Any(b => Name(b) == "调整大小…"), "locked zones hide resize");
        Click(editor,"解锁分区"); editor.Close();
        var settings = await Modal(Settings);
        Check(Pick(settings,"选择分区").Items.Count == layout.Zones.Count, "program settings reach every zone");
        Click(settings,"通用"); await Task.Delay(160);
        Check(Descendants<TextBlock>(settings).Any(t => t.Text == "开发者：Dong Kuifeng"), "developer credit in General");
        Capture((FrameworkElement)settings.Content,"program-settings");
        var language=await OpenMenu(()=>Click(settings,"简体中文"),"language-menu");
        var en=language.Items.OfType<MenuItem>().Single(i=>Name(i)=="English");
        language.IsOpen=false; en.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Task.Delay(250);
        Check(store.Load<Prefs>("prefs")!.Language=="en" && inbox.Caption=="Inbox" && settings.IsVisible,"English applied without restart");
        settings.Close(); await Task.Delay(160);
        Check(new Zone { Name="收件区" }.Caption=="收件区" && originalRules.SequenceEqual(prefs.Rules) && before.SequenceEqual(Inbox().Select(e=>e.Path)), "custom names, paths and rules unchanged");
        Capture(content,"english");
        foreach (var (run,name) in new (Action,string)[]{(Settings,"settings-en"),(Appearance,"appearance-en"),(Search,"search-en"),(()=>OpenPlan(Inbox()),"archive-en")})
        {
            var d=await Modal(run);
            Check(!d.Title.Any(c=>c>=0x4e00 && c<=0x9fff),name+" localized title");
            if (name=="archive-en")
                Check(Descendants<TextBlock>(d).Any(t=>t.Text=="File name") && Descendants<Button>(d).Any(b=>Name(b)=="Move 6 items"),"English file heading and move count");
            Capture((FrameworkElement)d.Content,name); d.Close();
        }
        ApplyAppearance(true); await Task.Delay(200);
        var tile=Descendants<Border>(zones[inbox.Id]).First(b=>b.Focusable && b.DataContext is Entry);
        var files=await OpenMenu(()=>AppFileMenu(tile,(Entry)tile.DataContext,inbox),"file-menu-en");
        Check(files.Items.OfType<MenuItem>().Any(item=>Name(item)=="Open"),"English commands");
        files.IsOpen=false;
        SetLanguage("zh-TW"); await Task.Delay(250);
        Check(L("设置")=="設定" && L("文件夹")=="資料夾","traditional script and vocabulary");
        var tw=await Modal(Settings); Capture((FrameworkElement)tw.Content,"settings-tw"); tw.Close();
        SetLanguage("zh-CN"); await Task.Delay(220);
        Check(inbox.Caption=="收件区" && before.All(File.Exists),"switch back without moving files");
        File.AppendAllText(log,"OK"+Environment.NewLine);
    }
}

namespace DeskZones;

sealed partial class Desktop
{
    async Task CheckFlow()
    {
        var log = Path.Combine(paths.Home, "..", "flow.txt");
        void Check(bool success, string label)
        {
            if (!success) throw new IOException(label);
            File.AppendAllText(log, "PASS " + label + Environment.NewLine);
        }
        async Task Wait(Func<bool> done, string label)
        {
            for (int i = 0; i < 180 && !done(); i++) await Task.Delay(50);
            Check(done(), label);
        }
        static string Name(DependencyObject o) => System.Windows.Automation.AutomationProperties.GetName(o);
        static void Click(DependencyObject root, string caption)
        {
            var button = Descendants<Button>(root).FirstOrDefault(b => b.IsVisible && b.IsEnabled && Name(b) == caption) ?? throw new IOException("Missing " + caption + ": " + string.Join(", ", Descendants<Button>(root).Where(b => b.IsVisible).Select(Name)));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        async Task<Sheet> Modal(Action open, string name)
        {
            Sheet? FindWindow() => Application.Current.Windows.OfType<Sheet>().FirstOrDefault(w => w.IsVisible && w.Title.EndsWith(name));
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Background, open);
            await Wait(() => FindWindow() != null, name);
            await Task.Delay(210); return FindWindow()!;
        }
        void SnapWindow(Sheet d, string id) => Capture((FrameworkElement)d.Content, id);
        // No favourites: exercise the first-use layout with the sample Windows apps.
        foreach (var e in desktop.Where(e => e.Source == "演示")) layout.Items[e.Key] = new("apps", 1);
        ArrangeAfterEdit(); Draw(); await Task.Delay(540);
        Check(!zones.ContainsKey("fav") && zones.ContainsKey("apps") && !layout.Zones.Single(z => z.Id == "apps").Closed, "no empty favourite zone");
        Capture(content, "01-panel");
        var appearance = await Modal(Appearance, "主题与背景");
        Click(appearance, "松影"); Click(appearance, "雾林");
        await Task.Delay(180); SnapWindow(appearance, "theme-picker");
        Check(!Descendants<CheckBox>(appearance).Single(c=>c.Content is TextBlock {Text:"同时设为 Windows 桌面壁纸"}).IsEnabled, "demo cannot modify system wallpaper");
        var confirm = await Modal(()=>Click(appearance,"关闭"), "尚有未应用的更改");
        Click(confirm, "放弃更改");
        await Wait(()=>!appearance.IsVisible,"discard preview and close");
        Check(!prefs.DarkZones && prefs.Wallpaper == "lake", "cancel theme preview without mutating preferences");
        var picker = await Modal(Appearance, "主题与背景");
        Click(picker, "松影"); Click(picker, "雾林"); Click(picker, "应用分区外观");
        await Wait(() => picker.IsVisible && !picker.Busy && prefs.ZoneTheme == "grove", "apply colour and background");
        picker.Close(); await Task.Delay(150);
        var saved = store.Load<Prefs>("prefs")!;
        Check(saved.ZoneTheme == "grove" && saved.Theme=="snow" && saved.DarkZones && saved.Wallpaper == "forest", "appearance persisted");
        var last = layout.Zones.Single(z => z.Id == "dirs");
        ToggleLock(last); await Task.Delay(200); Click(content, "锁定全部分区");
        var app = layout.Zones.Single(z => z.Id == "apps");
        var pos = Geometry.Of(app);
        DragZone(app, Area(app), new Vector(45, 50), false, false);
        DragZone(app, Area(app), new Vector(22, 43), true, false);
        Check(pos == Geometry.Of(app) && store.Load<Prefs>("prefs")!.LockAll && layout.Zones.All(Locked), "global lock blocks move and resize and persists");
        note.Visibility = Visibility.Hidden;
        await Task.Delay(380); Capture(content, "theme-locked");
        Click(content, "解除全局锁定");
        Check(last.Locked && !Locked(app), "individual locks survive global unlock");
        ToggleLock(last);
        WritePhoto(ReadPhoto(Path.Combine(paths.Desktop, "湖畔.jpg"), 1400), PhotoPath(Custom));
        var photo = await Modal(Appearance, "主题与背景");
        Click(photo, "图片 1"); Click(photo, "应用分区外观");
        await Wait(() => !photo.Busy && prefs.Wallpaper == Custom, "custom picture selected from local copy");
        photo.Close(); await Task.Delay(180);
        LoadBackground();
        Check(((BitmapImage)((ImageBrush)content.Background).ImageSource).PixelWidth == 1400, "custom picture reload");
        foreach (var (theme, picture) in new[] { ("snow", "lake"), ("jade", "forest"), ("iris", "lilac"), ("sand", "dune"), ("ink", "night"), ("grove", "forest"), ("ember", "dune"), ("orbit", "silk") })
        {
            prefs.Wallpaper = picture; LoadBackground(); ApplyAppearance(Palette.Resolve(theme, false));
            note.Visibility = Visibility.Hidden; await Task.Delay(310);
            Check(app.X == pos.X && app.Y == pos.Y && Palette.Current.Id == theme, "preserve placement in " + theme);
            Capture(content, "skin-" + theme);
        }
        var browse = await Modal(BrowseTypes, "分类浏览");
        var types = Descendants<ListBox>(browse).Single();
        Click(browse, "图片  2");
        await Wait(() => types.Items.Count == 2, "type filter images");
        await Task.Delay(350); SnapWindow(browse, "kind-view");
        var onlyPictures = await Modal(() => Click(browse, "预览归档"), "归档预览");
        Check(Descendants<CheckBox>(onlyPictures).Count() == 3, "classification preflight scoped to visible type");
        Click(onlyPictures, "关闭");
        await Wait(() => !hold && Inbox().Count == 8, "browse does not move files");
        prefs.Wallpaper = "lake"; LoadBackground(); ApplyAppearance(Palette.Choices[0]);
        var d = await Modal(() => OpenPlan(Inbox()), "归档预览");
        var row = Descendants<CheckBox>(d).First(b => Name(b) == "预算表.xlsx");
        var edit = await Modal(() => Click((Grid)row.Parent, "文档"), "更改本次归档位置");
        Descendants<TextBox>(edit).Single().Text = "溪岸项目"; Click(edit, "确定");
        await Task.Delay(130);
        var rules = await Modal(() => Click(d, "分类规则"), "分类规则");
        Click(rules, "关闭"); await Task.Delay(200);
        Check(Descendants<Button>(d).Any(b => Name(b) == "溪岸项目"), "manual target survived closing rules");
        SnapWindow(d, "02-preview");
        var receipt = await Modal(() => Click(d, "确认移动 6 项"), "归档完成");
        Check(archive.Omissions(archive.History().First().Id).Count == 2, "two excluded files saved");
        SnapWindow(receipt, "03-result");
        var h = await Modal(() => Click(receipt, "查看归档记录"), "归档记录");
        var bulk = await Modal(() => Click(h, "批量恢复"), "批量恢复");
        Check(!Descendants<CheckBox>(bulk).Any(b => b.IsChecked == true) && Descendants<Button>(bulk).Any(b => Name(b) == "确认恢复 0 项" && !b.IsEnabled), "batch defaults to zero");
        Click(bulk, "关闭");
        await Wait(() => !hold && !loading && Inbox().Count == 2, "six moved");
        var search = await Modal(Search, "搜索");
        Descendants<TextBox>(search).First().Text = "预算表";
        var list = Descendants<ListBox>(search).Single();
        await Wait(() => list.Items.Count == 1 && (list.SelectedItem as ListBoxItem)?.Tag is Entry { ArchiveItem: not null }, "archived hit via all");
        Click(search, "近期归档"); await Task.Delay(350);
        Check(list.Items.Count == 1 && ((Entry)((ListBoxItem)list.Items[0]).Tag).Path == Path.Combine(prefs.Target, "溪岸项目", "预算表.xlsx"), "archived hit via scope");
        SnapWindow(search, "04-search");
        var one = await Modal(() => Click(search, "恢复此文件…"), "恢复此文件");
        SnapWindow(one, "05-restore");
        var final = await Modal(() => Click(one, "确认恢复 1 项"), "恢复完成");
        Click(final, "完成");
        await Wait(() => !hold && !loading && Inbox().Count == 3, "three remaining on desktop");
        Check(archive.RecentFiles().Count == 5 && File.Exists(Path.Combine(paths.Desktop, "预算表.xlsx")) &&
            File.ReadAllText(Path.Combine(prefs.Target, "文档", "报价单.pdf")) == "旧版", "one restored, five archived, collision intact");
        var again = await Modal(Search, "搜索");
        Descendants<TextBox>(again).First().Text = "预算表";
        var results = Descendants<ListBox>(again).Single();
        await Wait(() => results.Items.Count == 1 && (results.SelectedItem as ListBoxItem)?.Tag is Entry { ArchiveItem: null, Source: "个人桌面" }, "one desktop hit after restore");
        Click(again, "关闭");
        File.AppendAllText(log, "OK");
    }
}

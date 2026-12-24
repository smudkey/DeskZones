namespace DeskZones;

sealed partial class Desktop
{
    bool ValidName(string name, Zone? skip = null)
    {
        if (name.Length == 0 || layout.Zones.Any(z => z != skip && Guard.Same(z.Name, name))) { Flash(L("请输入不重复的分区名")); return false; }
        return true;
    }
    void NewZone(Rect? rect = null)
    {
        var name = Prompt(this, L("新建分区"), L("输入分区名称。拖入图标只调整显示位置。"), "", 24);
        if (name == null || !ValidName(name)) return;
        AddZone(new() { Name = name, X = rect?.X ?? (W - 340) / 2, Y = rect?.Y ?? 60, Width = rect?.Width ?? 340, Height = rect?.Height ?? 210 });
    }
    void AddZone(Zone z) { Snap(); layout.Hidden = false; Clamp(z); layout.Zones.Add(z); Draw(); Save(); if (z.Portal) Schedule(true); }
    void Map(Zone? old, int? targetTab = null)
    {
        var picker = new Microsoft.Win32.OpenFolderDialog
        {
            Title = old == null ? L("选择文件夹 · 多选将在同一分区建立标签") : L("重新定位当前文件夹标签"),
            Multiselect = old == null
        };
        int page = targetTab ?? old?.Page ?? 0;
        if (old != null && Directory.Exists(old.At(page).Root)) picker.InitialDirectory = old.At(page).Root;
        if (picker.ShowDialog(IsVisible ? this : null) != true) return;
        var dirs = picker.FolderNames.Select(LocalTabRoot).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (dirs.Length == 0) return;
        string folder = dirs[0];
        if (old != null)
        {
            var root = folder;
            Guard.Check(!Enumerable.Range(0, old.Tabs.Count + 1).Any(i => i != page && Guard.Same(old.At(i).Root, root)), L("该文件夹已在本分区中。"));
            old.Replace(page, old.At(page) with { Root = root, Sub = "" });
            ShowTab(old, page, true); return;
        }
        var label = Path.GetFileName(folder); if (label == "") label = folder;
        if (label.Length > 24) label = label[..24];
        if (layout.Zones.Any(z => Guard.Same(z.Name, label))) label = Prompt(this, L("映射文件夹"), L("请输入另一个分区名"), "", 24) ?? "";
        if (!ValidName(label)) return;
        var mapped = new Zone { Name = label, Root = folder, X = W - 392, Y = H - 248, Height = 232, Width = 378 };
        if (dirs.Length > 1) AppendFolders(mapped, dirs.Skip(1));
        AddZone(mapped);
    }
    void Map() => Map(null);
    void ZoneMenu(Zone z, FrameworkElement host)
    {
        if (z.Journal) { JournalMenu(z, host); return; }
        if (z.Widget) { TimeMenu(z, host); return; }
        var actions = new List<(string, Action)> { (L("分区设置…"), () => ZoneSettings(z)) };
        if (z.Portal)
            actions.Add((L("打开所在文件夹"), () => OpenFolder(z.Folder)));
        else if (z.Id == "inbox" && Inbox().Count != 0)
            actions.Add((L("预览收件区归档"), () => OpenPlan(Inbox())));
        else if (z.Id == "fav" || z.Id == "apps" && HasFavorites)
            actions.Add((L("挑选常用应用"), PickFav));
        else if (lastGroup?.Zone == z)
            actions.Add((L("撤销上次分组    Ctrl+Z"), UndoGroup));

        actions.Add((L("添加文件夹标签…"), () => ChooseTabs(z)));
        if (!floating) actions.Add((z.Closed ? L("展开") : L("折叠"), () => Fold(z)));
        if (!Locked(z)) actions.Add((L("调整大小…"), () => SizeDialog(z)));
        if (!prefs.LockAll) actions.Add((z.Locked ? L("解锁分区") : L("锁定分区"), () => ToggleLock(z)));
        if (floating) actions.Add((L("收回所有分区"), Reveal));
        actions.Add(DeleteZoneCommand(z));
        ZoneCommands(host, z, actions.ToArray());
    }
    void RenameZone(Zone z)
    {
        var name = Prompt(this, L("重命名分区"), L("名称"), z.Name, 24);
        if (name != null && ValidName(name, z)) { z.Name = name; Save(); Draw(); }
    }
    CancellationTokenSource? activeMenu;
    async void FileMenu(FrameworkElement tile, Entry e, Zone? z, bool keyboard=false)
    {
        activeMenu?.Cancel();
        if (hold || movingZone || exiting || (z==null && e.Shortcut==null)) return;
        var files=FileSelection(e);
        if (demo && e.Shortcut==null && files.Any(f=>!Guard.Under(f.Path,Path.GetDirectoryName(paths.Home)!)))
        {
            Flash(L("演示模式下无法操作示例区外的文件。"));
            return;
        }
        if (files.Length>1 && files.Skip(1).Any(f=>!string.Equals(Path.GetDirectoryName(f.Path),
            Path.GetDirectoryName(e.Path),StringComparison.OrdinalIgnoreCase)))
        {
            Flash(L("请在同一文件夹内多选后打开 Windows 菜单。"));
            return;
        }
        var actions=e.Shortcut is { } system ? SystemActions(system) : FileActions(tile,e,z!,true);
        using var session=new CancellationTokenSource();
        activeMenu=session;
        void Cancel(object? sender,RoutedEventArgs args)=>session.Cancel();
        void Input(object sender,PreProcessInputEventArgs args)
        {
            if (args.StagingItem.Input is MouseButtonEventArgs {ButtonState:MouseButtonState.Pressed} or
                KeyEventArgs {Key:Key.Escape,IsDown:true}) session.Cancel();
        }
        tile.Unloaded+=Cancel;
        InputManager.Current.PreProcessInput+=Input;
        int result;
        try
        {
            result=await ShellMenuHost.Open(tile,files,keyboard,actions,session.Token);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or
            InvalidOperationException or InvalidCastException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            result=ShellFileMenu.Unavailable;
        }
        finally
        {
            tile.Unloaded-=Cancel;
            InputManager.Current.PreProcessInput-=Input;
            if (activeMenu==session) activeMenu=null;
        }
        if (session.IsCancellationRequested || exiting || !tile.IsLoaded || (z!=null && !layout.Zones.Contains(z))) return;
        if (result==ShellFileMenu.Unavailable)
            Flash(L(e.IsZoneLink ? "无法打开 Windows 菜单。按 Delete 可移除分区入口，保留原件。" : "Windows 菜单暂时无法打开，请重试。"));
        else if (result==ShellFileMenu.Failed) Flash(L("Windows 未能完成此操作。"));
        else if (result==ShellFileMenu.Rename) Try(()=>RenameFile(e));
        else if (result==ShellFileMenu.Properties) Try(()=>ShowProperties(tile,e));
        else if (result>=0 && result<actions.Length) Try(actions[result].Action);
    }

#if DESKZONES_CHECKS
    void AppFileMenu(FrameworkElement tile,Entry e,Zone z) => Menu(tile,FileActions(tile,e,z,false));
#endif

    (string Name,Action Action)[] FileActions(FrameworkElement tile,Entry e,Zone z,bool native)
    {
        var keys = !e.Mapped && selection.Contains(e.Key) ? selection.ToArray() : [e.Key];
        var chosen = !e.Mapped && selection.Contains(e.Key) ? Chosen() : [e];
        var editable = chosen.Where(PersonalFile).ToList();
        bool movable = !e.Mapped && editable.Count > 0;
        bool allFixed = movable && editable.All(x => prefs.Fixed.Contains(x.Key));
        (string Name,Action Action)[] actions=[
        (native ? "" : L("打开"), () => OpenEntry(e, z)), (L("打开所在位置"), () => Locate(e.Path)), (L("预览   Space"), () => Preview(e)),
        (e.Folder ? L("作为本区文件夹标签打开") : "", () => AddTabs(z, [e.Path])),
        (L("复制路径") + "   Ctrl+Shift+C", () => CopyPaths(e)),
        (e.IsZoneLink ? L("从分区移除（保留原件）") : native ? "" : demo && !e.Mapped && e.Source == "演示" ? L("从 DeskZones 移除…") : e.App ? L("回收快捷方式…") : L("移到回收站…"), () => DeleteIcon(e, z)),
        (L("为此文件建待办"), () => EditMemo(false,link:e.Path)),
        (movable ? (allFixed ? L("取消固定") : L("固定不动")) + $"（{editable.Count}）" : "", () => PinFiles(editable, !allFixed)),
        (movable ? F("归档预览（{0}）", editable.Count) : "", () => OpenPlan(editable)),
        (e.Mapped ? "" : L("加入分区（不移动文件）…"), () => AssignGroup(tile, keys)),
        (e.Mapped || chosen.Any(f=>f.IsZoneLink) ? "" : L("回到默认分组"), () => { foreach (var k in keys) layout.Items.Remove(k); selection.Clear(); ArrangeAfterEdit(); Save(); Draw(); }
        ),
        (e.Mapped ? "" : L("全选本区   Ctrl+A"), () => ChooseAll(z)),
        (L("搜索别名"), () => { var a = Prompt(this, L("设置别名"), L("只用于搜索，不会重命名原文件。"), prefs.Aliases.GetValueOrDefault(e.Key, "")); if (a != null) { prefs.Aliases[e.Key] = a; Save(); } }),
        (native ? "" : L("属性   Alt+Enter"), () => ShowProperties(tile,e))];
        return actions.Where(a=>a.Name!="").ToArray();
    }
    // Explorer normally starts inline editing in its own list view for this
    // verb. The zone owns the list here, so collect the new name locally.
    void RenameFile(Entry file)
    {
        if (exiting || writeBlocked || hold) return;
        const string changed="文件已变化，请刷新后重试。";
        var before=Guard.ItemStamp(file,changed);
        var name=Prompt(this,L("重命名"),L("名称"),file.Name,255);
        if (name==null || name==file.Name) return;
        Guard.Check(Guard.ValidPart(name,255),L("请输入有效的文件或文件夹名称。"));
        var target=Path.Combine(Path.GetDirectoryName(file.Path)!,name);
        var key=Entry.Identity(target);
        Guard.Check(key==file.Key || !Guard.Exists(target) && !layout.Items.ContainsKey(key),L("目标已有同名文件"));
        Guard.Check(Guard.ItemStamp(file,changed)==before,changed);
        if (file.Folder) Directory.Move(file.Path,target);
        else File.Move(file.Path,target);
        if (key!=file.Key)
        {
            if (layout.Items.Remove(file.Key,out var old)) layout.Items[key]=old;
            if (layout.KnownDesktop?.Remove(file.Key)==true) layout.KnownDesktop.Add(key);
            if (selection.Remove(file.Key)) selection.Add(key);
            if (prefs.Fixed.Remove(file.Key)) prefs.Fixed.Add(key);
            if (prefs.Aliases.Remove(file.Key,out var alias)) prefs.Aliases[key]=alias;
            if (prefs.Recent.Remove(file.Key,out var recent)) prefs.Recent[key]=recent;
        }
        if (layout.Items.TryGetValue(key,out var item) && item.Link!=null)
            layout.Items[key]=item with { Link=new ZoneLink(target,file.Folder,file.Time) };
        Save(); Schedule(true);
    }

    void OpenEntry(Entry e, Zone? z = null)
    {
        if (e.Shortcut is { } system) { system.Open(); return; }
        if (e.IsZoneLink && !(e.Folder ? Directory.Exists(e.Path) : File.Exists(e.Path)))
        {
            Flash(L("原件不可用，请检查原路径或右键移除此入口。"));
            return;
        }
        e.ArchiveItem?.Verify();
        if (e.Folder && z?.Portal == true)
        {
            if ((File.GetAttributes(e.Path) & FileAttributes.ReparsePoint) != 0) { Flash(L("请从资源管理器查看链接目录")); return; }
            if (!Guard.Under(e.Path, z.CurrentRoot)) { Flash(L("文件夹已变化，请刷新")); return; }
            z.CurrentSub = e.Path; ShowTab(z, z.Page, true); return;
        }
        Start(e.Path); prefs.Recent[e.Key] = DateTime.UtcNow.Ticks; Save();
    }
    void PickFav()
    {
        if (floating) Reveal();
        var d = new Sheet(this, L("挑选常用应用"), 655, 560);
        d.Top(Hint(L("选中的快捷方式显示在常用应用，其他快捷方式仍留在原分区。")));
        var list = Col(); d.List(list);
        Dictionary<string, CheckBox> checks = [];
        foreach (var e in desktop.Where(e => e.App || Group(e) == "fav").OrderBy(e => e.Label))
        {
            var c = new CheckBox { IsChecked = Group(e) == "fav", Content = Row(Icons.Get(e, 24), T("   " + e.Label), T("   " + L(e.Source), 12, Palette.Muted)), ToolTip = e.Path, Margin = Pad(4, 6), VerticalContentAlignment = VerticalAlignment.Center };
            checks[e.Key] = c; list.Children.Add(c);
        }
        if (checks.Count == 0) list.Children.Add(Hint(L("没有快捷方式。也可以直接将其他图标拖到常用应用。")));
        d.Actions.Children.Add(MainBtn(L("保存"), () =>
        {
            int order = 0; foreach (var (k, c) in checks) if (c.IsChecked == true) layout.Items[k] = new("fav", order++); else if (layout.Items.GetValueOrDefault(k)?.Group == "fav") layout.Items.Remove(k);
            Save(); ArrangeAfterEdit(); Draw(); d.Close();
        })); d.ShowDialog();
    }

    static async Task<object> Decode(Entry entry,int maxSide=1600)
    {
        entry.ArchiveItem?.Verify();
        var p = entry.Path;
        var attrs = File.GetAttributes(p);
        if (entry.Folder || ((uint)attrs & 0x440400) != 0) return L("文件夹或链接，仅显示路径。");
        using var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (entry.Ext == ".txt")
        {
            var b = new byte[Math.Min(f.Length, 65536)]; int n = await f.ReadAsync(b); return Encoding.UTF8.GetString(b, 0, n).TrimStart('\uFEFF');
        }
        if (f.Length > 64 * 1024 * 1024) return L("文件大于 64 MiB，仅显示属性。");
        Stream stream = f;
        if (entry.Ext == ".pdf")
        {
            using var ras = f.AsRandomAccessStream();
            var doc = await Windows.Data.Pdf.PdfDocument.LoadFromStreamAsync(ras);
            using var page = doc.GetPage(0);
            using var ms = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            var ratio = 1400 / Math.Max(page.Size.Width, page.Size.Height);
            await page.RenderToStreamAsync(ms, new Windows.Data.Pdf.PdfPageRenderOptions { DestinationWidth = (uint)(page.Size.Width * ratio), DestinationHeight = (uint)(page.Size.Height * ratio) });
            ms.Seek(0); var tmp = new MemoryStream(); await ms.AsStreamForRead().CopyToAsync(tmp); tmp.Position = 0; stream = tmp;
        }
        else if (entry.Ext is not (".png" or ".jpg" or ".jpeg")) return F("文件大小：{0:N0} 字节\n此格式仅显示属性。", f.Length);
        var info = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        int w = info.PixelWidth, h = info.PixelHeight;
        if ((long)w * h > 80000000) return L("图像过大，仅显示属性。");
        stream.Position = 0; var img = new BitmapImage(); img.BeginInit(); img.CacheOption = BitmapCacheOption.OnLoad;
        if (w > maxSide || h > maxSide) { if (w >= h) img.DecodePixelWidth = maxSide; else img.DecodePixelHeight = maxSide; }
        img.StreamSource = stream; img.EndInit(); img.Freeze(); return img;
    }
    void Preview(Entry e, Window? owner = null)
    {
        e.ArchiveItem?.Verify();
        if (floating) Reveal();
        var d = new Sheet(owner ?? this, e.Name, 800, 610);
        d.Top(Hint(e.Path + "\n" + e.Time.ToLocalTime().ToString("yyyy-MM-dd HH:mm")));
        var view = new ContentControl { Content = Hint(L("正在读取…")), HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
        d.Body.Children.Add(view);
        d.Actions.Children.Add(Btn(L("定位"), () => { e.ArchiveItem?.Verify(); Locate(e.Path); })); d.Actions.Children.Add(MainBtn(L("打开"), () => OpenEntry(e)));
        d.Loaded += async (_, _) =>
        {
            try
            {
                object result = await Task.Run(() => Decode(e)).WaitAsync(TimeSpan.FromSeconds(6));
                if (!d.IsVisible) return;
                view.Content = result is BitmapSource bmp ? new Image { Source = bmp, Stretch = Stretch.Uniform } : new TextBox { Text = (string)result, IsReadOnly = true, Padding = new(16), TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, BorderThickness = new(0) };
            }
            catch { view.Content = Hint(L("无法预览。可在资源管理器中检查该文件。")); }
        }; d.ShowDialog();
    }
    void Samples()
    {
        prefs.Target = Path.Combine(paths.Home, "..", "Archive"); prefs.Target = Path.GetFullPath(prefs.Target);
        foreach (var n in new[] { "年度回顾.pptx", "会议记录.docx", "预算表.xlsx", "湖畔.jpg", "主海报.png", "图标包.zip", "报价单.pdf", "项目清单.docx" }) File.WriteAllText(Path.Combine(paths.Desktop, n), "示例文件");
        prefs.Fixed.Add(Entry.Identity(Path.Combine(paths.Desktop, "项目清单.docx")));
        Directory.CreateDirectory(Path.Combine(prefs.Target, "文档")); File.WriteAllText(Path.Combine(prefs.Target, "文档", "报价单.pdf"), "旧版");
        foreach (var folder in new[] { "交付文件", "设计素材", "客户资料", "项目归档", "个人资料", "会议记录" }) Directory.CreateDirectory(Path.Combine(paths.Desktop, folder));
        using var lake = Application.GetResourceStream(new Uri("pack://application:,,,/lake.jpg")).Stream;
        using var jpg = File.Create(Path.Combine(paths.Desktop, "湖畔.jpg")); lake.CopyTo(jpg);
    }
#if DESKZONES_CHECKS
    void Capture(FrameworkElement view, string name)
    {
        var image = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        image.Render(view); var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(image));
        using var f = File.Create(Path.Combine(paths.Home, "..", name + ".png")); enc.Save(f);
    }
    async Task Smoke()
    {
        string log = Path.Combine(paths.Home, "..", "smoke.txt");
        void Pass(bool b, string text) { if (!b) throw new IOException(text); File.AppendAllText(log, "PASS " + text + Environment.NewLine); }
        await Task.Delay(950); Capture(content, "main");
        Pass(tray.Visible, "tray ready");
        void Visit(Action open, string name)
        {
            bool shown = false;
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                var window = Application.Current.Windows.OfType<Sheet>().LastOrDefault(x => x.IsVisible);
                if (window == null) return;
                shown = window.ActualWidth > 0 && window.ActualHeight > 0; window.Close();
            }));
            open(); Pass(shown, name);
        }
        Visit(Welcome, "first-run help"); Visit(PickFav, "app chooser");
        Visit(Search, "search sheet"); Visit(Settings, "preferences");
        Visit(Rules, "rule editor"); Visit(History, "archive history"); Visit(Restore, "layout history");
        var app = layout.Zones.First(z => z.Id == "apps"); Fold(app);
        Pass(!app.Closed && app.Y + app.Height <= layout.Zones.First(z => z.Id == "dirs").Y, "expand reflow"); Fold(app);
        Detach(); await Task.Delay(200);
        Pass(floats.Keys.ToHashSet().SetEquals(zones.Keys) && floats.Count >= 4 && floats.Values.All(f => f.IsVisible), "separate windows");
        Pass(!floats.ContainsKey("public"), "empty zones initially hidden");
        var pub = new Entry(Path.Combine(paths.Shared, "公共资料.txt"), "公共桌面", false, DateTime.UtcNow);
        desktop.Add(pub); ArrangeAfterEdit(); Draw(true); await Task.Delay(70);
        Pass(floats.TryGetValue("public", out var tempWindow) && tempWindow.IsVisible, "populated zone restored");
        desktop.Remove(pub); ArrangeAfterEdit(); Draw(true); await Task.Delay(70);
        Pass(!floats.ContainsKey("public") && !tempWindow!.IsVisible, "empty window released");
        Reveal(); await Task.Delay(150);
        Pass(IsVisible && floats.Count == 0, "return to panel");
        var list = Inbox(); ShowPlan(archive.Suggest(list, prefs), list, null);
        Pass(list.All(e => File.Exists(e.Path)), "cancel preview");
        var preview = await Task.Run(() => Decode(list.First(e => e.Ext == ".jpg")));
        Pass(preview is BitmapSource bmp && bmp.PixelWidth <= 1600, "image decoding");
        var bench = Enumerable.Range(0, 5000).Select(n => new Entry($"样本{n}.txt", "桌面", false, DateTime.UtcNow)).ToList();
        var times = new List<double>();
        for (int i = 0; i < 30; i++) { var watch = Stopwatch.StartNew(); var result = bench.Select(e => e.Rank("yb1", prefs)).Where(n => n >= 0).Order().ToArray(); times.Add(watch.Elapsed.TotalMilliseconds); PassFast(result.Length > 0); }
        File.AppendAllText(log, $"5000 entries, compute-only P95={times.Order().ElementAt(28):F2}ms");
        static void PassFast(bool b) { if (!b) throw new IOException("Missing matches"); }
    }
#endif
}

namespace DeskZones;

sealed partial class Desktop
{
    static string[] Filters => [L("全部"), L("应用"), L("文件"), L("文件夹"), L("最近打开"), L("已固定"), L("收件区"), L("近期归档")];
    static bool IsProgram(Entry e) => e.App || (!e.Folder && e.Ext is ".exe" or ".appref-ms");
    List<Entry> Candidates() => GroupItems().Concat(catalog.Values.SelectMany(x => x)).DistinctBy(x => x.Key).ToList();
    // Snapshot UI-owned state before dispatching a cancellable match and sort.
    static List<Entry> Find(IReadOnlyList<Entry> entries, string term, int mode, Prefs snapshot, HashSet<string> inbox, CancellationToken cancel, IReadOnlyDictionary<string,string>? zonesByPath = null)
    {
        List<(Entry Item, int Rank, long Recent)> rows = [];
        foreach (var e in entries)
        {
            cancel.ThrowIfCancellationRequested();
            long last = snapshot.Recent.GetValueOrDefault(e.Key);
            if (!(mode switch
            {
                1 => IsProgram(e),
                2 => !e.Folder && !IsProgram(e),
                3 => e.Folder,
                4 => last > 0,
                5 => snapshot.Fixed.Contains(e.Key),
                6 => inbox.Contains(e.Key),
                7 => e.ArchiveItem != null,
                _ => true
            })) continue;
            int rank = e.Rank(term, snapshot);
            if (rank < 0 && zonesByPath != null &&
                (e.Path.Contains(term,StringComparison.OrdinalIgnoreCase) || zonesByPath.GetValueOrDefault(e.Key,"").Contains(term,StringComparison.OrdinalIgnoreCase)))
                rank=4;
            if (rank >= 0) rows.Add((e, rank, last));
        }
        return rows.OrderBy(x => x.Rank).ThenByDescending(x => x.Recent).ThenByDescending(x => x.Item.Time)
            .ThenBy(x => x.Item.Name).Select(x => x.Item).ToList();
    }
    static string[] Kinds => [L("全部"), L("文档"), L("图片"), L("压缩包"), L("音视频"), L("其他")];
    static int KindOf(Entry e) => e.Ext switch
    {
        ".txt" or ".doc" or ".docx" or ".ppt" or ".pptx" or ".xls" or ".xlsx" or ".pdf" or ".md" or ".csv" or ".rtf" => 1,
        ".jpg" or ".jpeg" or ".png" or ".gif" or ".bmp" or ".webp" or ".heic" or ".svg" => 2,
        ".zip" or ".7z" or ".rar" or ".tar" or ".gz" => 3,
        ".mp3" or ".wav" or ".flac" or ".m4a" or ".mp4" or ".mov" or ".avi" or ".mkv" or ".webm" => 4,
        _ => 5
    };
    void Search() => FindWindow(false);
    void BrowseTypes() => FindWindow(true);
    static readonly ControlTemplate FileResultTemplate=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ListBoxItem">
            <Border Name="Row" Background="Transparent" BorderBrush="Transparent" BorderThickness="1" CornerRadius="7">
                <Grid>
                    <Border Name="Mark" Background="Transparent" HorizontalAlignment="Left" VerticalAlignment="Center" CornerRadius="2" Width="3" Height="25"/>
                    <ContentPresenter Margin="{TemplateBinding Padding}"/>
                </Grid>
            </Border>
            <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Row" Property="BorderBrush" Value="{DynamicResource ItemHover}"/></Trigger>
                <Trigger Property="IsSelected" Value="True">
                    <Setter TargetName="Mark" Property="Background" Value="{DynamicResource ItemAccent}"/>
                </Trigger>
                <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Row" Property="BorderBrush" Value="{DynamicResource ItemAccent}"/></Trigger>
            </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
    void FindWindow(bool classify, SearchRoot? initial = null)
    {
        if (floating) Reveal();
        var d = new Sheet(this, classify ? L("分类浏览") : L("搜索"), 1100, 758);
        using var lifetime = new CancellationTokenSource();
        var recentTask = classify ? Task.FromResult(new List<Entry>()) : Task.Run(() => archive.RecentFiles(lifetime.Token), lifetime.Token);
        bool ledgerFailed = false;
        var all = classify ? Inbox() : Candidates();
        var labels = new Dictionary<string,string>();
        if (!classify)
        {
            var names=layout.Zones.ToDictionary(z=>z.Id,z=>z.Caption);
            foreach (var e in GroupItems()) labels[e.Key]=names.GetValueOrDefault(Group(e),e.Source);
            foreach (var m in Mappings())
                foreach (var dir in new[]{m.Tab.Root,m.Tab.Folder}.Distinct(StringComparer.OrdinalIgnoreCase))
                    if (catalog.TryGetValue(dir,out var mapped))
                        foreach (var e in mapped)
                            labels[e.Key]=labels.GetValueOrDefault(e.Key,"")+" "+m.Zone.Caption+" "+m.Tab.Name;
        }
        var tabs = classify ? Kinds.Select((kind, i) => kind + "  " + (i == 0 ? all.Count : all.Count(e => KindOf(e) == i))).ToArray() : Filters;
        var inbox = Inbox().Select(e => e.Key).ToHashSet();
        var p = new Prefs { Fixed = new(prefs.Fixed), Recent = new(prefs.Recent), Aliases = new(prefs.Aliases) };
        var query = Box();
        var scope = Hint(classify ? L("按类型查看个人桌面收件区，文件仍在原处。分类数量不随关键词改变。") : L("快速搜索：桌面、映射根目录与各标签当前层、近 30 天归档"));
        var roots = Mappings().DistinctBy(r => r.Tab.Root, StringComparer.OrdinalIgnoreCase).ToArray();
        SearchRoot? deep = null;
        TreeResult? cached = null;
        Button chooseScope = null!;

        query.Height = 46; query.FontSize = 16;
        System.Windows.Automation.AutomationProperties.SetName(query, L("名称、拼音首字母或别名"));
        var placeholder = T(classify ? L("输入名称、拼音首字母或别名") : L("输入名称、拼音、别名、路径或分区名"), 14, Secondary);
        placeholder.Margin = new(42,0,46,0); placeholder.IsHitTestVisible = false;
        var field = new Grid(); field.Children.Add(query); field.Children.Add(placeholder);
        var magnifier=G("\uE721",17,Accent); magnifier.HorizontalAlignment=HorizontalAlignment.Left;
        magnifier.Margin=new(15,0,0,0);magnifier.IsHitTestVisible=false;field.Children.Add(magnifier);
        var clear = IconAction("\uE894", L("清空搜索"), () => { query.Clear(); query.Focus(); });
        clear.HorizontalAlignment = HorizontalAlignment.Right; clear.Margin = Pad(5, 0);
        field.Children.Add(clear); query.Padding = new Thickness(40, 6, 46, 6); d.Top(field);
        int filter = 0, limit = 60;
        var choices = new WrapPanel { Margin = new(0,2,0,12) }; d.Top(choices);
        var list = new ListBox { HorizontalContentAlignment = HorizontalAlignment.Stretch, BorderThickness = new(0), Background = Brushes.Transparent, Padding = new(4) };
        list.Resources["ItemHover"]=B(Palette.Muted);
        list.Resources["ItemAccent"]=B(Accent);
        if (!SystemParameters.HighContrast)
            list.ItemContainerStyle=new Style(typeof(ListBoxItem)) { Setters = { new Setter(Control.TemplateProperty,FileResultTemplate) } };
        var left = Card(list, Palette.Surface, 10);
        left.BorderBrush=B(Palette.Line);left.BorderThickness=new(1);
        var preview = new Grid();
        var detail = Card(preview, Palette.Surface, 10, 16); detail.Margin = new(12, 0, 0, 0);
        detail.BorderBrush=B(Palette.Line);detail.BorderThickness=new(1);
        var results = Columns((1, left), (1, detail));
        var emptyHint = Hint("");
        var empty = Col(T(L("没有匹配项"), 16, Ink, true), emptyHint,
            Btn(L("查看归档记录"), () => { d.Close(); History(); }),
            Btn(L("打开归档文件夹"), () => OpenFolder(prefs.Target)));
        if (classify) empty.Children.RemoveRange(2, 2);
        empty.VerticalAlignment = VerticalAlignment.Center; empty.HorizontalAlignment = HorizontalAlignment.Center;
        var contentGrid = new Grid(); contentGrid.Children.Add(results); contentGrid.Children.Add(empty);
        empty.Visibility = Visibility.Collapsed; d.Body.Children.Add(contentGrid);
        void ResizeSearch(object? sender, SizeChangedEventArgs args)
        {
            bool narrow = d.ActualWidth < 805;
            detail.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
            results.ColumnDefinitions[1].Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star); if (!narrow && d.IsLoaded && d.IsVisible) Inspect();
        }
        Entry? Current() => (list.SelectedItem as ListBoxItem)?.Tag as Entry;
        var more = Btn(L("显示更多"));
        List<Entry> review = [];
        var check = Btn(L("预览归档"), () =>
        {
            if (review.Count is < 1 or > 200) return;
            d.Close(); OpenPlan(review);
        }, "\uE7B8", Palette.Tint, Accent, 9);
        if (classify) d.Actions.Children.Add(check);
        var restore = Btn(L("恢复此文件…"), () =>
        {
            if (Current()?.ArchiveItem is not ArchivedFile item) return;
            d.Close(); OpenPlan([], item.Batch, item.OpId);
        }, "\uE7A7");
        restore.Visibility = Visibility.Collapsed;
        var locate = Btn(L("打开所在目录"), () => { if (Current() is Entry x) { x.ArchiveItem?.Verify(); Locate(x.Path); } });
        var jump = Btn(L("在分区中显示"), async () =>
        {
            if (Current() is not Entry file || HomeOf(file, deep) is not SearchRoot root) return;
            d.Close(); await ShowInZone(file, root);
        }, "", Palette.Tint, Accent);
        var peek = Btn(L("预览"), () => { if (Current() is Entry x) Preview(x, d); });
        var open = MainBtn(L("打开"), () => { if (Current() is Entry x) OpenEntry(x); });
        foreach (var a in new[] { more, restore, jump, locate, peek, open }) d.Actions.Children.Add(a);
        CancellationTokenSource? matching = null, rendering = null;
        using var decodeGate = new SemaphoreSlim(1);
        async void Inspect()
        {
            rendering?.Cancel(); rendering?.Dispose();
            var token = (rendering = new()).Token;
            preview.Children.Clear();
            var current = Current();
            open.IsEnabled = peek.IsEnabled = locate.IsEnabled = current != null;
            jump.Visibility = current != null && HomeOf(current, deep) != null ? Visibility.Visible : Visibility.Collapsed;
            jump.IsEnabled = list.IsEnabled;
            var record = current?.ArchiveItem;
            restore.Visibility = record != null ? Visibility.Visible : Visibility.Collapsed;
            restore.IsEnabled = record != null;
            if (current == null) return;
            if (record != null && !record.Matches(current.Path))
            {
                open.IsEnabled = peek.IsEnabled = locate.IsEnabled = restore.IsEnabled = false;
                preview.Children.Add(Col(T(L("原文件待核对"), 17, Palette.Warn, true), Hint(current.Path),
                    Hint(L("文件已变化、已移动或暂时无法访问。请核对记录，避免打开同名文件。")),
                    Btn(L("查看归档记录"), () => { d.Close(); HistoryFor(record.Batch.Id); })));
                d.Status.Text = L("文件已变化，请核对归档记录");
                return;
            }
            var target = new DockPanel(); preview.Children.Add(target);
            var media = new Grid { Height = Math.Clamp(detail.ActualHeight*.55,116,290),ClipToBounds=true };
            var icon = Icons.Get(current, 64); icon.Stretch = Stretch.Uniform;
            media.Children.Add(icon);
            var surface = Card(media, Palette.Base, 8);
            DockPanel.SetDock(surface, Dock.Top); target.Children.Add(surface);
            var title = T(current.Label, 18, Ink, true); title.TextWrapping = TextWrapping.Wrap; title.MaxHeight = 54;
            title.Margin = new(0, 13, 0, 6); title.ToolTip = current.Name;
            var mapping = current.Mapped ? HomeOf(current, deep) : null;
            var labelPath = mapping == null ? DisplayPath(current.Path) :
                mapping.Tab.Name + "  /  " + Path.GetRelativePath(mapping.Tab.Root, current.Path).Replace("\\", "  /  ");
            var path = Hint(record == null ? labelPath : L("当前位置   ") + labelPath); path.MaxHeight = 66; path.ToolTip = current.Path;
            var time = Hint(record == null ? L("修改时间   ") + current.Time.ToLocalTime().ToString("yyyy-MM-dd HH:mm") :
                F("原始位置   个人桌面\n归档时间   {0:yyyy-MM-dd HH:mm}", record.Batch.When));
            var copy = Btn(L("复制路径"), () => { Clipboard.SetText(current.Path); d.Status.Text = L("已复制完整路径"); Motion.Enter(d.Status,0); }, "\uE8C8", Palette.Tint, Accent, 10);
            copy.HorizontalAlignment = HorizontalAlignment.Left;
            target.Children.Add(new ScrollViewer { Content = Col(title, path, time, copy), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            if (d.ActualWidth < 805 || current.Folder || current.Ext is not (".jpg" or ".jpeg" or ".png" or ".pdf" or ".txt")) return;
            try
            {
                await Task.Delay(130, token);
                if (!d.IsVisible || detail.Visibility != Visibility.Visible) return;
                await decodeGate.WaitAsync(token);
                object obj;
                try { obj = await Task.Run(() => Decode(current), token).WaitAsync(TimeSpan.FromSeconds(6), token); }
                finally { if (d.IsVisible) decodeGate.Release(); }
                if (token.IsCancellationRequested || !d.IsVisible) return;
                if (obj is BitmapSource bmp)
                {
                    var image=new Image { Source=bmp,Stretch=Stretch.Uniform };
                    media.Children.Clear();media.Children.Add(image);
                    Motion.Enter(image,0,130);
                }
                else if (obj is string text && current.Ext == ".txt")
                {
                    media.Children.Clear(); var snippet = Hint(text[..Math.Min(420, text.Length)]); snippet.Margin = new(10); media.Children.Add(snippet);
                }
            }
            catch (OperationCanceledException) { }
            catch { if (!token.IsCancellationRequested) media.ToolTip = L("无法读取缩略图，仍可查看文件属性"); }
        }
        void SelectScope(SearchRoot? root)
        {
            deep = root; cached = null; filter = 0; limit = 60;
            scope.Text = root == null ? L("快速搜索：桌面、映射根目录与各标签当前层、近 30 天归档") : L("含子目录  /  ") + root.Zone.Caption + "  /  " + root.Tab.Name;
            scope.ToolTip = root?.Tab.Root;
            chooseScope.Content = root == null ? L("搜索子目录…") : L("切换范围…");
            System.Windows.Automation.AutomationProperties.SetName(chooseScope, (string)chooseScope.Content);
            Tabs(); Update(); query.Focus();
        }
        chooseScope = Btn(L("搜索子目录…"), () => Menu(chooseScope, roots.Select(r =>
            (r.Zone.Caption + "  /  " + r.Tab.Name + "     " + Path.GetFileName(Path.GetDirectoryName(r.Tab.Root)), (Action)(() => SelectScope(r))))
            .Prepend((L("快速搜索"), (Action)(() => SelectScope(null)))).ToArray()), "", Palette.Tint, Accent);
        chooseScope.Visibility = classify || roots.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        var scopeRow = Sides(scope, chooseScope); scopeRow.Margin = new(2, 1, 0, 3);
        DockPanel.SetDock(scopeRow, Dock.Top); d.Body.Children.Insert(1, scopeRow);
        void Tabs()
        {
            choices.Children.Clear();
            for (int i = 0; i < (deep == null ? tabs.Length : 4); i++)
            {
                int k = i;
                var b = Btn(tabs[i], () => { filter = k; limit = 60; Tabs(); Update(); query.Focus(); }, "", k == filter ? Palette.WindowsBlue : "00000000", k == filter ? Palette.OnBlue : Secondary, 11);
                choices.Children.Add(b);
            }
        }
        async void Update()
        {
            matching?.Cancel(); matching?.Dispose(); var token = (matching = new()).Token;
            var term = query.Text.Trim(); int selected = filter;
            placeholder.Visibility = query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            clear.Visibility = query.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            var old = Current()?.Key;
            jump.IsEnabled = check.IsEnabled = more.IsEnabled = restore.IsEnabled = locate.IsEnabled = peek.IsEnabled = open.IsEnabled = list.IsEnabled = false;
            try
            {
                List<Entry> archived = [];
                var root = deep;
                TreeResult? tree = null;
                if (root != null)
                {
                    if (cached == null)
                    {
                        d.Status.Text = L("正在读取子目录…");
                        await Task.Delay(180, token);
                        var snapshot = await Task.Run(() => ReadTree(root.Tab, token), token);
                        token.ThrowIfCancellationRequested();
                        if (snapshot.Error == "") cached = snapshot;
                        tree = snapshot;
                    }
                    else tree = cached;
                }
                else if (selected is 0 or 2 or 4 or 7)
                {
                    try { archived = await recentTask.WaitAsync(token); }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        ledgerFailed = true;
                        scope.Text = L("近期归档暂不可用，请检查归档记录。仍可搜索桌面和映射目录。");
                    }
                }
                token.ThrowIfCancellationRequested();
                int maxRows = limit;
                var stale = new HashSet<string>();
                var result = await Task.Run(() =>
                {
                    var candidates = tree?.Items ?? (archived.Count > 0 ? archived.Concat(all).DistinctBy(e => e.Key).ToList() : all);
                    if (classify && selected > 0) candidates = candidates.Where(e => KindOf(e) == selected).ToList();
                    var matches = Find(candidates, term, classify ? 0 : selected, p, inbox, token, classify ? null : labels);
                    foreach (var e in matches.Take(maxRows))
                    {
                        token.ThrowIfCancellationRequested();
                        if (e.ArchiveItem is ArchivedFile a && !a.Matches(e.Path)) stale.Add(e.Key);
                    }
                    return matches;
                }, token);
                if (token.IsCancellationRequested || !d.IsVisible) return;
                if (classify)
                {
                    review = result;
                    check.IsEnabled = result.Count is > 0 and <= 200;
                    check.Content = F("预览归档（{0}）", result.Count); check.Foreground = B(Accent);
                    check.ToolTip = result.Count > 200 ? L("每批最多 200 项，请缩小范围") : F("核对本次匹配的 {0} 项，不支持的类型会跳过", result.Count);
                }
                list.Items.Clear();
                int ix = 0;
                foreach (var e in result.Take(limit))
                {
                    var line = new DockPanel();
                    var image = Icons.Get(e, 32); image.Margin = new(0, 0, 12, 0); line.Children.Add(image);
                    var source = e.ArchiveItem != null ? L("归档  /  ") + Path.GetFileName(Path.GetDirectoryName(e.Path)) : e.Mapped ? e.Source : layout.Zones.FirstOrDefault(z => z.Id == Group(e))?.Caption ?? L(e.Source);
                    if (root != null)
                    {
                        var rel = Path.GetRelativePath(root.Tab.Root, Path.GetDirectoryName(e.Path)!);
                        source = root.Tab.Name + (rel == "." ? "" : "  /  " + rel);
                    }
                    var info = T($"{source}   /   {e.Time.ToLocalTime():MM-dd HH:mm}", 12, Secondary); info.Margin = new(0, 3, 0, 0);
                    var label = T(e.Label, 14, Ink, true);
                    if (e.ArchiveItem != null)
                    {
                        var tag = Card(T(stale.Contains(e.Key) ? L("待核对") : L("已归档"), 12, stale.Contains(e.Key) ? Palette.Warn : Palette.Good, true), Palette.Base, 6, 6);
                        tag.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(tag, Dock.Right); line.Children.Add(tag);
                    }
                    line.Children.Add(Col(label, info));
                    var item = new ListBoxItem { Tag = e, Content = line, ToolTip = e.Path, Padding = Pad(13, 8),Margin=new(1) };
                    System.Windows.Automation.AutomationProperties.SetName(item,e.Label);
                    if (stale.Contains(e.Key)) info.Foreground = B(Palette.Warn);
                    item.MouseDoubleClick += (_, _) => Try(() => OpenEntry(e));
                    if (old == e.Key) ix = list.Items.Count;
                    list.Items.Add(item);
                }
                emptyHint.Text = classify ? L("请选择其他类型或清空关键词。") : selected == 0 ? L("试试文件名或拼音首字母，或查看归档记录。") : L("换一个关键词或切换到「全部」再试。");
                if (tree != null)
                {
                    emptyHint.Text = tree.Error != "" ? tree.Error : L("在所选文件夹和子目录中没有匹配项。");
                    foreach (var b in empty.Children.OfType<Button>()) b.Visibility = Visibility.Collapsed;
                }
                else foreach (var b in empty.Children.OfType<Button>()) b.Visibility = Visibility.Visible;
                empty.Visibility = result.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
                results.Visibility = result.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                list.IsEnabled = true; more.IsEnabled = result.Count > limit;
                more.Visibility = result.Count > limit ? Visibility.Visible : Visibility.Collapsed;
                d.Status.Text = result.Count > limit ? F("显示 {0} / {1} 项", limit, result.Count) : F("{0} 项", result.Count);
                if (tree != null)
                {
                    if (tree.Error != "") d.Status.Text = L("无法搜索此目录");
                    if (tree.Skipped > 0) d.Status.Text += F(" · 跳过 {0} 个链接或不可访问项", tree.Skipped);
                    if (tree.Limited) d.Status.Text += L(" · 仅检查前 5 万项");
                }
                else if (ledgerFailed) d.Status.Text += L(" · 归档记录不可用");
                if (result.Count > 0) { list.SelectedIndex = ix; list.ScrollIntoView(list.SelectedItem); }
                else Inspect();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!token.IsCancellationRequested) d.Status.Text = L("搜索中断：") + ex.Message; }
        }
        more.Click += (_, _) => { limit += 60; Update(); };
        list.SelectionChanged += (_, _) => Inspect();
        d.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && (query.IsFocused || list.IsKeyboardFocusWithin) && open.IsEnabled && Current() is Entry a) { Try(() => OpenEntry(a)); e.Handled = true; }
            if (e.Key == Key.Space && list.IsKeyboardFocusWithin && peek.IsEnabled && Current() is Entry b) { Try(() => Preview(b, d)); e.Handled = true; }
            if (e.Key == Key.Down && query.IsFocused && list.SelectedItem is ListBoxItem first) { first.Focus(); e.Handled = true; }
        };
        d.Closed += (_, _) => { lifetime.Cancel(); matching?.Cancel(); rendering?.Cancel(); };
        query.TextChanged += (_, _) => { limit = 60; Update(); };
        d.SizeChanged += ResizeSearch;
        Tabs(); d.Loaded += (_, _) => { query.Focus(); if (initial != null) SelectScope(initial); else Update(); }; d.ShowDialog();
    }
}

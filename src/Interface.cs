namespace DeskZones;

sealed partial class Desktop
{
    FrameworkElement Grip()
    {
        var path = new System.Windows.Shapes.Path
        {
            Data = System.Windows.Media.Geometry.Parse("M 3,13 L 13,3 M 8,13 L 13,8"),
            Stroke = B(ZoneMuted),
            StrokeThickness = 1.4,
            Opacity = .75,
            IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        return new Border
        {
            Child = path,
            Width = 20,
            Height = 20,
            Background = Brushes.Transparent,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 1, -4),
            Cursor = Cursors.SizeNWSE,
            ToolTip = L("拖动调整分区大小")
        };
    }

    // Work in DIPs and fit one complete row at a time; don't scale old Y values into the previous group.
    void ArrangeColumns(bool native)
    {
        if (prefs.LockAll || layout.Zones.Any(z => z.Builtin && z.Locked)) return;
        var apps = layout.Zones.FirstOrDefault(z => z.Id == "apps");
        if (apps != null) apps.Closed = apps.UserFold ?? !EmptyFavourites;
        var gap = prefs.Compact ? 10d : Glass ? 18d : 15d;
        double margin = W < 920 ? 10 : 20, space = W - 2 * margin - gap;
        double wide = Math.Min(412, space * .53), narrow = Math.Min(392, space - wide);
        if (native || Glass) wide = narrow = Math.Min(native ? 388 : 406, space / 2);
        void Stack(string[] ids, double x, double w)
        {
            var groups = ids.Select(id => layout.Zones.FirstOrDefault(z => z.Id == id)).Where(v => v != null && ActiveZone(v)).Cast<Zone>().ToList();
            if (groups.Count == 0) return;
            double y = native ? 24 : 12;
            double avail = H - y - (native ? 18 : 10) - (groups.Count - 1) * gap;
            foreach (var item in groups)
            {
                item.Width = w;
                if (!item.Closed) item.Height = Math.Max(item.Height, GridSlot + 54);
            }
            int VisibleRows(Zone item)
            {
                var columns = PerRow(item);
                int rows = (DisplayItems(item).Count + columns - 1) / columns;
                return Math.Clamp(rows, 1, item.Id is "apps" or "inbox" ? 4 : 3);
            }
            var heights = groups.Select(z => z.Closed ? 42d : z.HasTabs ? (Lists(z) ? 300d : 58 + Slot(z) * 2) : Glass && !Lists(z) ? 58 + Slot(z) * VisibleRows(z) : z.Id switch
            {
                "inbox" => Slot(z) * Math.Clamp((int)Math.Ceiling(Members(z).Count / (double)PerRow(z)), 2, Lists(z) ? 8 : 3) + (w >= 325 ? 94 : 65),
                "dirs" => Slot(z) * (Lists(z) ? 5 : 3) + 65,
                "fav" => DisplayItems(z).Count == 0 ? 126 : Slot(z) * 2 + 65,
                _ => Slot(z) * 2 + 65
            }).ToArray();
            while (heights.Sum() > avail && heights.Max() > 115)
            {
                int j = Array.IndexOf(heights, heights.Max());
                heights[j] = Math.Max(114, heights[j] - Slot(groups[j]));
            }
            if (heights.Sum() > avail) gap = Math.Max(2, gap - (heights.Sum() - avail) / Math.Max(1, groups.Count - 1));
            for (int i = 0; i < groups.Count; i++)
            {
                var z = groups[i]; z.X = x; z.Y = y; z.Width = w;
                z.YieldHome = null; z.ClosedSpan = null;
                z.FullHeight = z.FoldLift = z.InPlaceGrowth = 0;
                if (!z.Closed) z.Height = heights[i];
                Clamp(z); y = Area(z).Bottom + gap;
            }
        }
        string placement = native ? layout.DesktopColumns : layout.PanelColumns;
        var left = placement == "right" ? W - margin - wide - narrow - gap : margin;
        var right = placement == "left" ? margin + wide + gap : W - margin - narrow;
        Stack(native ? ["fav", "apps", "tools", "public"] : ["fav", "apps", "dirs"], left, wide);
        Stack(native ? ["inbox", "dirs"] : ["inbox", "tools", "public"], right, narrow);
    }
    string Ink => Palette.Ink;
    string Secondary => Palette.Muted;
    string Accent => Palette.Accent;
    string Edge => Glass ? "3DFFFFFF" : ZoneSkin.Dark ? "56657D95" : "300E304A";
    Button IconAction(string code, string tip, Action action, string? title = null,string? color = null)
    {
        var b = Btn(title ?? "", action, code, "00000000", color ?? Secondary, title == null ? 7 : 9);
        b.ToolTip = tip; b.MinWidth = 32;
        System.Windows.Automation.AutomationProperties.SetName(b, tip); return b;
    }
    Button ZoneAction(string code,string tip,Action action,string? title=null) =>
        IconAction(code,tip,action,title,ZoneSkin.Muted);
    void TitleBar(DockPanel body)
    {
        var logo = WindowDesign.Mark(28); logo.Margin=new(18,0,10,0);
        var caption = T(demo ? L("DeskZones 演示") : L("DeskZones"), 16, Ink, true); caption.Margin = new(0, 0, 22, 0);
        var brand = Row(logo, caption);
        var search = Btn(L("搜索文件、路径或分区"), Search, "\uE721", Palette.Raised, Secondary, 12);
        var keycap = Card(T("Ctrl F", 11, Secondary), Palette.Chrome, 4, 3);
        keycap.Margin = new Thickness(26, 0, 0, 0);
        ((StackPanel)search.Content).Children.Add(keycap);
        var compact = Btn("", Search, "\uE721", Palette.Raised, Secondary, 9);
        compact.ToolTip = search.ToolTip = L("搜索名称、拼音或别名");
        System.Windows.Automation.AutomationProperties.SetName(compact, L("搜索"));
        var left = Row(brand, search, compact);
        Button Glyph(string icon, string tip, Action a, string name = "")
        {
            var b = Btn(name, a, icon, "00000000", Ink, name.Length > 0 ? 10 : 9);
            b.ToolTip = tip; System.Windows.Automation.AutomationProperties.SetName(b, tip); return b;
        }
        void CreateMenu(FrameworkElement target) => Menu(target, ZoneTypes());
        Button create = null!, add = null!, overflow = null!;
        create = Glyph("\uE710", L("新建分区  Ctrl+N"), () => CreateMenu(create), L("新建分区"));
        add = Glyph("\uE710", L("新建分区  Ctrl+N"), () => CreateMenu(add));
        var journalButton = Glyph("\uE70F", L("待办与速记"), ShowJournal,L("随手记"));
        var history = Glyph("\uE81C", L("归档记录与恢复"), History, L("归档记录"));
        var appearance = Glyph("\uE790", L("主题与背景"), Appearance, L("外观"));
        var locks = Glyph(prefs.LockAll ? "\uE72E" : "\uE785", LockText, ToggleLocks);
        if (prefs.LockAll) { locks.BorderThickness=new(1);locks.BorderBrush=B(Accent); }
        overflow = Glyph("\uE712", L("更多操作"), () => Menu(overflow,
            (journalButton.IsVisible ? "" : L("待办与速记"), ShowJournal), (L("快速记事"),QuickNote), (L("记录库"),()=>MemoLibrary()),
            (appearance.IsVisible ? "" : L("主题与背景"), Appearance), (locks.IsVisible ? "" : LockText,ToggleLocks),
            (L("布局管理"), Restore), (history.IsVisible ? "" : L("归档记录"), History), (L("分类浏览"), BrowseTypes),
            (Palette.Night ? L("切换至浅色") : L("切换至深色"), FlipTheme), (L("使用方式"), Welcome), (L("刷新"), () => Schedule(true))));
        var settings = Glyph("\uE713", L("设置与恢复"), Settings);
        var primary = MainBtn(L("嵌入桌面"), Embed, "\uE7F4"); primary.ToolTip = L("将分区嵌入 Windows 桌面，保留原壁纸");
        primary.Margin = new Thickness(10, 0, 14, 0);
        var divider = new Border { Width = 1, Height = 24, Background = B(Palette.Line), Margin = new Thickness(0, 0, 8, 0) };
        var min = Glyph("\uE921", L("最小化"), () => WindowState = WindowState.Minimized);
        var max = Glyph("\uE922", L("最大化 / 还原"), Maximize);
        var close = Glyph("\uE8BB", L("关闭至托盘"), Close);
        var actions = Row(create, add, journalButton, history, appearance, locks, overflow, settings, primary, divider, min, max, close);
        var bar = Sides(left, actions);
        bar.Background = B(Palette.Chrome); bar.Height = 52; actions.Margin = new(0, 0, 10, 0);
        // Budget by measured label widths, not language-specific breakpoints.
        double Needed(FrameworkElement el)
        {
            el.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            return Math.Ceiling(el.DesiredSize.Width);
        }
        var required = new FrameworkElement[] { brand,compact,add,overflow,settings,primary,divider,min,max,close };
        var freeAfterEssentials = required.Sum(Needed) + 32;
        var createExtra = Needed(create) - Needed(add);
        var searchExtra = Needed(search) - Needed(compact);
        var optional = new[] { journalButton,locks,history,appearance }.Select(b => (Button:b,Width:Needed(b))).ToArray();
        void Adapt()
        {
            double remaining = bar.ActualWidth - freeAfterEssentials;
            void Expand(FrameworkElement full, FrameworkElement shortForm, double extra)
            {
                bool fits = remaining >= extra;
                full.Visibility = fits ? Visibility.Visible : Visibility.Collapsed;
                shortForm.Visibility = fits ? Visibility.Collapsed : Visibility.Visible;
                if (fits) remaining -= extra;
            }
            Expand(create,add,createExtra);
            Expand(search,compact,searchExtra);
            foreach (var (b,width) in optional)
            {
                bool fits = remaining >= width;
                b.Visibility = fits ? Visibility.Visible : Visibility.Collapsed;
                if (fits) remaining -= width;
            }
        }
        bar.SizeChanged += (_, _) => Adapt();
        bar.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) Maximize(); else if (e.LeftButton == MouseButtonState.Pressed) DragMove(); };
        DockPanel.SetDock(bar, Dock.Top); body.Children.Insert(0, bar);
    }
    DockPanel ZoneHead(Zone z, Border border, int total)
    {
        var right = Row();
        if (floating) right.Children.Add(ZoneAction("\uE73F", L("收回至面板  Esc"), Reveal));
        if (z.Id == "inbox")
        {
            if (z.Width >= (z.Closed ? 380 : 364) && !floating) right.Children.Add(ZoneAction("\uE8FD", L("分类浏览"), BrowseTypes));
            var b = ZoneAction("\uE7B8", L("预览归档"), () => { if (floating) Reveal(); OpenPlan(Inbox()); }, z.Width >= (z.Closed ? 350 : 330) && !floating ? L("预览归档") : null);
            b.MinHeight = 29;
            right.Children.Add(b);
        }
        if (z.Id == "apps" && HasFavorites && EmptyFavourites) right.Children.Add(ZoneAction("\uE734", L("挑选常用应用"), PickFav, z.Width >= 350 && !floating ? L("挑选常用") : null));
        if (z.Id == "fav") right.Children.Add(ZoneAction("\uE710", L("挑选常用应用"), PickFav));

        Button more = null!;
        void Options() => ZoneMenu(z, more);
        more = ZoneAction("\uE712", L("分区菜单"), Options);
        if (!floating) right.Children.Add(more);
        right.Children.Add(ZoneAction(z.Closed ? "\uE70D" : "\uE70E", z.Closed ? L("展开分区") : L("折叠分区"), () => Fold(z)));
        var heading = TitleText(z.Id == "apps" && EmptyFavourites && z.Name == "更多应用" ? L("应用") : z.Caption,ZoneSkin.Ink); heading.Margin = new(9, 0, 7, 0);
        var icon = G(Locked(z) ? "\uE72E" : z.Portal ? "\uE71B" : z.Id switch
        {
            "fav" => "\uE734",
            "inbox" => "\uE896",
            "dirs" => "\uE8B7",
            "tools" => "\uE90F",
            "public" => "\uE716",
            _ => "\uECA5"
        }, 16, ZoneSkin.Accent);
        icon.Margin = new(10, 0, 0, 0);
        var count = T(total.ToString(), 12, ZoneSkin.Muted, true);
        System.Windows.Documents.Typography.SetNumeralAlignment(count, FontNumeralAlignment.Tabular);
        count.MinWidth = 18; count.TextAlignment = TextAlignment.Center;
        var counter = Card(count, "00000000", 5); counter.Padding = Pad(3, 1); counter.VerticalAlignment = VerticalAlignment.Center; counter.MinHeight = 20;
        var text = new DockPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        DockPanel.SetDock(icon, Dock.Left); text.Children.Add(icon);
        if (z.Width >= 300) { DockPanel.SetDock(counter, Dock.Right); text.Children.Add(counter); }
        text.Children.Add(heading);
        var head = new DockPanel { Height = z.Closed ? 40 : 48, Background = Brushes.Transparent, Margin = Pad(6, 0) };
        DockPanel.SetDock(right, Dock.Right); head.Children.Add(right); head.Children.Add(text);
        head.MouseRightButtonUp += (_, e) => { ZoneMenu(z, head); e.Handled = true; };
        return head;
    }

    // File labels are drawn once, without an effect, mask or per-label backing.
    static TextBlock IconCaption(TextBlock label,Brush? ink=null)
    {
        if (ink!=null) label.Foreground=ink;
        label.FontFamily=SystemFonts.IconFontFamily;
        label.SnapsToDevicePixels=label.UseLayoutRounding=true;
        TextOptions.SetTextFormattingMode(label,TextFormattingMode.Display);
        TextOptions.SetTextHintingMode(label,TextHintingMode.Fixed);
        if (!SystemParameters.HighContrast) TextOptions.SetTextRenderingMode(label,TextRenderingMode.Grayscale);
        return label;
    }

    FrameworkElement ItemFace(Entry e, Zone z,Brush ink)
    {
        FrameworkElement Picture(int size)
        {
            var icon=e.Shortcut?.Picture(size,ZoneText) ?? Icons.Get(e,size);
            if (!e.IsZoneLink) return icon;
            var image=new Grid { Width=size,Height=size };
            image.Children.Add(icon);
            var mark=G("\uE71B",size>=32 ? 10 : 9,ZoneSkin.OnPrimary);
            mark.HorizontalAlignment=HorizontalAlignment.Center;
            var badge=Card(mark,ZoneSkin.Primary,4);
            badge.Width=badge.Height=size>=32 ? 15 : 12;
            badge.HorizontalAlignment=HorizontalAlignment.Left;
            badge.VerticalAlignment=VerticalAlignment.Bottom;
            badge.Margin=new(-1,0,0,-1);
            image.Children.Add(badge);
            return image;
        }
        if (z.Display=="icons")
        {
            var tile=Card(Picture(Math.Min(IconSize,40)),"00000000",8);
            tile.Width=tile.Height=MiniSlot-6; tile.HorizontalAlignment=HorizontalAlignment.Center; tile.VerticalAlignment=VerticalAlignment.Center;
            return tile;
        }
        bool list = Lists(z);
        bool dir = Pairs(z);
        var name=new FileCaption(e,list || dir ? LabelSize+1 : LabelSize,ink,
            centered:!list && !dir,view:drawn.GetValueOrDefault(z.Id));
        if (list || dir)
        {
            var row = new DockPanel { Margin = Pad(9, 0), VerticalAlignment = VerticalAlignment.Center };
            var img = Picture(Math.Min(prefs.Compact ? 26 : 32, IconSize * 3 / 5));
            row.Children.Add(img); name.Margin = new Thickness(10, 0, 4, 0);
            if (e.Shortcut == null && list && z.Width > 318 && !prefs.Fixed.Contains(e.Key))
            {
                string date = e.Time.ToLocalTime().Date == DateTime.Today ? "HH:mm" : "MM-dd";
                var t = T(e.Time.ToLocalTime().ToString(date), 12, ZoneMuted); t.Width = 49; t.TextAlignment = TextAlignment.Right;
                t.Foreground=ink;
                DockPanel.SetDock(t, Dock.Right); row.Children.Add(t);
            }
            row.Children.Add(name);
            return row;
        }
        name.Margin=new(3,4,3,0);
        var stack=Col(Picture(IconSize),name);
        stack.VerticalAlignment=VerticalAlignment.Center;
        return stack;
    }

    // Find the first distinguishing characters even if the differing portion is in the middle.
    static Dictionary<string, int> Differences(List<Entry> files)
    {
        Dictionary<string, int> result = [];
        foreach (var group in files.Where(e => e.Label.Length >= 7).GroupBy(e => e.Label[..4], StringComparer.OrdinalIgnoreCase))
        {
            if (group.Count() < 2) continue;
            var first = group.First().Label;
            int common = first.Length;
            foreach (var item in group.Skip(1))
            {
                common = Math.Min(common, item.Label.Length);
                int i = 0;
                while (i < common && first[i] == item.Label[i]) i++;
                common = i;
            }
            if (common >= 4) foreach (var item in group) result[item.Key] = common;
        }
        return result;
    }

}

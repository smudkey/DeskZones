namespace DeskZones;

sealed partial class Desktop
{
    // Keep the row measured so icons, drag targets and neighbouring zones stay put.
    static void RevealHeaderOnHover(FrameworkElement zone,FrameworkElement bar,FrameworkElement? divider=null)
    {
        bool inside=false,drag=false,keyboard=false;
        void Update()
        {
            double opacity=inside || drag || keyboard || zone.IsMouseCaptureWithin ? 1 : 0;
            bar.Opacity=opacity;
            if (divider!=null) divider.Opacity=opacity;
        }
        zone.Loaded+=(_,_)=>{ inside=zone.IsMouseOver;Update(); };
        zone.MouseEnter+=(_,_)=>{ inside=true;Update(); };
        zone.MouseLeave+=(_,_)=>{ inside=false;Update(); };
        zone.IsMouseCaptureWithinChanged+=(_,_)=>Update();
        bar.IsKeyboardFocusWithinChanged+=(_,_)=>{
            keyboard=bar.IsKeyboardFocusWithin && Mouse.LeftButton!=MouseButtonState.Pressed;
            Update();
        };
        bar.PreviewKeyDown+=(_,_)=>{ keyboard=true;Update(); };
        bar.PreviewMouseDown+=(_,_)=>{ keyboard=false;Update(); };
        if (zone is FrostPlate plate) plate.DragHover=over=>{ drag=over;Update(); };
        Update();
    }

    static void ShowAddOnHover(Border border, Button add)
    {
        void Update() => add.Visibility = border.IsMouseOver || border.IsKeyboardFocusWithin
            ? Visibility.Visible : Visibility.Hidden;
        border.MouseEnter += (_, _) => add.Visibility = Visibility.Visible;
        border.MouseLeave += (_, _) => Update();
        border.IsKeyboardFocusWithinChanged += (_, _) => Update();
        Update();
    }

    bool TransparentZones => prefs.TransparentZones && !SystemParameters.HighContrast;
    bool Glass => (prefs.GlassZones || prefs.TransparentZones) && !SystemParameters.HighContrast;
    string ZoneText => Glass ? "FFFFFF" : ZoneSkin.Ink;
    string ZoneMuted => Glass ? "E4EBF3" : ZoneSkin.Muted;
    static Border UnderlineTab(Button button,TextBlock caption,string color="")
    {
        var face=(FrameworkElement)button.Content;
        var line=new Border { Width=24,Height=2,CornerRadius=new(1),
            Background=color.Length==0 ? caption.Foreground : B(color),
            VerticalAlignment=VerticalAlignment.Bottom, HorizontalAlignment=HorizontalAlignment.Center,
            IsHitTestVisible=false };
        var grid=new Grid();
        button.Content=grid;
        grid.Children.Add(face);
        grid.Children.Add(line);
        void Align()
        {
            if (!caption.IsLoaded || !grid.IsAncestorOf(caption)) return;
            if (color.Length==0) line.Background=caption.Foreground;
            double x=caption.TranslatePoint(new Point(caption.ActualWidth/2,0),grid).X;
            double limit=Math.Max(0,(grid.ActualWidth-line.Width)/2);
            line.RenderTransform=new TranslateTransform(Math.Clamp(x-grid.ActualWidth/2,-limit,limit),0);
        }
        grid.Loaded+=(_,_)=>Align();
        grid.SizeChanged+=(_,_)=>Align();
        return line;
    }
    static (string Key, string Name)[] Finishes =>
        [("", L("跟随分区配色")), ("snow", L("石墨")), ("ink", L("远洋")), ("jade", L("青松")), ("iris", L("烟紫")), ("sand", L("栗棕")), ("ember", L("酒红"))];

    static string Finish(Skin skin, int strength, string key = "")
    {
        var tone = (key.Length == 0 ? skin.Id : key) switch
        {
            "ink" => "0E233E", "jade" => "123F39", "grove" => "092824", "iris" => "392D56",
            "orbit" => "211B40", "sand" => "53301E", "ember" => "401D2B",
            "sakura" => "652B47", "onyx" => "211E19", _ => "141B25"
        };
        return ((int)Math.Round(Math.Clamp(strength, 0, 94) * 2.55)).ToString("X2") + tone;
    }
    // A fully zero alpha pixel in a layered HWND passes mouse input through to Explorer.
    // Keep one alpha step so blank space still accepts drops and context clicks.
    string ZonePaper(Zone z) => TransparentZones || (Glass && prefs.GlassStrength==0) ? "01000000" :
        Glass ? Finish(ZoneSkin, prefs.GlassStrength, z.Finish) : ZoneSkin.Panel;
    FrameworkElement GlassHead(Zone z, Border border, int total)
    {
        int pad = z.Closed && !Locked(z) ? 11 : 4;
        var head = new Grid { Height = z.Closed ? 40 : 38, Background = Brushes.Transparent };
        var label = z.Id == "apps" && EmptyFavourites && z.Name == "更多应用" ? L("应用") : z.Caption;
        var title = TitleText(label,TitleContrast.Ink);
        title.TextAlignment = TextAlignment.Center;
        title.Margin = Pad(z.Width >= 300 ? 88 : 67, 0);
        head.Children.Add(title);
        var start = Row(); var end = Row();
        start.HorizontalAlignment = HorizontalAlignment.Left; end.HorizontalAlignment = HorizontalAlignment.Right;
        start.Margin = end.Margin = Pad(pad, 0);
        head.Children.Add(start); head.Children.Add(end);
        Button ActionIcon(string code, string tooltip, Action action)
        {
            var button = Tool(code, tooltip, action);
            button.Width = 26; button.MinHeight = 28; button.Height = 30; button.Margin = new(0);
            button.Padding = new Thickness(3);
            return button;
        }
        if (floating) start.Children.Add(ActionIcon("\uE73F", L("收回至面板"), Reveal));
        else if (z.Id == "inbox")
        {
            start.Children.Add(ActionIcon("\uE7B8", L("预览归档"), () => OpenPlan(Inbox())));
            if (z.Width >= 310) start.Children.Add(ActionIcon("\uE8FD", L("分类浏览"), BrowseTypes));
        }
        else if (z.Id == "fav" || (z.Id == "apps" && HasFavorites && EmptyFavourites))
            start.Children.Add(ActionIcon("\uE734", L("挑选常用应用"), PickFav));
        if (start.Children.Count < 2 && z.Width >= 265)
            start.Children.Add(ActionIcon("\uE710", L("添加文件夹标签"), () => ChooseTabs(z)));
        var count = T(total.ToString(), 12, "E8EEF6", true); count.Margin = Pad(7, 0);
        System.Windows.Documents.Typography.SetNumeralAlignment(count, FontNumeralAlignment.Tabular);
        if (z.Width >= 330 || start.Children.Count == 0) start.Children.Add(count);
        if (Locked(z) && z.Width >= 296) end.Children.Add(G("\uE72E", 13, "E8EEF6"));
        Button more = null!;
        more = ActionIcon("\uE712", L("分区菜单"), () => ZoneMenu(z, more));
        if (!floating) end.Children.Add(more);
        end.Children.Add(ActionIcon(z.Closed ? "\uE70D" : "\uE70E", z.Closed ? L("展开分区") : L("折叠分区"), () => Fold(z)));
        void ShowControls()
        {
            bool active = border.IsMouseOver || border.IsKeyboardFocusWithin;
            start.Opacity = active ? 1 : 0;
            end.Opacity = active ? 1 : z.Closed ? .9 : Locked(z) ? .76 : .48;
        }
        border.MouseEnter += (_, _) => ShowControls(); border.MouseLeave += (_, _) => ShowControls();
        border.IsKeyboardFocusWithinChanged += (_, _) => ShowControls();
        ShowControls();
        head.MouseRightButtonUp += (_, e) =>
        {
            ZoneMenu(z, head);
            e.Handled = true;
        };
        return head;
    }
}

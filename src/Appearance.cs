namespace DeskZones;

sealed partial class Desktop
{
    static readonly (string Key, string Label)[] Backgrounds =
        [("lake", "湖光"), ("forest", "雾林"), ("silk", "流光"), ("dune", "落日沙丘"), ("night", "星夜"), ("lilac", "暮紫")];
    internal static BitmapSource ReadPhoto(string file, int maxWidth)
    {
        using var stream = File.OpenRead(file);
        Guard.Check(stream.Length <= 64 * 1024 * 1024, L("图片超过 64 MB，请先缩小图片。"));
        var decode = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        var frame = decode.Frames[0];
        Guard.Check((long)frame.PixelWidth * frame.PixelHeight <= 100_000_000, L("图片尺寸过大，请先缩小图片。"));
        using var input = File.OpenRead(file);
        var img = new BitmapImage();
        img.BeginInit(); img.CacheOption = BitmapCacheOption.OnLoad;
        img.StreamSource = input;
        double scale = Math.Min((double)maxWidth / frame.PixelWidth, 4096d / frame.PixelHeight);
        if (scale < 1) img.DecodePixelWidth = Math.Max(1, (int)(frame.PixelWidth * scale));
        img.EndInit(); img.Freeze(); return img;
    }
    BitmapSource Wallpaper(string key, int width)
    {
        if (PhotoKeys.Contains(key)) return ReadPhoto(PhotoPath(key), width);
        if (!Backgrounds.Any(x => x.Key == key)) key = "lake";
        var image = new BitmapImage();
        image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri("pack://application:,,,/" + key + ".jpg");
        if (width > 0) image.DecodePixelWidth = key is "night" or "lilac" ? Math.Min(width, 1152) : width;
        image.EndInit(); image.Freeze(); return image;
    }
    void LoadBackground()
    {
        try { SetBackground(Wallpaper(prefs.Wallpaper, 1920)); }
        catch (Exception) when (prefs.Wallpaper != "lake") { prefs.Wallpaper = "lake"; SetBackground(Wallpaper("lake", 1920)); }
    }
    void SetBackground(BitmapSource source)
    {
        if (panelFrost?.Source!=source) panelFrost = new FrostImage(source);
        var brush = new ImageBrush(source) { Stretch = Stretch.UniformToFill };
        brush.Freeze(); content.Background = brush;
    }
    static void WritePhoto(BitmapSource image, string destination)
    {
        var temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var encoder = new JpegBitmapEncoder { QualityLevel = 95 };
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write)) encoder.Save(stream);
            File.Move(temp, destination, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SystemParametersInfoW(uint action, uint param, string file, uint flags);
    void ApplyWindowsPhoto(BitmapSource source)
    {
        Guard.Check(!demo && !shot, L("演示环境不更改 Windows 壁纸。"));
        var file = Path.Combine(paths.Home, "desktop-wallpaper.jpg");
        WritePhoto(source, file);
        if (!SystemParametersInfoW(20, 0, file, 3)) throw new IOException(L("Windows 未能设置壁纸，请检查个性化设置。"));
    }
    Border PreviewScene(Skin skin, FrostImage? image, bool glass, int strength, int icon, int font, int titleSize, FontFamily titleFont, int idle,
        bool fill, bool blur, bool system, bool transparent,bool softWhite,Color? customInk)
    {
        var canvas = new Grid { Background = (fill && !transparent) || image==null ? B(skin.Base) :
            new ImageBrush(image.Source) { Stretch = Stretch.UniformToFill }, Height = 162, ClipToBounds=true };
        var stack = Col();
        stack.Width = glass ? 197 : 157; stack.HorizontalAlignment = HorizontalAlignment.Right;
        stack.VerticalAlignment = VerticalAlignment.Center; stack.Margin = new(0, 5, 12, 0);
        FrostPlate Section(string glyph, string title, params string[] labels)
        {
            if (glass)
            {
                var heading = T(title,titleSize,TitleContrast.Ink,true); heading.TextAlignment = TextAlignment.Center;
                heading.FontFamily=titleFont;
                var ink=labels.Length==0 ? null : new SolidColorBrush(Colors.White);
                var cap=Card(heading,"00000000",6);
                cap.Height=fill ? 36 : Math.Max(24,titleSize+7);
                var group = Col(cap);
                if (labels.Length > 0)
                {
                    var mini = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = fill ? new(8,24,8,0) : Pad(5, 4) };
                    foreach (var e in desktop.Where(e => !e.Folder).Take(3))
                    {
                        var label=new FileCaption(e,font,ink!,centered:true) { Margin=new(3,5,3,0) };
                        mini.Children.Add(Col(Icons.Get(e, fill ? icon : (int)(icon * .78)),label));
                    }
                    group.Children.Add(mini);
                }
                var surface = new FrostPlate { Child = group, CaptionInk=ink, SoftWhite=softWhite, Background = B(Finish(skin, strength)), CornerRadius = new(11), Margin = new(0,0,0,5) };
                if (blur && image!=null) surface.Backdrop = r => image.Slice(new Rect(canvas.RenderSize),new Rect(surface.TranslatePoint(new Point(),canvas),r.Size));
                if (!fill) canvas.SizeChanged += (_,_) => { surface.InvalidateVisual();surface.RefreshContrast?.Invoke(); };
                surface.Background = surface.Background.Clone();
                surface.Background.Opacity = idle / 100d;
                ImageBrush? Behind()=>image?.Slice(new Rect(canvas.RenderSize),
                    new Rect(surface.TranslatePoint(new Point(),canvas),surface.RenderSize),1,false);
                TitleContrast.Bind(surface,cap,transparent,Behind,customInk);
                return surface;
            }
            var classicInk=customInk.HasValue ? new SolidColorBrush(customInk.Value) : B(skin.Ink);
            var caption=T("  "+title,titleSize,skin.Ink,true);caption.FontFamily=titleFont;
            caption.Foreground=classicInk;
            var header = Row(G(glyph, 15, skin.Accent),caption);
            var body = Col(Sides(header, G(labels.Length > 0 ? "\uE70E" : "\uE70D", 12, skin.Muted)));
            foreach (var name in labels)
            {
                var label=new FileCaption(name,Path.GetExtension(name),font,classicInk,false) { Margin=new(6,0,0,0) };
                var item = new DockPanel();
                item.Children.Add(G("\uE8A5",14,skin.Accent));
                item.Children.Add(label);
                item.Margin = new(0, 3, 0, 0); body.Children.Add(item);
            }
            var part = new FrostPlate { Child=body, Classic=true, Background=B(skin.Panel), CornerRadius=new(10), Padding=new(5) };
            if (!system && image!=null) part.Backdrop = r => image.Slice(new Rect(canvas.RenderSize),new Rect(part.TranslatePoint(new Point(),canvas),r.Size),.12);
            part.Background = part.Background.Clone(); part.Background.Opacity = idle / 100d; part.Margin = new(0, 0, 0, 5);
            return part;
        }
        var inbox=Section("\uE896", L("收件区"), L("项目计划.docx"), L("会议笔记.txt"), L("费用预算.xlsx"));
        if (fill)
        {
            inbox.Margin=new(0);inbox.Height=162;
            if (transparent)
            {
                inbox.Background=Brushes.Transparent;
                canvas.Children.Add(inbox);
                return Card(canvas,skin.Base,0);
            }
            inbox.Backdrop=r=>image?.FillZone(r,glass,blur);
            if (!glass) inbox.Padding=new(12);
            return inbox;
        }
        stack.Children.Add(Section("\uE734", L("常用应用")));
        stack.Children.Add(inbox);
        stack.Children.Add(Section("\uE8B7", L("桌面文件夹")));
        canvas.Children.Add(stack);
        return Card(canvas, skin.Base, 0);
    }
    void ZoneAppearance(SettingsHost hub)
    {
        var d = hub.Window;
        var pending=hub.PendingZone;
        hub.PendingZone=null;
        var initial=pending?.Values ?? prefs;
        var chosen=Palette.Resolve(initial.ZoneTheme,initial.DarkZones);
        bool glass = initial.GlassZones, frosted = initial.Frosted;
        bool follow = initial.FollowDesktopWallpaper;
        bool span = initial.SpanZoneImage;
        bool transparent = initial.TransparentZones;
        bool softWhite=initial.SoftWhiteText;
        var panelButton = Btn(L("逐区填充"));
        var spanButton = Btn(L("全景延展"));
        var systemButton = Btn(L("系统壁纸"));
        var clearButton = Btn(L("透明背景"));
        var zoneSource=new AppearanceSegments(true,panelButton,spanButton,systemButton,clearButton);
        var adaptive=Btn(L("自动明暗"));
        var white=Btn(L("柔白增强"));
        var editor=new ZoneColorEditor(d,initial.ZoneTextColor);
        var custom=Btn(L("自定义"));
        var contrastMode=new AppearanceSegments(true,adaptive,white,custom);
        var autoOnly=Btn(L("自动明暗"));
        var customOnly=Btn(L("自定义"));
        var simpleMode=new AppearanceSegments(true,autoOnly,customOnly);
        white.ToolTip=L("统一调整底色，文字保持柔白。");
        adaptive.ToolTip=L("文件名、标题、待办与日历共用一种文字颜色。");
        var systemSample = desktopFrost;
        FrostImage? sample = null; BitmapSource? sampleSource = null;
        var opacity = new Slider { Minimum = 0, Maximum = 94, Value = initial.GlassStrength, TickFrequency = 1, IsSnapToTickEnabled = true, Margin = Pad(10, 0) };
        opacity.ToolTip=L("0% 保留图片或模糊效果。文字对比度按整个分区调整。");
        System.Windows.Automation.AutomationProperties.SetName(opacity, L("分区底色浓度"));
        var strengthLabel = T("", 13, Ink, true);
        strengthLabel.TextAlignment=TextAlignment.Right;
        var frostButton = Btn(L("毛玻璃"));
        frostButton.ToolTip = L("模糊所选背景。系统关闭透明效果时，分区改用透色。");
        var glassButton = Btn(L("透色分区"));
        var classicButton = Btn(L("经典面板"));
        var styleSelect=new AppearanceSegments(true,frostButton,glassButton,classicButton) {Margin=new(0,0,0,6)};
        var adjust = Columns((-88, T(L("底色浓度"), 14, Secondary)), (1, opacity), (-43, strengthLabel));
        var material = Col(styleSelect,adjust);
        Slider Setting(string title, int min, int max, int value, int step = 1)
        {
            var slider = new Slider { Minimum = min, Maximum = max, Value = value, TickFrequency = step, IsSnapToTickEnabled = true, Margin = Pad(10, 0) };
            System.Windows.Automation.AutomationProperties.SetName(slider, title);
            return slider;
        }
        var idle = Setting(L("移出后底色"), 70, 100, initial.IdleOpacity);
        var icons = Setting(L("网格图标"), 28, 52, pending==null ? IconSize : initial.IconSize, 2);
        var labels = Setting(L("文件名字号"), 12, 16, pending==null ? LabelSize : initial.LabelSize);
        var titleSize=Setting(L("标题字号"),MinTitleSize,MaxTitleSize,pending==null ? TitleSize : initial.TitleSize);
        var hoverLabel=L("仅悬停时显示标题栏");
        var hoverHeaders=Switch(hoverLabel,initial.HoverHeaders);
        var hoverRow=Sides(T(hoverLabel,14,Secondary),hoverHeaders);
        hoverRow.Margin=Pad(0,3);
        bool english=DeskZones.Language.Current=="en";
        var faces=TitleFaces.Value.Select(f=>(f.Key,Name:english ? f.Key : f.LocalName))
            .OrderBy(f=>f.Name,StringComparer.CurrentCultureIgnoreCase)
            .Prepend((Key:"",Name:L("系统默认"))).ToArray();
        int FaceIndex(string key)=>Math.Max(0,Array.FindIndex(faces,f=>string.Equals(f.Key,key,StringComparison.OrdinalIgnoreCase)));
        int initialFace=FaceIndex(prefs.TitleFont);
        var fontPicker=new ComboBox { ItemsSource=faces.Select(f=>f.Name).ToArray(),SelectedIndex=FaceIndex(initial.TitleFont),
            Height=32,MinWidth=0,MaxDropDownHeight=280,VerticalContentAlignment=VerticalAlignment.Center,IsTextSearchEnabled=true };
        System.Windows.Automation.AutomationProperties.SetName(fontPicker,L("标题字体"));
        string FaceKey()=>faces[Math.Max(0,fontPicker.SelectedIndex)].Key;
        var faceRow=Columns((-88,T(L("标题字体"),14,Secondary)),(1,fontPicker));faceRow.Margin=Pad(0,3);
        var compact = Btn(L("切换排列密度")); bool tight = initial.Compact;
        var background = initial.Wallpaper;
        var edits = pending?.Images ?? new Dictionary<string,BitmapSource?>();
        var thumbs = Backgrounds.ToDictionary(x => x.Key, x => Wallpaper(x.Key, 540));
        foreach (var key in PhotoKeys.Where(k=>File.Exists(PhotoPath(k))))
        {
            try { thumbs[key] = ReadPhoto(PhotoPath(key), 540); }
            catch { /* Missing or corrupt personal image: allow replacing it. */ }
        }
        var savedKeys = PhotoKeys.Where(thumbs.ContainsKey).ToHashSet();
        foreach(var (key,image) in edits)
            if (image==null) thumbs.Remove(key); else thumbs[key]=image;
        if (!thumbs.ContainsKey(background)) background = "lake";
        var themes = new System.Windows.Controls.Primitives.UniformGrid { Rows = 2 };
        var photos = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        var localPhotos = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        var preview = new Grid();
        var name = T("", 13, Accent, true);
        var note = Hint("");
        note.Margin = new(0,3,0,0);
        var windows = new CheckBox { IsChecked=pending?.Windows==true, Content = T(L("同时设为 Windows 桌面壁纸"), 14, Ink), IsEnabled = !demo && !shot, Margin = Pad(0, 8), VerticalContentAlignment = VerticalAlignment.Center };
        windows.ToolTip = demo ? L("演示环境不会更改系统壁纸。") : L("勾选后将把当前图片设为系统静态壁纸。");
        var checks = new List<(Border Rim, TextBlock Check, Func<bool> Selected)>();
        var samples = new List<(Skin Palette, Border Strip, TextBlock Check)>();
        var apply = MainBtn(L("应用分区外观"),hub.ExecuteApply);
        var undo = Btn(L("撤销更改"),()=>hub.Refresh());
        var live=Btn(L("桌面预览"),null,"\uE7F4",Palette.Tint,Accent,10);
        var upload = Btn(L("选择本地图片"), null, "\uE8B7", Palette.Tint, Accent, 9);
        var count = T("",13,Secondary,true);
        count.Margin=Pad(6,0);
        var slots = new Dictionary<string,(Border Thumb,TextBlock Label,Button Tile,Button More)>();
        var contrastSlot=new Grid { IsEnabled=!SystemParameters.HighContrast };
        contrastSlot.Children.Add(contrastMode);contrastSlot.Children.Add(simpleMode);
        System.Windows.Automation.AutomationProperties.SetName(contrastSlot,L("文字颜色"));
        var contrastRow=english ? contrastSlot : Columns((-64,T(L("文字颜色"),14,Ink,true)),(1,contrastSlot));
        contrastRow.Margin=new(0,9,0,3);
        var idleRow=new Border();
        idleRow.Child=SettingRow(L("移出后底色"),idle,"%");
        material.Children.Add(idleRow);
        var reset = Btn(L("恢复默认"), () => { chosen = Palette.Choices[0]; background = "lake"; follow=span=transparent=softWhite=false; editor.Set(""); glass = frosted = true; opacity.Value = 68; idle.Value = 88; icons.Value = 40; labels.Value = 13; titleSize.Value=DefaultTitleSize; fontPicker.SelectedIndex=0; hoverHeaders.IsChecked=false; tight = false; windows.IsChecked = false; Update(); });
        hub.Dirty = () => editor.Value!=TitleContrast.Normalize(prefs.ZoneTextColor) || softWhite!=prefs.SoftWhiteText || transparent!=prefs.TransparentZones || follow!=prefs.FollowDesktopWallpaper || span!=prefs.SpanZoneImage || chosen != ZoneSkin || glass != prefs.GlassZones || frosted != prefs.Frosted ||
            tight != prefs.Compact || opacity.Value != prefs.GlassStrength || idle.Value != prefs.IdleOpacity ||
            icons.Value != IconSize || labels.Value != LabelSize || titleSize.Value!=TitleSize || fontPicker.SelectedIndex!=initialFace || windows.IsChecked == true ||
            hoverHeaders.IsChecked!=prefs.HoverHeaders || background != prefs.Wallpaper || edits.Count!=0;
        d.Actions.Children.Add(reset);d.Actions.Children.Add(undo);d.Actions.Children.Add(apply);
        void Update()
        {
            zoneSource.Select(transparent ? 3 : follow ? 2 : span ? 1 : 0);
            styleSelect.Select(transparent ? -1 : !glass ? 2 : frosted ? 0 : 1);
            bool canUnify=glass && !transparent && !SystemParameters.HighContrast;
            bool manual=editor.Value!="";
            contrastMode.Select(manual ? 2 : softWhite ? 1 : 0);
            simpleMode.Select(manual ? 1 : 0);
            contrastMode.Visibility=canUnify ? Visibility.Visible : Visibility.Collapsed;
            simpleMode.Visibility=canUnify ? Visibility.Collapsed : Visibility.Visible;
            adjust.Visibility=transparent || !glass ? Visibility.Collapsed : Visibility.Visible;
            idleRow.Visibility=transparent ? Visibility.Collapsed : Visibility.Visible;
            material.IsEnabled=!transparent;
            windows.IsEnabled=!transparent && !demo && !shot;
            note.Text = follow ? L("桌面分区跟随系统壁纸。选图可切回图片背景。") :
                span ? L("各分区按位置显示同一张大图的不同部分。") : L("图片居中铺满每个分区，不更改系统壁纸。");
            if (!follow && glass && opacity.Value>=85) note.Text=L("底色较浓，调低浓度可看清图片。");
            if (canUnify && softWhite && windows.IsChecked!=true) note.Text=L("统一调整底色，文字保持柔白。");
            if (transparent) note.Text=L("透明时不改变系统壁纸。选图可恢复分区背景。");
            if (manual) note.Text=L("文字颜色")+"  #"+editor.Value;
            if (windows.IsChecked==true) note.Text=L("应用后也会更改 Windows 壁纸");
            if (SystemParameters.HighContrast) note.Text=L("系统高对比度模式下不显示分区图片。");
            strengthLabel.Text = $"{opacity.Value:0}%";
            foreach (var (skin, strip, mark) in samples)
            {
                strip.Background=B(glass ? Finish(skin,100) : skin.Primary);
                mark.Foreground=B(glass ? "FFFFFF" : skin.OnPrimary);
            }
            compact.Content = tight ? L("紧凑间距") : L("标准间距"); compact.Foreground = B(Ink);
            if (sampleSource != thumbs[background]) { sampleSource = thumbs[background]; sample = new FrostImage(sampleSource); }
            bool systemPreview = follow && windows.IsChecked!=true;
            var shown = systemPreview ? systemSample :
                transparent && (Embedded || floating) ? systemSample ?? sample : sample;
            bool useFrost = glass && !transparent && frosted && TransparencyEnabled();
            preview.Children.Clear(); preview.Children.Add(PreviewScene(chosen, shown, (glass || transparent) && !SystemParameters.HighContrast,
                (int)opacity.Value, (int)icons.Value, (int)labels.Value, (int)titleSize.Value, ResolveTitleFont(FaceKey()), (int)idle.Value, transparent || (!follow && !span),
                useFrost, follow, transparent && !SystemParameters.HighContrast,canUnify && softWhite,TitleContrast.Custom(editor.Value)));
            name.Text = L(chosen.Name) + "   /   " + (transparent ? L("透明背景") : systemPreview ? L("系统壁纸") : PhotoKeys.Contains(background) ? PhotoLabel(background) : L(Backgrounds.First(x => x.Key == background).Label));
            int used = PhotoKeys.Count(thumbs.ContainsKey);
            count.Text = $"{used} / {PhotoKeys.Length}";
            upload.IsEnabled = used < PhotoKeys.Length;
            foreach (var (key,slot) in slots)
            {
                bool full = thumbs.TryGetValue(key,out var thumb);
                if (slot.Thumb.Tag!=thumb)
                {
                    slot.Thumb.Tag=thumb;
                    slot.Thumb.Background=full ? new ImageBrush(thumb){ Stretch=Stretch.UniformToFill } : B(Palette.Raised);
                }
                slot.Thumb.Child!.Visibility=full ? Visibility.Collapsed : Visibility.Visible;
                slot.More.Visibility=full ? Visibility.Visible : Visibility.Collapsed;
                slot.Label.Text=full ? PhotoLabel(key) : L("添加图片");
                slot.Tile.ToolTip=full ? L("点击预览，再次点击可替换或删除图片") : L("选择本地图片");
                System.Windows.Automation.AutomationProperties.SetName(slot.Tile,full ? PhotoLabel(key) : L("添加图片"));
            }
            foreach (var (rim, check, selected) in checks)
            {
                bool on = selected();
                rim.BorderBrush = on ? B(Accent) : Brushes.Transparent;
                check.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            }
            live.IsEnabled=!editor.Invalid;
            apply.IsEnabled = !editor.Invalid && hub.Dirty?.Invoke() == true;
            undo.Visibility=apply.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
            d.Status.Foreground = B(apply.IsEnabled ? Palette.Accent : Palette.Muted);
            d.Status.Text = windows.IsChecked == true ? L("应用后也会更改 Windows 壁纸") :
                apply.IsEnabled ? L("有未应用的更改") : L("当前外观");
        }
        bool fetching=false;
        async void PreviewSystem()
        {
            if (fetching || systemSample!=null || shot) return;
            fetching=true;
            try
            {
                var screen = DisplayTarget.Choose(DisplayTarget.Screens(),prefs.Monitor);
                var bounds = Forms.Screen.AllScreens.First(s=>s.DeviceName==screen.Device).Bounds;
                var image = await Task.Run(()=>WallpaperProvider.Load(bounds));
                if (!d.IsVisible || !preview.IsLoaded || image==null) return;
                systemSample = new FrostImage(image.Value.Item1,image.Value.Item2);
                if (follow || transparent) Update();
            }
            catch { /* Windows may use a solid colour or unsupported wallpaper layout. */ }
            finally { fetching=false; }
        }
        void Automatic(bool useWhite)
        {
            softWhite=useWhite;
            if (editor.Value!="" || editor.Invalid) editor.Set(""); else Update();
        }
        adaptive.Click+=(_,_)=>Automatic(false);
        autoOnly.Click+=(_,_)=>Automatic(false);
        white.Click+=(_,_)=>Automatic(true);
        panelButton.Click += (_,_)=>{ transparent=follow=span=false; Update(); };
        spanButton.Click += (_,_)=>{ transparent=follow=false; span=true; Update(); };
        systemButton.Click += (_,_)=>{ transparent=false; follow=true; Update(); PreviewSystem(); };
        clearButton.Click += (_,_)=>{
            transparent=true; follow=false; windows.IsChecked=false;
            Update();
            if (Embedded || floating) PreviewSystem();
        };
        void ChooseImage(string key) { background=key; follow=transparent=false; }
        frostButton.Click += (_, _) => { glass = frosted = true; Update(); };
        glassButton.Click += (_, _) => { glass = true; frosted = false; Update(); };
        classicButton.Click += (_, _) => { glass = false; Update(); };
        opacity.ValueChanged += (_, _) => Update();
        fontPicker.SelectionChanged+=(_,_)=>{ if(fontPicker.SelectedIndex>=0) Update(); };
        hoverHeaders.Checked+=(_,_)=>Update();hoverHeaders.Unchecked+=(_,_)=>Update();
        windows.Checked += (_, _) => Update(); windows.Unchecked += (_, _) => Update();
        Button Tile(string label, FrameworkElement inside, Func<bool> selected, Action choose, string bg, string fg, TextBlock? caption=null,Skin? swatch=null)
        {
            var check = G("\uE73E", 13, fg);
            FrameworkElement row;
            if (swatch!=null && inside is Border strip)
            {
                strip.Child=check;
                check.HorizontalAlignment=HorizontalAlignment.Center;
                samples.Add((swatch,strip,check));
                var title=T(label,english ? 12 : 13,fg,true);
                title.TextAlignment=TextAlignment.Center;
                row=title;row.Margin=Pad(1,4);
            }
            else
            {
                row=Sides(caption ?? T(label,13,fg,true),check);
                row.Margin=new(6,4,caption==null ? 5 : 31,4);
            }
            var contents = Card(Col(inside, row), bg, 9); contents.Margin = new(1);
            var rim = Card(contents, "00000000", 12); rim.BorderThickness = new(2);
            checks.Add((rim, check, selected));
            var btn = Btn(label, () => { choose(); if (!d.Busy) Update(); }, "", "00000000", Ink, 0);
            btn.HorizontalAlignment = HorizontalAlignment.Stretch;
            btn.Padding = new Thickness(0); btn.Margin = new Thickness(1);
            btn.ToolTip=label;
            btn.Content = rim;
            btn.SizeChanged += (_, _) => rim.Width = Math.Max(1, btn.ActualWidth - 2);
            return btn;
        }
        foreach (var skin in Palette.Choices)
        {
            var strip = new Border { Height = 20, CornerRadius = new(8, 8, 0, 0) };
            themes.Children.Add(Tile(L(skin.Name), strip, () => chosen == skin, () => chosen = skin, skin.Panel, skin.Ink,swatch:skin));
        }
        foreach (var (key, title) in Backgrounds)
        {
            var image = new Border { Height = 48, CornerRadius = new(7, 7, 0, 0), Background = new ImageBrush(thumbs[key]) { Stretch = Stretch.UniformToFill } };
            photos.Children.Add(Tile(L(title), image, () => !transparent && !follow && key == background, () => ChooseImage(key), Palette.Surface, Ink));
        }
        async void Import(string? key=null)
        {
            if (d.Busy) return;
            string[] targets = key!=null ? [key] : PhotoKeys.Where(k=>!thumbs.ContainsKey(k)).ToArray();
            if (targets.Length==0 || PickPanelPhotos(d,key==null) is not {Length:>0} files) return;
            if (files.Length>targets.Length)
            {
                d.Status.Foreground=B(Palette.Warn);
                d.Status.Text=F("最多保存 3 张图片，还可添加 {0} 张。",targets.Length);
                return;
            }
            d.Busy = true; d.Body.IsEnabled = d.Actions.IsEnabled = false; d.Status.Text = L("正在读取图片…");
            try
            {
                var images = await Task.Run(()=>files.Select(file=>ReadPhoto(file,3840)).ToArray());
                if (!d.IsVisible) return;
                for(int i=0;i<images.Length;i++) edits[targets[i]]=thumbs[targets[i]]=images[i];
                ChooseImage(targets[0]); Update();
            }
            catch { d.Status.Text = L("图片无法读取，请选择 64 MB 以内的有效图片。"); }
            finally { d.Busy = false; d.Body.IsEnabled = d.Actions.IsEnabled = true; }
        }
        upload.Click += (_,_)=>Import();
        void RemovePhoto(string key)
        {
            thumbs.Remove(key);
            if (savedKeys.Contains(key)) edits[key]=null;
            else edits.Remove(key);
            if (key==background) background=PhotoKeys.FirstOrDefault(thumbs.ContainsKey) ?? "lake";
            Update();
        }
        foreach (string key in PhotoKeys)
        {
            var add=G("\uE710",17,Accent); add.HorizontalAlignment=HorizontalAlignment.Center;
            var image=new Border { Height=48, CornerRadius=new(7,7,0,0), Background=B(Palette.Raised), Child=add };
            var caption=T("",13,Ink,true);
            void Manage()=>Menu(slots[key].Tile,(L("替换图片…"),()=>Import(key)),(L("删除图片"),()=>RemovePhoto(key)));
            void Choose()
            {
                if (!thumbs.ContainsKey(key)) { Import(key); return; }
                if (background==key && !follow && !transparent) { Manage(); return; }
                ChooseImage(key);
            }
            var button=Tile(PhotoLabel(key),image,()=>!transparent && !follow && background==key,Choose,Palette.Surface,Ink,caption);
            button.MouseRightButtonUp+=(_,e)=>{ if (thumbs.ContainsKey(key)) { e.Handled=true; Manage(); } };
            var more=Tool("\uE712",L("管理图片"),Manage);
            more.Padding=new(0);
            more.Width=25; more.MinHeight=more.Height=21; more.Margin=new(0,0,6,6);
            more.HorizontalAlignment=HorizontalAlignment.Right; more.VerticalAlignment=VerticalAlignment.Bottom;
            ((StackPanel)more.Content).Children.OfType<TextBlock>().First().Foreground=B(Accent);
            slots.Add(key,(image,caption,button,more));
            var slotGrid=new Grid();
            slotGrid.Children.Add(button);slotGrid.Children.Add(more);
            localPhotos.Children.Add(slotGrid);
        }
        name.Foreground=B(Secondary);name.Margin=new(0,3,0,0);
        var previewTitle=Sides(Col(T(L("分区预览"),17,Ink,true),name),live);
        previewTitle.Margin=new(0,0,0,8);
        Grid SettingRow(string caption, Slider slider, string unit)
        {
            var value = T("", 13, Ink, true);
            value.TextAlignment=TextAlignment.Right;
            void Read() => value.Text = $"{slider.Value:0}" + unit;
            Read(); slider.ValueChanged += (_, _) => { Read(); Update(); };
            var row = Columns((-88, T(caption, 14, Secondary)), (1, slider), (-43, value));
            row.Margin = Pad(0, 1); return row;
        }
        compact.Click += (_, _) => { tight = !tight; Update(); };
        TextBlock Section(string title,int top=12)
        {
            var label=T(L(title),15,Ink,true);label.Margin=new(3,top,0,7);
            return label;
        }
        var previewColumn=Card(Col(previewTitle,preview,
            Section("背景方式",10),zoneSource,Section("分区材质",8),material,
            contrastRow,note),Palette.Surface,15,15);
        previewColumn.BorderBrush=B(Palette.Line);previewColumn.BorderThickness=new(1);
        previewColumn.VerticalAlignment=VerticalAlignment.Top;
        var localHeading=Sides(Section("我的图片",0),Row(count,upload));
        localHeading.Margin=new(0,8,0,2);
        var gallery=Col(Section("分区配色",12),themes,Section("背景图片",10),photos,localHeading,localPhotos,windows);
        var titleBody=Col(Section("分区标题",0),faceRow,SettingRow(L("标题字号"),titleSize,""),hoverRow);
        var iconsBody=Col(Section("文件与图标",0),SettingRow(L("网格图标"),icons,""),
            SettingRow(L("文件名字号"),labels,""),Sides(T(L("排列密度"),14,Secondary),compact));
        editor.Margin=new(4,8,4,0);
        titleBody.Margin=new(4,15,4,0);
        iconsBody.Margin=new(4,15,4,0);
        var typography=Col(editor,titleBody,iconsBody);
        var colorTab=Btn(L("配色与背景"),null,"\uE790",pad:6);
        var typeTab=Btn(L("文字与图标"),null,"\uE8D2",pad:6);
        var tabs=new AppearanceSegments(false,colorTab,typeTab);
        colorTab.Click+=(_,_)=>Select(false);
        typeTab.Click+=(_,_)=>Select(true);
        var left=Col(tabs,gallery,typography);
        left.VerticalAlignment=VerticalAlignment.Top;
        void Select(bool text)
        {
            hub.TypographyPage=text;
            gallery.Visibility=text ? Visibility.Collapsed : Visibility.Visible;
            typography.Visibility=text ? Visibility.Visible : Visibility.Collapsed;
            tabs.Select(text ? 1 : 0);
        }
        editor.Changed=()=>{
            if (editor.Value!="") softWhite=false;
            Update();
        };
        void Customize()
        {
            Select(true);
            editor.Activate();
            editor.BringIntoView();
        }
        custom.Click+=(_,_)=>Customize();
        customOnly.Click+=(_,_)=>Customize();
        Select(hub.TypographyPage);
        var canvas = new Grid();
        canvas.ColumnDefinitions.Add(new ColumnDefinition());
        canvas.ColumnDefinitions.Add(new ColumnDefinition());
        canvas.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
        canvas.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
        canvas.Children.Add(left);canvas.Children.Add(previewColumn);
        void Adapt()
        {
            bool narrow=canvas.ActualWidth<(english ? 650 : 568);
            canvas.ColumnDefinitions[0].Width=new GridLength(1,GridUnitType.Star);
            canvas.ColumnDefinitions[1].Width=new GridLength(narrow?0:.88,GridUnitType.Star);
            left.Margin=narrow?new(0,14,0,0):new(0,0,18,0);
            Grid.SetRow(left,narrow?1:0);
            Grid.SetColumn(previewColumn,narrow?0:1);
        }
        canvas.SizeChanged+=(_,_)=>Adapt();
        hub.List(canvas);
        void Stage(Prefs target)
        {
            target.ZoneTheme=chosen.Id;target.DarkZones=chosen.Dark;
            target.FollowDesktopWallpaper=follow;target.SpanZoneImage=span;target.Wallpaper=background;
            target.SoftWhiteText=softWhite;target.ZoneTextColor=editor.Value;
            target.TransparentZones=transparent;target.Compact=tight;target.IdleOpacity=(int)idle.Value;
            target.IconSize=(int)icons.Value;target.LabelSize=(int)labels.Value;
            target.TitleSize=(int)titleSize.Value;target.HoverHeaders=hoverHeaders.IsChecked==true;
            if (fontPicker.SelectedIndex!=initialFace) target.TitleFont=FaceKey();
            target.Frosted=frosted;target.GlassZones=glass;target.GlassStrength=(int)opacity.Value;
        }
        hub.Stash=()=>{
            var values=new Prefs {TitleFont=prefs.TitleFont};
            Stage(values);
            hub.PendingZone=new ZoneDraft(values,edits,windows.IsChecked==true);
        };
        async Task<BitmapSource> Picture(bool system)
        {
            if (!system && background==prefs.Wallpaper && !edits.ContainsKey(background) && panelFrost!=null)
                return panelFrost.Source;
            if (edits.GetValueOrDefault(background) is { } pending) return pending;
            var key=background;
            return await Task.Run(()=>Wallpaper(key,PhotoKeys.Contains(key)?3840:0));
        }
        live.Click+=async (_,_)=>{
            if(d.Busy || exiting) return;
            d.Busy=true;d.Body.IsEnabled=d.Actions.IsEnabled=false;
            PreviewChoice result;
            try
            {
                var draft=JsonSerializer.Deserialize<Prefs>(JsonSerializer.Serialize(prefs))!;
                Stage(draft);
                var image=await Picture(false);
                if (exiting || !d.IsVisible || hub.Page!="theme") return;
                result=PreviewDesktop(d,draft,image,windows.IsChecked==true,hub.Dirty?.Invoke()==true);
            }
            catch(Exception e)
            {
                d.Status.Text=L("未完成：")+e.Message;d.Status.ToolTip=d.Status.Text;return;
            }
            finally { d.Busy=false;d.Body.IsEnabled=d.Actions.IsEnabled=true; }
            if (exiting || !d.IsVisible) return;
            if (result==PreviewChoice.Apply) hub.ExecuteApply();
            else if (result==PreviewChoice.Discard) hub.Refresh();
            else live.Focus();
        };
        hub.Apply = async () =>
        {
            if (writeBlocked) { hub.Saved(); return false; }
            try
            {
                bool system = !transparent && windows.IsChecked == true;
                using var files=new PhotoEdits();
                var source=await Picture(system);
                if (edits.Count!=0) await Task.Run(()=>
                {
                    foreach(var (key,image) in edits) files.Apply(PhotoPath(key),image);
                });
                if (system) ApplyWindowsPhoto(source);
                bool switched = prefs.TransparentZones != transparent || prefs.GlassZones != glass || IconSize != icons.Value || LabelSize != labels.Value || prefs.Compact != tight;
                Stage(prefs);
                SetBackground(source);
                if (switched) ArrangeAfterEdit();
                RefreshWallpaper(); Draw(); SaveNow();
                files.Saved = !writeBlocked;
                if (writeBlocked) hub.Saved();
                return !writeBlocked;
            }
            catch (Exception e)
            {
                d.Status.Text = L("未完成：") + e.Message; d.Status.ToolTip = d.Status.Text;
                return false;
            }
        };
        Update();
        if (follow || transparent && (Embedded || floating)) preview.Loaded += (_,_)=>PreviewSystem();
    }
}

namespace DeskZones;

sealed partial class Desktop
{
    async Task AppearanceChecks()
    {
        var root=Path.GetDirectoryName(paths.Home)!;
        var log=Path.Combine(root,"appearance.txt");
        void Check(bool success,string label)
        {
            File.AppendAllText(log,(success?"PASS ":"FAIL ")+label+Environment.NewLine);
            if (!success) throw new IOException(label);
        }
        async Task Wait(Func<bool> done,string label)
        {
            for(int i=0;i<120 && !done();i++) await Task.Delay(50);
            Check(done(),label);
        }
        static string Name(DependencyObject o)=>System.Windows.Automation.AutomationProperties.GetName(o);
        static Button ButtonIn(Sheet w,string title)=>Descendants<Button>(w).FirstOrDefault(b=>Name(b)==title && b.IsVisible) ?? throw new IOException("Missing visible button: "+title);
        static void Click(Sheet w,string title)=>ButtonIn(w,title).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task<Sheet> Open()
        {
            _=Dispatcher.BeginInvoke(Appearance);
            await Wait(()=>currentSettings?.Window.IsVisible==true,"appearance settings available");
            await Task.Delay(220);
            return currentSettings!.Window;
        }
        async Task Apply(Sheet w)
        {
            Click(w,"应用分区外观");
            await Wait(()=>!w.Busy && !ButtonIn(w,"应用分区外观").IsEnabled,"appearance applied");
            await Task.Delay(220);
        }
        async Task Preview(Sheet w,string command,string? picture=null)
        {
            var before=JsonSerializer.Serialize(layout);
            var saved=store.Load<Prefs>("prefs")!;
            var wallpaper=prefs.Wallpaper;
            var current=Palette.Current;
            var mode=Embedded;
            var previous=shell;
            var original=zones["inbox"];
            _=Dispatcher.BeginInvoke(()=>Click(w,"桌面预览"));
            PreviewBar? Bar()=>Application.Current.Windows.OfType<PreviewBar>().FirstOrDefault(b=>b.IsVisible);
            await Wait(()=>Bar()!=null,"desktop preview toolbar is visible");
            var bar=Bar()!;
            try
            {
                await Task.Delay(300);
                var sample=bar.Sample;
                var inbox=sample.layout.Zones.Single(z=>z.Id=="inbox");
                Check(sample.Embedded && sample.shell!=previous && sample.shell!.Valid && sample.shell.At(inbox.Id,Area(inbox)) &&
                    sample.Members(inbox).Select(e=>e.Key).Order().SequenceEqual(Inbox().Select(e=>e.Key).Order()) &&
                    !sample.zones["inbox"].AllowDrop && (sample.prefs.Wallpaper!=wallpaper || sample.prefs.HoverHeaders!=prefs.HoverHeaders ||
                    sample.prefs.ZoneTextColor!=prefs.ZoneTextColor),
                    "preview uses native read-only zones and actual entries");
                Check(Palette.Current==current && sample.prefs.Theme==current.Id,
                    "live zone preview never replaces the application palette");
                Check(sample.zones.Values.OfType<FrostPlate>().All(t=>t.SoftWhite==sample.prefs.SoftWhiteText),
                    "preview uses draft contrast");
                if (TitleContrast.Custom(sample.prefs.ZoneTextColor) is Color chosen)
                    Check(sample.zones.Values.Cast<FrostPlate>().All(t=>t.CaptionInk?.Color==chosen) &&
                        store.Load<Prefs>("prefs")!.ZoneTextColor==saved.ZoneTextColor,"native preview uses unsaved custom ink");
                if (sample.prefs.HoverHeaders)
                {
                    foreach (var host in sample.zones.Values)
                        host.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseLeaveEvent});
                    Check(sample.zones.Values.All(host=>((DockPanel)host.Child).Children[0].Opacity==1),
                        "desktop preview keeps all headers visible after pointer leaves");
                    Capture(sample.zones["inbox"],"pinned-native-title");
                }
                Check(sample.settingsCommits==0 && !sample.iconsActive && prefs.Wallpaper==wallpaper &&
                    store.Load<Prefs>("prefs")!.Wallpaper==saved.Wallpaper && JsonSerializer.Serialize(layout)==before,
                    "preview leaves ownership, settings and layout unchanged");
                if (picture!=null)
                {
                    Check(!PhotoKeys.Any(k=>File.Exists(PhotoPath(k))),"preview of pending photos writes no files");
                    Capture((FrameworkElement)bar.Content,"preview-actions");
                    Capture(sample.zones["inbox"],picture);
                }
                if(command=="Esc") bar.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
                    PresentationSource.FromVisual(bar)!,Environment.TickCount,Key.Escape){ RoutedEvent=Keyboard.PreviewKeyDownEvent });
                else Descendants<Button>(bar).Single(b=>Name(b)==command).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            finally { if(bar.IsVisible) bar.Close(); }
            await Wait(()=>!w.Busy && !bar.IsVisible && bar.Sample.shell==null,"temporary native hosts removed");
            await Task.Delay(250);
            Check(mode==Embedded && previous==shell && w.IsVisible && !hold,"settings and previous desktop mode restored");
            if (command!="应用分区外观")
                Check(original==zones["inbox"] && original.Opacity==1 && Palette.Current==current &&
                    JsonSerializer.Serialize(layout)==before && prefs.Wallpaper==wallpaper &&
                    store.Load<Prefs>("prefs")!.Wallpaper==saved.Wallpaper,"cancel restores original zones and palette");
        }
        async Task Manage(Sheet w,string label,string command)
        {
            if (command=="替换图片…")
                Descendants<Button>(w).Where(b=>b.IsVisible && Name(b)=="管理图片").ElementAt(1).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            else Click(w,label);
            await Task.Delay(220);
            if (FluentMenu.Latest==null || !FluentMenu.Latest.TryGetTarget(out var menu) || !menu.IsOpen)
                throw new IOException("missing image menu");
            var action=menu.Items.OfType<MenuItem>().Single(b=>Name(b)==command);
            if (command=="替换图片…") Capture(menu,"image-actions");
            menu.IsOpen=false;
            action.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Task.Delay(180);
        }
        Check(demo && shot && Path.GetFileName(root).StartsWith("Sandbox-"),"isolated settings; Windows wallpaper disabled");
        Check(Palette.Choices.Select(x=>Finish(x,70)).Distinct().Count()==10 && Palette.Choices.All(s=>
            Palette.Variant(Palette.Variant(s,!s.Dark),s.Dark)==s && Palette.Resolve(s.Id,!s.Dark)==s),"distinct colors with reversible light and dark variants");
        string Example(string key)
        {
            var file=Path.Combine(root,key+".jpg");
            WritePhoto(Wallpaper(key,960),file);
            return file;
        }
        var samples=new[]{"forest","dune","silk","night"}.Select(Example).ToArray();
        var originals=samples.Select(File.ReadAllBytes).ToArray();
        Embed(); await Task.Delay(230);
        ImageSource? Texture()
        {
            var zone=(FrostPlate)zones["inbox"];
            return zone.Backdrop?.Invoke(new Rect(zone.RenderSize))?.ImageSource;
        }
        byte[] Pixels(string name)
        {
            var plate=zones["inbox"];
            Capture(plate,name);
            var frame=ReadPhoto(Path.Combine(root,name+".png"),4096);
            var image=new FormatConvertedBitmap(frame,PixelFormats.Bgra32,null,0);
            var data=new byte[image.PixelWidth*image.PixelHeight*4];
            image.CopyPixels(data,image.PixelWidth*4,0);
            return data;
        }
        void Changed(byte[] before,byte[] after,string label)
        {
            int count=0;
            if(before.Length==after.Length)
                for(int i=0;i<before.Length;i+=4)
                    if(Math.Abs(before[i]-after[i])+Math.Abs(before[i+1]-after[i+1])+Math.Abs(before[i+2]-after[i+2])>30) count++;
            Check(count>before.Length/4*.35,$"{label}: {count*400d/before.Length:F0}% changed pixels");
        }
        var lake=Pixels("zone-lake");
        var w=await Open();
        var legacy=new Prefs {Theme="orbit"};
        legacy.InitializeThemes();
        Check(legacy.ZoneTheme=="orbit" && legacy.DarkZones,"legacy shared color seeds both editors");
        legacy.Theme="jade";legacy.InitializeThemes();
        Check(legacy.Theme=="jade" && legacy.ZoneTheme=="orbit","distinct themes survive a subsequent load");
        TextBox Hex()=>Descendants<TextBox>(w).Single(t=>Name(t)=="文字色值");
        Click(w,"自定义");await Task.Delay(150);
        Click(w,"#98F6DE");
        Check(Hex().Text=="#98F6DE" && prefs.ZoneTextColor=="","swatch stages a custom color");
        Hex().Text="#xyz";
        Check(!ButtonIn(w,"应用分区外观").IsEnabled && !ButtonIn(w,"桌面预览").IsEnabled,"reject incomplete and invalid colors");
        Hex().Text="#a8d8ff";await Task.Delay(170);
        var blue=Color.FromRgb(168,216,255);
        Check(Descendants<FrostPlate>(currentSettings!.Body).Any(t=>t.CaptionInk?.Color==blue),"custom hex appears in preview");
        await Preview(w,"撤销更改");
        Check(prefs.ZoneTextColor=="" && !ButtonIn(w,"应用分区外观").IsEnabled,"discard custom color");
        Click(w,"自定义");await Task.Delay(120);
        Hex().Text="a8d8ff";
        Click(w,"软件主题");await Task.Delay(140);
        Click(w,"分区外观");await Task.Delay(170);
        Check(Hex().Text=="#A8D8FF" && prefs.ZoneTextColor=="","pending color survives theme switch");
        Capture((FrameworkElement)w.Content,"custom-color");
        await Apply(w);
        Check(store.Load<Prefs>("prefs")!.ZoneTextColor=="A8D8FF" &&
            zones.Values.Cast<FrostPlate>().All(t=>t.CaptionInk?.Color==blue),"custom color saved to all zones");
        w.Close();await Task.Delay(140);
        w=await Open();Click(w,"文字与图标");await Task.Delay(120);
        Check(Hex().Text=="#A8D8FF" && !ButtonIn(w,"应用分区外观").IsEnabled,"saved color shown on reopen");
        Click(w,"恢复自动");await Apply(w);
        Check(store.Load<Prefs>("prefs")!.ZoneTextColor=="","automatic color restored");
        Click(w,"配色与背景");await Task.Delay(130);
        Click(w,"柔白增强");
        Click(w,"雾林");await Task.Delay(170);
        Check(!prefs.SoftWhiteText && Descendants<FrostPlate>(currentSettings!.Body).Any(t=>t.SoftWhite),
            "soft white changes only the preview before apply");
        await Preview(w,"撤销更改");
        Check(!ButtonIn(w,"应用分区外观").IsEnabled && prefs.Wallpaper=="lake","discard clears pending selection");
        Check(!Descendants<FrostPlate>(currentSettings!.Body).Any(t=>t.SoftWhite) && !prefs.SoftWhiteText,
            "discard restores adaptive contrast");
        Click(w,"柔白增强");Click(w,"落日沙丘"); await Apply(w);
        Check(store.Load<Prefs>("prefs")!.SoftWhiteText && ((FrostPlate)zones["inbox"]).SoftWhite,
            "soft white mode persisted and applied to embedded desktop");
        Changed(lake,Pixels("zone-dune"),"image-only change in embedded zone");
        var zone=(FrostPlate)zones["inbox"];
        Rect Sample(FrostPlate plate)=>plate.Backdrop!(new Rect(plate.RenderSize))!.Viewbox;
        var filled=Sample(zone);
        Check(Math.Abs(filled.X+filled.Width/2-.5)<.001 && Math.Abs(filled.Y+filled.Height/2-.5)<.001,
            "image centered in zone regardless of desktop coordinates");
        Click(w,"自动明暗");Click(w,"全景延展");await Apply(w);
        Check(!prefs.SoftWhiteText && !((FrostPlate)zones["inbox"]).SoftWhite,"restore adaptive ink");
        Check(store.Load<Prefs>("prefs")!.SpanZoneImage && Sample((FrostPlate)zones["inbox"])!=filled,
            "span mode persists and samples desktop coordinates");
        Click(w,"逐区填充");await Apply(w);
        Check(!store.Load<Prefs>("prefs")!.SpanZoneImage && Sample((FrostPlate)zones["inbox"])==filled,
            "fill mode restores independent framing");
        Slider Tint()=>Descendants<Slider>(w).Single(s=>Name(s)=="分区底色浓度");
        Click(w,"文字与图标");await Task.Delay(150);
        Slider HeadingSize()=>Descendants<Slider>(w).Single(s=>Name(s)=="标题字号");
        ComboBox HeadingFont()=>Descendants<ComboBox>(w).Single(s=>Name(s)=="标题字体");
        static TextBlock TitleIn(DependencyObject view)=>Descendants<TextBlock>(view).First(t=>t.Text=="收件区");
        Check(HeadingSize().Value==16 && HeadingFont().SelectedIndex==0 &&
            ResolveTitleFont("DeskZones - no such family")==DefaultTitleFont,"defaults and missing-font fallback");
        var face=TitleFaces.Value.FirstOrDefault(f=>f.Key=="Microsoft YaHei" || f.LocalName=="微软雅黑") ??
            TitleFaces.Value.First(f=>f.Key=="Arial");
        var fileSize=LabelSize;
        HeadingFont().SelectedItem=face.LocalName;
        HeadingSize().Value=20;
        await Task.Delay(180);
        Check(TitleIn(w).FontSize==20 && TitleIn(w).FontFamily==face.Family && TitleIn(zones["inbox"]).FontSize==16,
            "font and size preview before apply");
        Capture((FrameworkElement)w.Content,"title-font");
        await Apply(w);
        var savedFont=store.Load<Prefs>("prefs")!;
        Check(savedFont.TitleFont==face.Key && savedFont.TitleSize==20 && TitleIn(zones["inbox"]).FontFamily==face.Family &&
            TitleIn(zones["inbox"]).FontSize==20 && LabelSize==fileSize,"saved title font and size without changing file labels");
        HeadingSize().Value=12;await Apply(w);
        Check(TitleIn(zones["inbox"]).FontSize==12 && HeadingFont().SelectedItem as string==face.LocalName,"minimum size preserves chosen family");
        HeadingSize().Value=16;HeadingFont().SelectedIndex=0;await Apply(w);
        Check(prefs.TitleFont=="" && prefs.TitleSize==16,"restore system typography");
        CheckBox HoverSwitch()=>Descendants<CheckBox>(w).Single(x=>Name(x)=="仅悬停时显示标题栏");
        Check(HoverSwitch().IsChecked==false,"hover-only titles default off");
        HoverSwitch().IsChecked=true;
        HeadingSize().Value=18;
        await Task.Delay(180);
        void CheckPreviewTitle()
        {
            var title=Descendants<TextBlock>(w).First(t=>t.Text.Trim()=="收件区");
            var surface=Descendants<FrostPlate>(w).Single(p=>p.IsAncestorOf(title));
            surface.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseLeaveEvent});
            double opacity=1;
            for(DependencyObject? node=title;node!=null && node!=surface;node=VisualTreeHelper.GetParent(node))
                if(node is UIElement el) opacity*=el.Opacity;
            Check(title.IsVisible && title.FontSize==18 && opacity==1,"settings preview retains visible edited title on mouse leave");
        }
        CheckPreviewTitle();
        Capture((FrameworkElement)w.Content,"pinned-title");
        Click(w,"经典面板");await Task.Delay(120);CheckPreviewTitle();
        Click(w,"毛玻璃");await Task.Delay(120);
        await Preview(w,"继续调整");
        Check(HoverSwitch().IsChecked==true && !prefs.HoverHeaders,"preview does not overwrite the pending hover setting");
        HeadingSize().Value=16;await Apply(w);
        var host=zones["inbox"];
        var header=(Grid)((DockPanel)host.Child).Children[0];
        void Hover(bool enter)=>host.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount)
            {RoutedEvent=enter ? Mouse.MouseEnterEvent : Mouse.MouseLeaveEvent});
        Hover(false);await Task.Delay(280);
        Check(store.Load<Prefs>("prefs")!.HoverHeaders && header.Opacity==0,"hidden entire header setting persisted");
        HeadingSize().Value=18;await Task.Delay(120);CheckPreviewTitle();HeadingSize().Value=16;
        var item=Descendants<Border>(host).First(b=>b.DataContext is Entry && b.Focusable);
        var point=item.TranslatePoint(new Point(),host);
        Pixels("header-away");
        Hover(true);await Task.Delay(180);
        Check(header.Opacity==1 && item.TranslatePoint(new Point(),host)==point,"zone hover shows header without moving icons");
        Pixels("header-hover");
        Hover(false);
        var payload=new DataObject(DataFormats.FileDrop,new[]{Inbox().First().Path});
        RouteDrop(host,payload,DragDrop.PreviewDragEnterEvent);
        Check(header.Opacity==1,"drag reveals hidden header");
        RouteDrop(host,payload,DragDrop.PreviewDragLeaveEvent);
        Check(header.Opacity==0,"drag leave hides header");
        HoverSwitch().IsChecked=false;await Apply(w);
        Check(!prefs.HoverHeaders && ((DockPanel)zones["inbox"].Child).Children[0].Opacity==1,"disable hover mode restores permanent header");
        Click(w,"配色与背景");await Task.Delay(120);
        static Color TitleColor(DependencyObject view,string caption)=>
            ((SolidColorBrush)Descendants<TextBlock>(view).First(t=>t.Text==caption).Foreground).Color;
        var ink=TitleColor(zones["inbox"],"收件区");
        bool SameInk(DependencyObject parent)
        {
            var title=TitleColor(parent,"收件区");
            var captions=Descendants<FileCaption>(parent).ToList();
            return captions.Count>0 && captions.All(c=>((SolidColorBrush)((TextBlock)c.Child).Foreground).Color==title);
        }
        Tint().Value=10;
        await Task.Delay(150);
        Check(SameInk(currentSettings!.Body) && TitleColor(zones["inbox"],"收件区")==ink && prefs.GlassStrength!=10,"preview shares title and file ink without editing the desktop");
        Capture((FrameworkElement)w.Content,"title-preview");
        await Apply(w);
        Check(store.Load<Prefs>("prefs")!.GlassStrength==10 && SameInk(zones["inbox"]),
            "light wallpaper retains title color and persists low tint");
        Pixels("title-light");
        Click(w,"星夜");await Apply(w);
        Check(SameInk(zones["inbox"]),"title and files match on dark wallpaper");
        Pixels("title-dark");
        Tint().Value=0; Click(w,"落日沙丘"); await Apply(w);
        Check(Tint().Value==0 && store.Load<Prefs>("prefs")!.GlassStrength==0 && Texture()!=null &&
            SameInk(zones["inbox"]) && shell!.Hits("inbox"),"zero tint retains image and native hit testing");
        Tint().Value=68;await Apply(w);
        Check(SameInk(zones["inbox"]),"dense tint keeps the title and file colors together");
        var initial=Texture();
        Check(Descendants<Button>(w).Count(b=>Name(b)=="添加图片")==3,"three empty image slots");
        samplePhotoPicker=()=>samples;
        Click(w,"选择本地图片");
        Check(w.Status.Text.Contains("最多保存 3 张图片") && !ButtonIn(w,"应用分区外观").IsEnabled,"over-capacity selection rejected without partial edits");
        samplePhotoPicker=()=>samples[..3];
        Click(w,"选择本地图片");
        await Wait(()=>!w.Busy && Descendants<Button>(w).Any(b=>Name(b)=="图片 3"),"three local thumbnails rendered");
        Click(w,"柔白增强");Click(w,"樱雪");Click(w,"图片 2"); await Task.Delay(230);
        Check(Descendants<TextBlock>(w).Any(t=>t.Text=="樱雪   /   图片 2") && !ButtonIn(w,"选择本地图片").IsEnabled &&
            !PhotoKeys.Any(k=>File.Exists(PhotoPath(k))) && initial==Texture(),"live preview does not edit desktop or cache");
        var selector=ButtonIn(w,"柔白增强");
        var previewBottom=selector.TranslatePoint(new Point(0,selector.ActualHeight),w).Y;
        Check(previewBottom<w.ActualHeight-70 && selector.ActualWidth>=80 &&
            ButtonIn(w,"分区外观").TranslatePoint(new Point(),w).Y<ButtonIn(w,"配色与背景").TranslatePoint(new Point(),w).Y,
            "visible contrast selector and distinct scope hierarchy");
        Capture((FrameworkElement)w.Content,"theme-images");
        selector.Focus();
        selector.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(w)!,Environment.TickCount,Key.Left)
            { RoutedEvent=Keyboard.PreviewKeyDownEvent });
        await Task.Delay(140);
        Check(ButtonIn(w,"自动明暗").IsKeyboardFocused && !Descendants<FrostPlate>(currentSettings!.Body).Any(t=>t.SoftWhite),
            "arrow key changes contrast and moves focus");
        Click(w,"柔白增强");
        var zoneBefore=zones["inbox"];
        var savedLayout=JsonSerializer.Serialize(layout);
        var originalZone=prefs.ZoneTheme;
        Click(w,"软件主题");await Task.Delay(180);
        Click(w,"松影");await Task.Delay(150);
        Check(!Descendants<Button>(w).Any(b=>Name(b)=="桌面预览") && Palette.Current.Id=="snow" &&
            !PhotoKeys.Any(k=>File.Exists(PhotoPath(k))),"app preview is local and does not commit zone edits");
        Capture((FrameworkElement)w.Content,"software-preview");
        Click(w,"应用软件主题");await Task.Delay(200);
        var savedApp=store.Load<Prefs>("prefs")!;
        Check(savedApp.Theme=="grove" && savedApp.ZoneTheme==originalZone && !savedApp.DarkZones &&
            savedApp.Wallpaper=="dune" && !PhotoKeys.Any(k=>File.Exists(PhotoPath(k))) &&
            initial==Texture() && zoneBefore==zones["inbox"] && savedLayout==JsonSerializer.Serialize(layout),
            "changing app colors keeps embedded windows, layout, background and pending photos intact");
        Capture((FrameworkElement)w.Content,"software-theme");
        Click(w,"恢复默认"); Click(w,"分区外观");await Task.Delay(210);
        Check(Descendants<TextBlock>(w).Any(t=>t.Text=="樱雪   /   图片 2") && !ButtonIn(w,"选择本地图片").IsEnabled &&
            ButtonIn(w,"应用分区外观").IsEnabled,"returning restores unsaved zone color and photos");
        Capture((FrameworkElement)w.Content,"zone-appearance");
        w.Width=710; await Task.Delay(200);
        Check(Descendants<Button>(w).Where(b=>Name(b)=="管理图片").Count(b=>b.IsVisible && b.ActualWidth>=20 &&
            b.TranslatePoint(new Point(0,b.ActualHeight),w).Y<w.ActualHeight-70)==3,
            "narrow settings retain all image actions");
        Capture((FrameworkElement)w.Content,"theme-small");
        w.Width=1000; await Task.Delay(150);
        await Preview(w,"继续调整","native-draft");
        Check(ButtonIn(w,"应用分区外观").IsEnabled && !PhotoKeys.Any(k=>File.Exists(PhotoPath(k))),"continue retains unsaved edits");
        await Preview(w,"应用分区外观");
        Check(prefs.SoftWhiteText && prefs.ZoneTheme=="sakura" && prefs.Theme=="grove" && Palette.Current.Id=="grove" &&
            store.Load<Prefs>("prefs")!.Theme=="grove","app reset draft not applied by desktop preview");
        Click(w,"软件主题");await Task.Delay(150);
        Check(ButtonIn(w,"应用软件主题").IsEnabled,"pending app reset survives zone apply");
        Click(w,"撤销更改");await Task.Delay(140);
        Check(!ButtonIn(w,"应用软件主题").IsEnabled && prefs.Theme=="grove" &&
            prefs.Wallpaper=="custom2","app undo does not roll back zone changes");
        Click(w,"恢复默认");Click(w,"应用软件主题");await Task.Delay(170);
        Check(prefs.Theme=="snow" && prefs.ZoneTheme=="sakura" && prefs.Wallpaper=="custom2",
            "software reset preserves saved zone palette and custom image");
        Click(w,"分区外观");await Task.Delay(180);
        var next=Texture();
        var local=Pixels("zone-custom");
        Check(next!=null && initial!=next && PhotoKeys.All(k=>File.Exists(PhotoPath(k))) &&
            store.Load<Prefs>("prefs")!.Wallpaper=="custom2","active image and three copies saved; embedded backdrop changes");
        samplePhotoPicker=()=>[samples[3]];
        await Manage(w,"图片 2","替换图片…");
        await Wait(()=>!w.Busy,"replacement loaded");
        await Apply(w);
        Check(next!=Texture() && prefs.Wallpaper=="custom2","replacement changes backdrop even at the same slot");
        Changed(local,Pixels("zone-replaced"),"visible replacement of custom image");
        var saved=File.ReadAllBytes(PhotoPath("custom2"));
        await Manage(w,"图片 2","删除图片");
        Check(File.Exists(PhotoPath("custom2")) && ButtonIn(w,"选择本地图片").IsEnabled,"remove is staged until apply");
        _=Dispatcher.BeginInvoke(w.Close);
        await Wait(()=>Application.Current.Windows.OfType<Sheet>().Any(s=>s!=w && s.IsVisible),"discard prompt");
        Click(Application.Current.Windows.OfType<Sheet>().Single(s=>s!=w && s.IsVisible),"放弃更改");
        await Wait(()=>!w.IsVisible && currentSettings==null,"close without saving");
        Check(saved.SequenceEqual(File.ReadAllBytes(PhotoPath("custom2"))) && prefs.Wallpaper=="custom2","discard retains previous image");
        w=await Open();
        await Manage(w,"图片 2","删除图片");
        await Apply(w);
        Check(!File.Exists(PhotoPath("custom2")) && prefs.Wallpaper==Custom && File.Exists(PhotoPath("custom3")),"delete removes only the chosen cache and selects a remaining image");
        samplePhotoPicker=()=>[Path.Combine(root,"missing.jpg")];
        Click(w,"添加图片");
        await Wait(()=>!w.Busy && w.Status.Text.Contains("图片无法读取"),"invalid image leaves slot and active selection unchanged");
        Click(w,"系统壁纸");await Apply(w);
        Check(store.Load<Prefs>("prefs")!.FollowDesktopWallpaper,"opt in to Windows as backdrop");
        Click(w,"黑金"); Click(w,"星夜"); await Apply(w);
        Check(!prefs.FollowDesktopWallpaper && prefs.ZoneTheme=="onyx" && prefs.Theme=="snow" && prefs.Wallpaper=="night" && Texture()!=null,"built-in image reclaims backdrop without writing system wallpaper");
        Capture((FrameworkElement)w.Content,"theme-night");
        Click(w,"透色分区");await Apply(w);
        Check(Texture()==panelFrost!.Source,"tinted desktop draws selected unblurred image");
        Click(w,"自动明暗");await Apply(w);
        var tinted=Pixels("zone-night");
        Click(w,"湖光");await Apply(w);
        Changed(tinted,Pixels("zone-clear"),"visible change in tinted style");
        Click(w,"经典面板");await Apply(w);
        Check(Texture()!=null && ((FrostPlate)zones["inbox"]).Classic,"classic mode keeps a subtle texture");
        var classic=Pixels("zone-classic");
        var classicInk=TitleColor(zones["inbox"],"收件区");
        Check(ZoneSkin.Id=="onyx" && classicInk==((SolidColorBrush)B(ZoneSkin.Ink)).Color && !Palette.Night,
            "dark classic zone retains readable ink with light application");
        w.Close();await Task.Delay(170);
        FlipTheme();Draw();await Task.Delay(180);
        Check(Palette.Night && ZoneSkin.Id=="onyx" && TitleColor(zones["inbox"],"收件区")==classicInk,
            "quick app toggle leaves rebuilt classic zone colors intact");
        FlipTheme();await Task.Delay(180);
        w=await Open();
        Click(w,"星夜");await Apply(w);
        Changed(classic,Pixels("zone-classic-night"),"visible change in classic style");
        Click(w,"毛玻璃");await Apply(w);
        Check(!TransparencyEnabled() || Texture()!=panelFrost!.Source,"glass draws a cached blurred image");
        Click(w,"透明背景");await Task.Delay(170);
        Check(Texture()!=null && !ButtonIn(w,"毛玻璃").IsEnabled,"transparent preview does not edit current zones");
        Check(!Descendants<Button>(w).Any(b=>b.IsVisible && Name(b)=="柔白增强") &&
            Descendants<FrostPlate>(currentSettings!.Body).All(t=>!t.SoftWhite),"transparent preview bypasses the veil");
        Capture((FrameworkElement)w.Content,"transparent-settings");
        await Apply(w);
        Check(store.Load<Prefs>("prefs")!.TransparentZones && Texture()==null &&
            zones.Values.Cast<FrostPlate>().All(z=>z.Backdrop==null && z.Background is SolidColorBrush {Color.A:<=1}),
            "transparent setting saved; no wallpaper layer on any zone");
        w.Close();await Task.Delay(170);
        Reconnect();await Task.Delay(280);
        var clear=zones["inbox"];
        var pixels=Pixels("zone-transparent");
        int blank=0;
        for(int i=3;i<pixels.Length;i+=4) if(pixels[i]==1) blank++;
        Check(Texture()==null && blank>pixels.Length/8 && shell!.Hits("inbox"),"transparent native zone remains a hit target after reconnect");
        CaptureNative("transparent-desktop");
        Check(clear.InputHitTest(new Point(6,clear.ActualHeight-7))!=null &&
            RouteDrop(clear,new DataObject(DataFormats.FileDrop,new[]{Inbox().First().Path}),DragDrop.PreviewDragEnterEvent)!=DragDropEffects.None,
            "clear space receives file drags");
        RouteDrop(clear,new DataObject(),DragDrop.PreviewDragLeaveEvent);
        clear.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Right)
            {RoutedEvent=UIElement.MouseRightButtonUpEvent});
        await Task.Delay(180);
        if (FluentMenu.Latest==null || !FluentMenu.Latest.TryGetTarget(out var menu)) throw new IOException("missing zone menu");
        Check(menu.IsOpen && menu.Items.OfType<MenuItem>().Any(item=>Name(item)=="分区设置…"),"clear zone context menu opens");
        menu.IsOpen=false;
        w=await Open();
        Click(w,"湖光");await Apply(w);
        Check(!prefs.TransparentZones && Texture()!=null && prefs.Frosted,"selecting a picture restores the previous material");
        w.Close();await Task.Delay(170);
        Reconnect(); await Task.Delay(230);
        Check(Embedded && Texture()!=null && !prefs.FollowDesktopWallpaper,"selected image survives desktop reconnect");
        Reveal();Detach();await Task.Delay(240);
        Check(floating && Texture()!=null,"floating zone draws selected backdrop");
        Reveal();await Task.Delay(180);
        Check(IsVisible && !Embedded && !floating,"return from floating windows to visible panel");
        w=await Open();Click(w,"雾林");
        await Preview(w,"Esc");
        Check(!ButtonIn(w,"应用分区外观").IsEnabled && IsVisible,"closing preview in panel mode discards changes");
        Click(w,"软件主题");await Task.Delay(150);
        Click(w,"深海");Click(w,"分区外观");await Task.Delay(180);
        Click(w,"恢复默认");Click(w,"撤销更改");await Task.Delay(160);
        Check(prefs.ZoneTheme=="onyx" && !ButtonIn(w,"应用分区外观").IsEnabled,
            "undo zone defaults keeps saved colors");
        _=Dispatcher.BeginInvoke(w.Close);
        await Wait(()=>Application.Current.Windows.OfType<Sheet>().Any(s=>s!=w && s.IsVisible),"inactive draft protected on close");
        var prompt=Application.Current.Windows.OfType<Sheet>().Single(s=>s!=w && s.IsVisible);
        Check(Descendants<TextBlock>(prompt).Any(t=>t.Text.StartsWith("软件主题")),"close names the pending scope");
        Click(prompt,"放弃更改");await Task.Delay(180);
        Check(!w.IsVisible && prefs.Theme=="snow" && prefs.ZoneTheme=="onyx","discard inactive draft preserves both saved choices");
        DeskZones.Language.Set("en");
        w=await Open(); w.Width=710; await Task.Delay(200);
        Check(ButtonIn(w,"App theme").ActualWidth>100 && ButtonIn(w,"Soft white").ActualWidth>74,
            "compact English switch targets remain usable");
        Capture((FrameworkElement)w.Content,"compact-english");
        var zoneTab=ButtonIn(w,"Zone appearance");
        zoneTab.Focus();
        zoneTab.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(w)!,Environment.TickCount,Key.Right)
            { RoutedEvent=Keyboard.PreviewKeyDownEvent });
        await Task.Delay(180);
        Check(ButtonIn(w,"App theme").IsKeyboardFocused && ButtonIn(w,"Apply app theme").IsEnabled==false,
            "keyboard focus follows the scope without applying changes");
        w.Close();await Task.Delay(140);
        DeskZones.Language.Set("zh-CN");
        var tabs=new Zone {Name="浅色区域",Width=660,Height=180,X=(W-660)/2,Y=80};
        tabs.Tabs.Add(new("中间标签",paths.Desktop));
        tabs.Tabs.Add(new("深色区域",root));
        tabs.TabIndex=1;
        var split=new DrawingVisual();
        using (var dc=split.RenderOpen())
        {
            dc.DrawRectangle(B("FAF5EE"),null,new Rect(0,0,320,360));
            dc.DrawRectangle(B("17253B"),null,new Rect(320,0,320,360));
        }
        var sample=new RenderTargetBitmap(640,360,96,96,PixelFormats.Pbgra32);
        sample.Render(split);sample.Freeze();
        prefs.TransparentZones=true;layout.ManualPosition=true;layout.Zones=[tabs];
        SetBackground(sample);Draw();await Task.Delay(240);
        Check(new[]{"浅色区域","中间标签","深色区域"}.All(n=>TitleColor(zones[tabs.Id],n)==ink),
            "active and inactive tabs on split wallpaper keep the same ink");
        Check(samples.Select((p,i)=>originals[i].SequenceEqual(File.ReadAllBytes(p))).All(b=>b),"source files untouched");
        File.AppendAllText(log,"OK"+Environment.NewLine);
    }
}

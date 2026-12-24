namespace DeskZones;

sealed partial class Desktop
{
    async Task ZoneContrastChecks()
    {
        var root=Path.GetDirectoryName(paths.Home)!;
        if (!demo || !shot || !Path.GetFileName(root).StartsWith("Sandbox-")) throw new IOException("Sandbox only");
        var log=Path.Combine(root,"zone-contrast.txt");
        void Check(bool success,string label)
        {
            File.AppendAllText(log,(success?"PASS ":"FAIL ")+label+Environment.NewLine);
            if (!success) throw new IOException(label);
        }
        var now=DateTime.UtcNow;
        journal.Write(new Memo("a","确认交付时间",false,now,Due:DateTime.Today.AddDays(-1)));
        journal.Write(new Memo("b","核对项目预算表",false,now,Due:DateTime.Today));
        journal.Write(new Memo("c","整理本周会议记录",false,now,Done:true));
        journal.Write(new Memo("d","准备会议材料",true,now,Pinned:true));
        var files=Inbox().Take(8).ToList();
        var grid=new Zone {Name="常用文件",X=16,Y=16,Width=392,Height=282,Display="grid"};
        var tasks=new Zone {Id="journal-zone",Name="待办",X=424,Y=16,Width=392,Height=282};
        var cal=new Zone {Id=CalendarId,Name="日历与时间",X=832,Y=16,Width=354,Height=410};
        layout.Zones=[grid,tasks,cal];layout.ManualPosition=true;
        prefs.GlassZones=true;prefs.Frosted=false;prefs.GlassStrength=0;prefs.IdleOpacity=70;
        async Task Render(BitmapSource wallpaper)
        {
            SetBackground(wallpaper);
            Draw();board.Children.Remove(zones[grid.Id]);DrawZone(grid,StateOf(grid,files));
            await Task.Delay(320);
        }
        Border Host(Zone zone)=>zones[zone.Id];
        static Border Local(FrameworkElement host)
        {
            var view=new Border {Width=host.ActualWidth,Height=host.ActualHeight,Background=new VisualBrush(host)};
            view.Measure(host.RenderSize);view.Arrange(new Rect(host.RenderSize));
            return view;
        }
        TextBlock Text(Zone zone,string value)=>Descendants<TextBlock>(Host(zone)).First(t=>t.Text==value);
        TextBlock Label()=>Descendants<TextBlock>(Host(grid)).First(t=>t.DataContext is Entry && t.Text.Length>2);
        void Uniform(string name)
        {
            var host=Host(grid);
            var captions=Descendants<TextBlock>(host).Where(t=>t.DataContext is Entry &&
                t.FontFamily.Equals(SystemFonts.IconFontFamily) && t.Text.Length>0).ToArray();
            Check(captions.Length>=2 &&
                captions.Select(t=>(((SolidColorBrush)t.Foreground).Color,t.FontSize,t.FontWeight)).Distinct().Count()==1 &&
                captions.All(t=>t.Background==null || t.Background==Brushes.Transparent) &&
                Descendants<FrameworkElement>(host).All(t=>t.Effect==null && t.OpacityMask==null),
                name+" single file ink and type, no shadow or label fill");
        }
        // Hide just the foreground to measure the rendered pixels under each label,
        // including the actual image crop, idle tint, glass highlight and local support.
        async Task Measure(FrameworkElement host,TextBlock text,string name)
        {
            var brush=(SolidColorBrush)text.Foreground;
            var rect=text.TransformToAncestor(host).TransformBounds(new Rect(text.RenderSize));
            var bitmap=new RenderTargetBitmap((int)host.ActualWidth,(int)host.ActualHeight,96,96,PixelFormats.Pbgra32);
            text.Foreground=Brushes.Transparent;
            try {await Task.Delay(60);bitmap.Render(Local(host));} finally {text.Foreground=brush;}
            int width=bitmap.PixelWidth;
            var data=new byte[width*bitmap.PixelHeight*4];bitmap.CopyPixels(data,width*4,0);
            double fg=TitleContrast.Luminance(brush.Color),min=22;
            for(int y=(int)rect.Top+3;y<rect.Bottom-3;y+=2)
            for(int x=(int)rect.Left+4;x<rect.Right-4;x+=2)
            {
                int p=(y*width+x)*4;
                var bg=TitleContrast.Luminance(Color.FromRgb(data[p+2],data[p+1],data[p]));
                min=Math.Min(min,(Math.Max(bg,fg)+.05)/(Math.Min(bg,fg)+.05));
            }
            Check(min>=4.5 && min<22 && text.Opacity==1,$"{name}: {min:F2}:1");
        }
        BitmapSource Paper(string key,bool stripes=false)
        {
            var v=new DrawingVisual();
            using(var dc=v.RenderOpen())
            {
                dc.DrawRectangle(B(key),null,new Rect(0,0,392,282));
                if(stripes) for(int x=0;x<392;x+=24) dc.DrawRectangle(B("162842"),null,new Rect(x,0,12,282));
            }
            var bitmap=new RenderTargetBitmap(392,282,96,96,PixelFormats.Pbgra32);
            bitmap.Render(v);bitmap.Freeze();return bitmap;
        }
        void Flat(string name)
        {
            var ink=((SolidColorBrush)Label().Foreground).Color;
            foreach(var zone in new[]{tasks,cal})
            {
                var host=Host(zone);
                var texts=Descendants<TextBlock>(host).Where(t=>t.IsVisible && t.Text.Length>0).ToArray();
                Check(texts.Length>5 && texts.All(t=>t.Foreground is SolidColorBrush c && c.Color==ink &&
                    t.Opacity==1 && t.Background is null or SolidColorBrush {Color.A:0}),name+" "+zone.Name+" matches file names");
                Check(Descendants<FrameworkElement>(host).All(e=>e.Effect==null && e.OpacityMask==null) &&
                    Descendants<Border>(host).Where(b=>b.ActualHeight>5 && b.ActualWidth>5)
                        .All(b=>b.Background is null or SolidColorBrush {Color.A:0}),
                    name+" "+zone.Name+" no shadows, header bands or row and date fills");
            }
        }
        await Render(Wallpaper("dune",960));
        Uniform("mixed wallpaper");
        Flat("adaptive");
        Capture(Local(Host(grid)),"dune-files");Capture(Local(Host(tasks)),"dune-tasks");
        foreach(var label in Descendants<TextBlock>(Host(grid)).Where(t=>t.DataContext is Entry && t.Text.Length>2))
            await Measure(Host(grid),label,"dune "+label.Text);
        await Measure(Host(tasks),Text(tasks,"确认交付时间"),"dune task");
        await Measure(Host(tasks),Text(tasks,"整理本周会议记录"),"dune completed");
        prefs.SoftWhiteText=true;
        await Render(Wallpaper("dune",960));
        Uniform("soft white");
        Flat("soft white");
        Capture(Local(Host(grid)),"soft-files");Capture(Local(Host(tasks)),"soft-tasks");
        Capture(Local(Host(cal)),"soft-calendar");
        var labels=Descendants<TextBlock>(Host(grid)).Where(t=>t.DataContext is Entry && t.Text.Length>2).ToArray();
        Check(labels.Length>=8 && labels.All(t=>((SolidColorBrush)t.Foreground).Color.R>220),
            "uniform file ink across light and dark parts of the photo");
        foreach(var label in labels) await Measure(Host(grid),label,"soft white "+label.Text);
        await Measure(Host(tasks),Text(tasks,"确认交付时间"),"soft white task");
        await Measure(Host(tasks),Text(tasks,"整理本周会议记录"),"soft white completed");
        await Measure(Host(tasks),Text(tasks,"今天"),"soft white due date");
        await Measure(Host(cal),Descendants<TextBlock>(Host(cal)).First(t=>t.Text.Count(c=>c==':')==2),"soft white calendar");
        prefs.SoftWhiteText=false;
        var bright=Paper("F6E1BC");
        await Render(bright);
        Capture(Local(Host(grid)),"light-files");Capture(Local(Host(tasks)),"light-tasks");
        await Measure(Host(grid),Label(),"light photo file name");
        await Measure(Host(tasks),Text(tasks,"确认交付时间"),"light photo task");
        await Measure(Host(tasks),Text(tasks,"整理本周会议记录"),"light photo completed");
        await Measure(Host(tasks),Text(tasks,"今天"),"light photo due date");
        await Measure(Host(cal),Descendants<TextBlock>(Host(cal)).First(t=>t.Text.Count(c=>c==':')==2),"light photo time");
        var first=((SolidColorBrush)Label().Foreground).Color;
        await Render(Paper("14253B"));
        await Measure(Host(grid),Label(),"dark photo file name");
        await Measure(Host(tasks),Text(tasks,"整理本周会议记录"),"dark photo completed");
        Check(first!=((SolidColorBrush)Label().Foreground).Color && Label().Effect==null,"ink reverses without blurring foreground");
        await Render(Paper("F6E1BC",true));
        Uniform("striped wallpaper");
        Capture(Local(Host(grid)),"mixed-files");Capture(Local(Host(tasks)),"mixed-tasks");
        await Measure(Host(grid),Label(),"complex photo file name");
        await Measure(Host(tasks),Text(tasks,"核对项目预算表"),"complex photo task");
        prefs.Frosted=true;prefs.GlassStrength=63;
        grid.Display="list";tasks.NotesPage=true;
        await Render(bright);
        Flat("notes");
        Uniform("list mode");
        var listInk=((SolidColorBrush)Label().Foreground).Color;
        await Measure(Host(grid),Label(),"idle tint list name");
        await Measure(Host(tasks),Text(tasks,"准备会议材料"),"idle tint note");
        foreach(var z in new[]{grid,tasks}) ApplyOpacity(Host(z),true);
        await Task.Delay(220);
        Check(listInk==((SolidColorBrush)Label().Foreground).Color,"hover cannot change list ink");
        Capture(Local(Host(grid)),"list-files");
        await Measure(Host(grid),Label(),"hover tint list name");
        await Measure(Host(tasks),Text(tasks,"准备会议材料"),"hover tint note");
        prefs.Frosted=false;prefs.GlassStrength=8;tasks.NotesPage=false;
        foreach(var (key,_) in Backgrounds)
        {
            await Render(Wallpaper(key,960));
            await Measure(Host(grid),Label(),key+" 8% list");
            await Measure(Host(tasks),Text(tasks,"确认交付时间"),key+" 8% task");
        }
        prefs.GlassStrength=0;
        grid.Display="grid";
        foreach (var mode in new[]{"classic","clear","glass","tinted"})
        {
            prefs.GlassZones=mode!="classic";prefs.TransparentZones=mode=="clear";
            prefs.Frosted=mode=="glass";tasks.NotesPage=mode=="glass";
            prefs.ZoneTextColor=mode=="glass" ? "16263B" : "A8D8FF";
            await Render(mode=="glass" ? Paper("14253B") : Wallpaper("night",960));
            foreach(var zone in layout.Zones) ((FrostPlate)Host(zone)).RefreshContrast?.Invoke();
            Check(((SolidColorBrush)Label().Foreground).Color==TitleContrast.Custom(prefs.ZoneTextColor) &&
                Text(grid,grid.Name).Foreground==Label().Foreground,mode+" custom color after refresh");
            Flat(mode+" manual");
            if(mode=="glass") await Measure(Host(grid),Label(),"dark custom ink on dark image");
            if(mode=="tinted")
            {
                Capture(Local(Host(grid)),"custom-files");Capture(Local(Host(tasks)),"custom-tasks");
                Capture(Local(Host(cal)),"custom-calendar");
            }
        }
        prefs.ZoneTextColor="";
        prefs.GlassZones=false;
        await Render(Wallpaper("dune",960));Uniform("classic panel");
        prefs.GlassZones=true;prefs.TransparentZones=true;
        await Render(Paper("F6E1BC",true));Uniform("transparent panel");Flat("transparent");
        Check(((FrostPlate)Host(grid)).Backdrop==null && ((SolidColorBrush)Host(grid).Background).Color.A<=1,
            "clear background kept");
        prefs.TransparentZones=false;
        SetBackground(bright);
        Embed();await Task.Delay(250);
        DrawZone(grid,StateOf(grid,files));await Task.Delay(260);
        Check(Embedded && shell!.At(grid.Id,Area(grid)),"native zone");
        Uniform("native host");Flat("native desktop");
        await Measure(Host(grid),Label(),"embedded file name");
        await Measure(Host(tasks),Text(tasks,"整理本周会议记录"),"embedded completed");
        File.AppendAllText(log,"OK"+Environment.NewLine);
    }
}
